using System.Net;
using System.Text.Json;
using Dapper;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.FuelManagement.Commands;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;
using SheikhTravelSystem.Application.Features.FuelManagement.Queries;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.FuelManagement;

/// <summary>
/// Fuel sensors, fuel config and their role grants on a real SQL Server. Runs on the throwaway database of
/// <see cref="TravelNexusLiveDbFixture"/>; without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class FuelSensorsLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    private async Task<int> VehicleAsync(int tenantId, string name)
    {
        await using var db = fixture.OpenDb();
        return await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (TenantId, Name, RegistrationNumber)
            OUTPUT INSERTED.Id VALUES (@TenantId, @Name, @Plate);
            """, new { TenantId = tenantId, Name = name, Plate = Unique("FUEL") });
    }

    private async Task ReadingAsync(int tenantId, int vehicleId, int sensorId, decimal liters, DateTime at)
    {
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync("""
            INSERT INTO FuelReadings (TenantId, VehicleId, FuelSensorId, RawValue, CalibratedLiters, FuelPercentage, DeviceTimestamp)
            VALUES (@TenantId, @VehicleId, @SensorId, 2.5, @Liters, 50, @At);
            """, new { TenantId = tenantId, VehicleId = vehicleId, SensorId = sensorId, Liters = liters, At = at });
    }

    private static RegisterFuelSensorCommand Register(int vehicleId, string model = "Test probe") =>
        new(new RegisterFuelSensorRequest(vehicleId, FuelSensorType.Analog, model, 60m, null, 0.5m, 4.5m, null));

    private async Task<int> SensorAsync(TenantSeed company, int vehicleId)
    {
        using var session = fixture.Open(company);
        return await session.Ok(Register(vehicleId));
    }

    [TravelLiveSqlFact]
    public async Task The_sensor_list_over_HTTP_has_the_companys_own_sensor_and_never_another_companys()
    {
        var a = await fixture.CreateTenantAsync(Unique("fuel-a"), enableTravel: false);
        var b = await fixture.CreateTenantAsync(Unique("fuel-b"), enableTravel: false);
        var vanA = await VehicleAsync(a.TenantId, "Van of A");
        var vanB = await VehicleAsync(b.TenantId, "Van of B");
        var sensorA = await SensorAsync(a, vanA);
        var sensorB = await SensorAsync(b, vanB);
        await ReadingAsync(a.TenantId, vanA, sensorA, 31.5m, DateTime.UtcNow.AddMinutes(-5));

        using var session = fixture.Open(a);
        await using var api = await FuelApiHost.StartAsync(session.Get<ISender>());

        var response = await api.SendAsync("GET", "/api/fuel/sensors?activeOnly=false", "FuelSensor.View");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var row = body.RootElement.GetProperty("data").EnumerateArray().Should().ContainSingle().Subject;
        row.GetProperty("id").GetInt32().Should().Be(sensorA).And.NotBe(sensorB);
        row.GetProperty("vehicleName").GetString().Should().Be("Van of A");
        row.GetProperty("latestFuelLiters").GetDecimal().Should().Be(31.5m);

        // Asking for the other company's vehicle by its id finds nothing.
        var other = await session.Ok(new GetFuelSensorsQuery(vanB, ActiveOnly: false));
        other.Should().BeEmpty();
    }

    [TravelLiveSqlFact]
    public async Task A_vehicle_that_moved_to_another_company_is_not_shown_to_the_old_company()
    {
        // Moving a vehicle leaves its fuel sensor row with the old company.
        var oldOwner = await fixture.CreateTenantAsync(Unique("fuel-old"), enableTravel: false);
        var newOwner = await fixture.CreateTenantAsync(Unique("fuel-new"), enableTravel: false);
        var van = await VehicleAsync(oldOwner.TenantId, "Van that moves");
        await SensorAsync(oldOwner, van);

        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("UPDATE Vehicles SET TenantId = @To, Name = N'Private name' WHERE Id = @Id", new { To = newOwner.TenantId, Id = van });

        using var session = fixture.Open(oldOwner);
        (await session.Ok(new GetFuelSensorsQuery(ActiveOnly: false))).Should().BeEmpty();
    }

    [TravelLiveSqlFact]
    public async Task The_latest_reading_is_the_companys_own_not_a_newer_one_stored_for_another_company()
    {
        var a = await fixture.CreateTenantAsync(Unique("fuel-ra"), enableTravel: false);
        var b = await fixture.CreateTenantAsync(Unique("fuel-rb"), enableTravel: false);
        var van = await VehicleAsync(a.TenantId, "Van with two histories");
        var sensor = await SensorAsync(a, van);
        await ReadingAsync(a.TenantId, van, sensor, 20m, DateTime.UtcNow.AddHours(-2));
        await ReadingAsync(b.TenantId, van, sensor, 55m, DateTime.UtcNow.AddHours(-1));

        using var session = fixture.Open(a);
        (await session.Ok(new GetFuelSensorsQuery())).Should().ContainSingle().Which.LatestFuelLiters.Should().Be(20m);
    }

    [TravelLiveSqlFact]
    public async Task Another_companys_sensor_cannot_be_changed_and_ones_own_can()
    {
        var a = await fixture.CreateTenantAsync(Unique("fuel-ua"), enableTravel: false);
        var b = await fixture.CreateTenantAsync(Unique("fuel-ub"), enableTravel: false);
        var vanB = await VehicleAsync(b.TenantId, "Van of B");
        var sensorB = await SensorAsync(b, vanB);
        var change = new UpdateFuelSensorRequest(null, "Changed", 75m, null, null, null, null, null);

        using (var asA = fixture.Open(a))
        {
            (await asA.Send(new UpdateFuelSensorCommand(sensorB, change))).Success.Should().BeFalse();
            (await asA.Send(Register(vanB))).Success.Should().BeFalse("the vehicle is not theirs");
        }

        using var asB = fixture.Open(b);
        (await asB.Ok(new GetFuelSensorsQuery())).Should().ContainSingle().Which.SensorModel.Should().Be("Test probe");
        (await asB.Ok(new UpdateFuelSensorCommand(sensorB, change))).Should().BeTrue();
        var saved = (await asB.Ok(new GetFuelSensorsQuery())).Should().ContainSingle().Subject;
        saved.SensorModel.Should().Be("Changed");
        saved.TankCapacityLiters.Should().Be(75m);
    }

    [TravelLiveSqlFact]
    public async Task Fuel_config_is_saved_for_one_company_and_the_other_keeps_the_defaults()
    {
        var a = await fixture.CreateTenantAsync(Unique("fuel-ca"), enableTravel: false);
        var b = await fixture.CreateTenantAsync(Unique("fuel-cb"), enableTravel: false);

        using (var asA = fixture.Open(a))
        {
            await asA.Ok(new UpdateFuelConfigCommand(new UpdateFuelConfigRequest(12m, null, null, null, null, null, null)));
            var own = await asA.Ok(new GetFuelConfigQuery());
            own.TenantId.Should().Be(a.TenantId);
            own.RefillThresholdLiters.Should().Be(12m);
        }

        using var asB = fixture.Open(b);
        var other = await asB.Ok(new GetFuelConfigQuery());
        other.TenantId.Should().Be(b.TenantId);
        other.RefillThresholdLiters.Should().Be(5m);
    }

    [TravelLiveSqlFact]
    public async Task The_migration_gives_the_permissions_to_the_agreed_roles_and_running_it_again_changes_nothing()
    {
        // The fixture creates TENANT_ADMIN and OWNER; the rest of the standard roles are added here, with no permissions.
        var company = await fixture.CreateTenantAsync(Unique("fuel-mig"), enableTravel: false);
        await using (var db = fixture.OpenDb())
        {
            await db.ExecuteAsync("""
                INSERT INTO Roles (TenantId, Name, Code, IsSystem, IsActive, CreatedAt)
                SELECT @TenantId, @Code, @Code, 1, 1, GETUTCDATE()
                WHERE NOT EXISTS (SELECT 1 FROM Roles WHERE TenantId = @TenantId AND Code = @Code);
                """, TenantRolePermissionTemplates.StandardRoles.Select(r => new { company.TenantId, Code = r.RoleCode }));
        }
        (await FuelGrantsAsync(company.TenantId)).Should().BeEmpty();

        await FuelPermissionGrantsMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);

        string[] expected =
        [
            "TENANT_ADMIN FuelSensor.View", "TENANT_ADMIN FuelSensor.Manage", "TENANT_ADMIN FuelConfig.Manage",
            "GPS_OPERATOR FuelSensor.View", "GPS_OPERATOR FuelSensor.Manage",
            "OWNER FuelSensor.View", "FLEET_MANAGER FuelSensor.View",
        ];
        (await FuelGrantsAsync(company.TenantId)).Should().BeEquivalentTo(expected);
        (await FuelGrantsAsync(PlatformTenant.Id)).Where(g => g.StartsWith("SUPER_ADMIN ")).Should().BeEquivalentTo(
            "SUPER_ADMIN FuelSensor.View", "SUPER_ADMIN FuelSensor.Manage", "SUPER_ADMIN FuelConfig.Manage");

        var before = await AllGrantsAsync();
        await FuelPermissionGrantsMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        (await AllGrantsAsync()).Should().Be(before);
    }

    private async Task<List<string>> FuelGrantsAsync(int tenantId)
    {
        await using var db = fixture.OpenDb();
        return (await db.QueryAsync<string>("""
            SELECT r.Code + N' ' + p.PermissionCode
            FROM RolePermissions rp
            INNER JOIN Roles r ON r.Id = rp.RoleId
            INNER JOIN Permissions p ON p.Id = rp.PermissionId
            WHERE r.TenantId = @TenantId AND (p.PermissionCode LIKE N'FuelSensor.%' OR p.PermissionCode LIKE N'FuelConfig.%')
            """, new { TenantId = tenantId })).ToList();
    }

    private async Task<int> AllGrantsAsync()
    {
        await using var db = fixture.OpenDb();
        return await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM RolePermissions");
    }
}
