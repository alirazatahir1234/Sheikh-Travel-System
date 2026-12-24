using Dapper;
using FluentAssertions;
using FluentAssertions.Execution;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Features.FuelManagement.Commands;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;
using SheikhTravelSystem.Application.Features.FuelManagement.Queries;
using SheikhTravelSystem.Application.Features.Vehicles.Commands;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.FuelManagement;

/// <summary>
/// A vehicle moved to another company through the real vehicle update takes its fuel sensor and fuel history along.
/// The sensor used to stay with the old company, and the new company got a duplicate-key error on
/// IX_FuelSensors_Vehicle_Active when it registered one. Runs on the throwaway database of
/// <see cref="TravelNexusLiveDbFixture"/>; without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class FuelVehicleMoveLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static readonly string[] FuelTables =
        ["FuelSensors", "FuelReadings", "FuelRefillEvents", "FuelTheftAlerts", "FuelConsumptionRecords"];

    private sealed record Van(int Id, int SensorId, string Name, string Plate);

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    private Task<TenantSeed> CompanyAsync(string name) => fixture.CreateTenantAsync(Unique($"mv-{name}"), enableTravel: false);

    private static RegisterFuelSensorCommand Register(int vehicleId, string model) =>
        new(new RegisterFuelSensorRequest(vehicleId, FuelSensorType.Analog, model, 60m, null, 0.5m, 4.5m, null));

    /// <summary>A van with a sensor and one row of every sensor-based fuel record.</summary>
    private async Task<Van> VanAsync(TenantSeed company, string name)
    {
        await using var db = fixture.OpenDb();
        var plate = Unique("MV").ToUpperInvariant();
        var id = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (TenantId, Name, RegistrationNumber) OUTPUT INSERTED.Id VALUES (@TenantId, @Name, @Plate);
            """, new { company.TenantId, Name = name, Plate = plate });

        int sensor;
        using (var session = fixture.Open(company))
            sensor = await session.Ok(Register(id, "Test probe"));

        var now = DateTime.UtcNow;
        await db.ExecuteAsync("""
            INSERT INTO FuelReadings (TenantId, VehicleId, FuelSensorId, RawValue, CalibratedLiters, FuelPercentage, DeviceTimestamp)
            VALUES (@TenantId, @Id, @Sensor, 2.5, 30, 50, @HourAgo);
            INSERT INTO FuelRefillEvents (TenantId, VehicleId, PreviousLevelLiters, NewLevelLiters, FuelAddedLiters, EventTime)
            VALUES (@TenantId, @Id, 5, 30, 25, @HourAgo);
            INSERT INTO FuelTheftAlerts (TenantId, VehicleId, PreviousLevelLiters, CurrentLevelLiters, FuelLostLiters, Severity, EventTime)
            VALUES (@TenantId, @Id, 40, 30, 10, N'High', @HourAgo);
            INSERT INTO FuelConsumptionRecords (TenantId, VehicleId, PeriodType, PeriodStart, PeriodEnd, FuelConsumedLiters, DistanceKm, KmPerLiter)
            VALUES (@TenantId, @Id, N'Daily', @TwoDaysAgo, @DayAgo, 12, 100, 8);
            """, new
        {
            company.TenantId, Id = id, Sensor = sensor,
            HourAgo = now.AddHours(-1), DayAgo = now.AddDays(-1), TwoDaysAgo = now.AddDays(-2)
        });
        return new Van(id, sensor, name, plate);
    }

    private async Task MoveAsync(TenantSeed from, TenantSeed to, Van van)
    {
        using var session = fixture.Open(from);
        await session.Ok(new UpdateVehicleCommand(van.Id, new UpdateVehicleDto(
            van.Name, van.Plate, Model: "Hiace", Year: 2024, SeatingCapacity: 12, FuelAverage: 10m, FuelType.Diesel,
            CurrentMileage: 1000m, InsuranceExpiryDate: DateTime.UtcNow.AddYears(1), VehicleStatus.Available,
            CompanyId: to.TenantId)));
    }

    /// <summary>Rows per fuel table stored for this vehicle under this company, whatever the screens show.</summary>
    private async Task<Dictionary<string, int>> RowsAsync(int tenantId, int vehicleId)
    {
        await using var db = fixture.OpenDb();
        var rows = new Dictionary<string, int>();
        foreach (var table in FuelTables)
            rows[table] = await db.ExecuteScalarAsync<int>(
                $"SELECT COUNT(*) FROM {table} WHERE TenantId = @TenantId AND VehicleId = @VehicleId",
                new { TenantId = tenantId, VehicleId = vehicleId });
        return rows;
    }

    /// <summary>What a company gets back from every fuel query that can return this vehicle's rows.</summary>
    private static async Task<Dictionary<string, int>> SeenAsync(TenantSession session, int vehicleId) => new()
    {
        ["FuelSensors"] = (await session.Ok(new GetFuelSensorsQuery(vehicleId, ActiveOnly: false))).Count,
        ["FuelReadings"] = (await session.Ok(new GetVehicleFuelHistoryQuery(vehicleId))).Count,
        ["FuelRefillEvents"] = (await session.Ok(new GetFuelRefillEventsQuery(vehicleId))).Count,
        ["FuelTheftAlerts"] = (await session.Ok(new GetFuelTheftAlertsQuery(vehicleId))).Count,
        ["FuelConsumptionRecords"] = (await session.Ok(new GetFuelConsumptionReportQuery(vehicleId))).Count,
    };

    private static Dictionary<string, int> Each(int count) => FuelTables.ToDictionary(t => t, _ => count);

    [TravelLiveSqlFact]
    public async Task After_a_move_the_new_company_can_register_a_sensor()
    {
        var (from, to) = (await CompanyAsync("from"), await CompanyAsync("to"));
        var van = await VanAsync(from, "Van that moves");
        await MoveAsync(from, to, van);

        // This threw "Cannot insert duplicate key row ... IX_FuelSensors_Vehicle_Active".
        using var session = fixture.Open(to);
        var replacement = await session.Ok(Register(van.Id, "Replacement"));
        (await session.Ok(new GetFuelSensorsQuery(van.Id))).Should().ContainSingle().Which.Id.Should().Be(replacement);
    }

    [TravelLiveSqlFact]
    public async Task After_a_move_the_new_company_can_see_and_edit_the_sensor()
    {
        var (from, to) = (await CompanyAsync("from"), await CompanyAsync("to"));
        var van = await VanAsync(from, "Van that moves");
        await MoveAsync(from, to, van);

        using var session = fixture.Open(to);
        var change = new UpdateFuelSensorRequest(null, "Edited by the new company", 75m, null, null, null, null, null);
        (await session.Ok(new UpdateFuelSensorCommand(van.SensorId, change))).Should().BeTrue();
        var edited = (await session.Ok(new GetFuelSensorsQuery(van.Id))).Should().ContainSingle().Subject;
        edited.Id.Should().Be(van.SensorId);
        edited.SensorModel.Should().Be("Edited by the new company");
    }

    [TravelLiveSqlFact]
    public async Task After_a_move_the_new_company_has_the_fuel_history_and_the_old_company_nothing()
    {
        var (from, to) = (await CompanyAsync("from"), await CompanyAsync("to"));
        var van = await VanAsync(from, "Van that moves");
        var stays = await VanAsync(from, "Van that stays");
        await MoveAsync(from, to, van);

        using var asOld = fixture.Open(from);
        using var asNew = fixture.Open(to);
        using (new AssertionScope())
        {
            (await SeenAsync(asNew, van.Id)).Should().Equal(Each(1));
            (await RowsAsync(to.TenantId, van.Id)).Should().Equal(Each(1));

            (await SeenAsync(asOld, van.Id)).Should().Equal(Each(0));
            (await RowsAsync(from.TenantId, van.Id)).Should().Equal(Each(0), "no row may be left stranded with the old company");
        }

        var change = new UpdateFuelSensorRequest(null, "Changed by the old company", null, null, null, null, null, null);
        (await asOld.Send(new UpdateFuelSensorCommand(van.SensorId, change))).Success.Should().BeFalse();
        (await asOld.Send(Register(van.Id, "Old company"))).Success.Should().BeFalse("the vehicle is no longer theirs");
        (await asNew.Ok(new GetFuelSensorsQuery(van.Id))).Should().ContainSingle().Which.SensorModel.Should().Be("Test probe");

        // The old company's other van is untouched, and the new company cannot see it.
        (await SeenAsync(asOld, stays.Id)).Should().Equal(Each(1));
        (await SeenAsync(asNew, stays.Id)).Should().Equal(Each(0));
    }

    [TravelLiveSqlFact]
    public async Task When_one_step_of_the_move_fails_nothing_moves()
    {
        var (from, to) = (await CompanyAsync("from"), await CompanyAsync("to"));
        var van = await VanAsync(from, "Van that fails to move");
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync($"""
            CREATE TRIGGER TR_Test_BlockFuelMove ON FuelConsumptionRecords AFTER UPDATE AS
            IF EXISTS (SELECT 1 FROM inserted WHERE VehicleId = {van.Id}) THROW 51000, 'Blocked by the test', 1;
            """);
        try
        {
            await FluentActions.Awaiting(() => MoveAsync(from, to, van)).Should().ThrowAsync<SqlException>().WithMessage("*Blocked by the test*");
        }
        finally
        {
            await db.ExecuteAsync("DROP TRIGGER TR_Test_BlockFuelMove");
        }

        (await db.ExecuteScalarAsync<int>("SELECT TenantId FROM Vehicles WHERE Id = @Id", new { van.Id })).Should().Be(from.TenantId);
        (await RowsAsync(from.TenantId, van.Id)).Should().Equal(Each(1));
        (await RowsAsync(to.TenantId, van.Id)).Should().Equal(Each(0));
    }

    [TravelLiveSqlFact]
    public async Task The_repair_gives_fuel_rows_left_behind_by_an_earlier_move_to_the_vehicles_company()
    {
        var (from, to) = (await CompanyAsync("from"), await CompanyAsync("to"));
        var moved = await VanAsync(from, "Van moved before the fix");
        var stays = await VanAsync(from, "Van that stays");
        await using (var db = fixture.OpenDb())
        {
            // More readings than one batch, then the move as it was before: only the vehicle changes company.
            await db.ExecuteAsync("""
                INSERT INTO FuelReadings (TenantId, VehicleId, FuelSensorId, RawValue, CalibratedLiters, DeviceTimestamp)
                SELECT TOP (6000) @TenantId, @Id, @SensorId, 2.5, 30, DATEADD(DAY, -10, GETUTCDATE())
                FROM sys.all_columns a CROSS JOIN sys.all_columns b;
                UPDATE Vehicles SET TenantId = @To WHERE Id = @Id;
                """, new { from.TenantId, moved.Id, moved.SensorId, To = to.TenantId });
        }
        (await RowsAsync(to.TenantId, moved.Id)).Should().Equal(Each(0), "this is the stranded state the repair is for");

        await FuelVehicleMoveRepairMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);

        var all = Each(1);
        all["FuelReadings"] = 6001;
        (await RowsAsync(to.TenantId, moved.Id)).Should().Equal(all);
        (await RowsAsync(from.TenantId, moved.Id)).Should().Equal(Each(0));
        (await RowsAsync(from.TenantId, stays.Id)).Should().Equal(Each(1), "a vehicle that never moved keeps its rows");
        (await RowsAsync(to.TenantId, stays.Id)).Should().Equal(Each(0));

        using (var session = fixture.Open(to))
            await session.Ok(Register(moved.Id, "Replacement"));

        // A second run changes nothing.
        await FuelVehicleMoveRepairMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        all["FuelSensors"] = 2;
        (await RowsAsync(to.TenantId, moved.Id)).Should().Equal(all);
    }

    [Fact]
    public void The_repair_is_registered_once_after_the_fuel_tables_exist()
    {
        var names = DatabaseMigrationRegistry.All.Select(m => m.Name).ToList();
        names.Should().ContainSingle(n => n == "FuelVehicleMoveRepairMigration");
        names.IndexOf("FuelVehicleMoveRepairMigration").Should().BeGreaterThan(names.IndexOf("FuelEventDetectionMigration"));
    }
}
