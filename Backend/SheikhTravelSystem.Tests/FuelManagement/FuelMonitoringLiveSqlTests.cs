using System.Net;
using System.Text.Json;
using Dapper;
using FluentAssertions;
using FluentAssertions.Execution;
using MediatR;
using SheikhTravelSystem.Application.Features.FuelManagement.Commands;
using SheikhTravelSystem.Application.Features.FuelManagement.DTOs;
using SheikhTravelSystem.Application.Features.FuelManagement.Queries;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.FuelManagement;

/// <summary>
/// The fuel dashboard, monitoring, event and report queries on a real SQL Server. All seven used to fail there
/// (columns that do not exist, untyped NULLs), which tests with a mocked database cannot see. Runs on the throwaway
/// database of <see cref="TravelNexusLiveDbFixture"/>; without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class FuelMonitoringLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private sealed record Fleet(TenantSeed Company, int VehicleId, int DriverId);

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    /// <summary>A company with one van, its driver, a sensor, a current level of <paramref name="liters"/> and one row of every fuel record.</summary>
    private async Task<Fleet> FleetAsync(string name, decimal liters)
    {
        var company = await fixture.CreateTenantAsync(Unique($"fm-{name}"), enableTravel: false);
        await using var db = fixture.OpenDb();
        var vehicle = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (TenantId, Name, RegistrationNumber) OUTPUT INSERTED.Id VALUES (@TenantId, @Name, @Plate);
            """, new { company.TenantId, Name = $"Van {name}", Plate = Unique("FM") });
        var driver = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Drivers (TenantId, FullName, Phone) OUTPUT INSERTED.Id VALUES (@TenantId, @Name, @Phone);
            """, new { company.TenantId, Name = $"Driver {name}", Phone = Unique("0300") });

        int sensor;
        using (var session = fixture.Open(company))
            sensor = await session.Ok(new RegisterFuelSensorCommand(
                new RegisterFuelSensorRequest(vehicle, FuelSensorType.Analog, "Test probe", 60m, null, 0.5m, 4.5m, null)));

        var now = DateTime.UtcNow;
        await db.ExecuteAsync("""
            INSERT INTO VehicleCurrentLocation (VehicleId, DriverId, Latitude, Longitude, Ignition, LastUpdate, CalibratedFuelLiters, FuelPercentage, LastFuelReadingAt)
            VALUES (@Vehicle, @Driver, 32.2, 74.6, 1, @Now, @Liters, 50, @Now);
            INSERT INTO FuelReadings (TenantId, VehicleId, FuelSensorId, RawValue, CalibratedLiters, FuelPercentage, DeviceTimestamp)
            VALUES (@TenantId, @Vehicle, @Sensor, 2.5, @Liters, 50, @HourAgo);
            INSERT INTO FuelRefillEvents (TenantId, VehicleId, DriverId, PreviousLevelLiters, NewLevelLiters, FuelAddedLiters, EventTime)
            VALUES (@TenantId, @Vehicle, @Driver, 5, @Liters, @Liters - 5, @HourAgo);
            INSERT INTO FuelTheftAlerts (TenantId, VehicleId, PreviousLevelLiters, CurrentLevelLiters, FuelLostLiters, Severity, EventTime)
            VALUES (@TenantId, @Vehicle, @Liters + 10, @Liters, 10, N'High', @HourAgo);
            INSERT INTO FuelConsumptionRecords (TenantId, VehicleId, DriverId, PeriodType, PeriodStart, PeriodEnd, FuelConsumedLiters, DistanceKm, KmPerLiter)
            VALUES (@TenantId, @Vehicle, @Driver, N'Daily', @TwoDaysAgo, @DayAgo, @Liters, 100, 8);
            INSERT INTO FuelLogs (TenantId, VehicleId, Liters, PricePerLiter, TotalCost, FuelDate)
            VALUES (@TenantId, @Vehicle, 12, 100, 1200, @Now);
            """, new
        {
            company.TenantId, Vehicle = vehicle, Driver = driver, Sensor = sensor, Liters = liters, Now = now,
            HourAgo = now.AddHours(-1), DayAgo = now.AddDays(-1), TwoDaysAgo = now.AddDays(-2)
        });
        return new Fleet(company, vehicle, driver);
    }

    private static IEnumerable<string> Paths(int vehicleId) =>
    [
        "/api/fuel/dashboard", "/api/fuel/fleet-status", $"/api/fuel/vehicles/{vehicleId}/current",
        $"/api/fuel/vehicles/{vehicleId}/history", "/api/fuel/refill-events", "/api/fuel/alerts", "/api/fuel/reports/consumption",
    ];

    [TravelLiveSqlFact]
    public async Task Every_endpoint_answers_200_over_HTTP_with_records_and_without_any()
    {
        var full = await FleetAsync("full", 30m);
        var bare = await fixture.CreateTenantAsync(Unique("fm-bare"), enableTravel: false);
        int bareVan;
        await using (var db = fixture.OpenDb())
            bareVan = await db.ExecuteScalarAsync<int>("""
                INSERT INTO Vehicles (TenantId, Name, RegistrationNumber) OUTPUT INSERTED.Id VALUES (@TenantId, N'Bare van', @Plate);
                """, new { bare.TenantId, Plate = Unique("FM") });

        var failed = new List<string>();
        foreach (var (company, vehicleId) in new[] { (full.Company, full.VehicleId), (bare, bareVan) })
        {
            using var session = fixture.Open(company);
            await using var api = await FuelApiHost.StartAsync(session.Get<ISender>());
            foreach (var path in Paths(vehicleId))
            {
                var response = await api.SendAsync("GET", path, "Fuel.View");
                var body = await response.Content.ReadAsStringAsync();
                if (response.StatusCode != HttpStatusCode.OK || !JsonDocument.Parse(body).RootElement.GetProperty("success").GetBoolean())
                    failed.Add($"{company.Slug} {path}: {(int)response.StatusCode}");
            }
        }

        failed.Should().BeEmpty();
    }

    [TravelLiveSqlFact]
    public async Task Each_query_returns_the_companys_own_records_and_nothing_of_another_company()
    {
        var a = await FleetAsync("A", 30m);
        var b = await FleetAsync("B", 44m);
        using var session = fixture.Open(a.Company);

        var status = (await session.Ok(new GetFleetFuelStatusQuery())).Should().ContainSingle().Subject;
        status.VehicleName.Should().Be("Van A");
        status.DriverName.Should().Be("Driver A");
        status.CurrentFuelLiters.Should().Be(30m);
        status.TankCapacityLiters.Should().Be(60m);
        status.EstimatedRangeKm.Should().BeNull();
        status.Status.Should().Be("Normal");
        (await session.Ok(new GetVehicleFuelCurrentQuery(a.VehicleId))).Should().Be(status);
        (await session.Send(new GetVehicleFuelCurrentQuery(b.VehicleId))).Success.Should().BeFalse();

        var reading = (await session.Ok(new GetVehicleFuelHistoryQuery(a.VehicleId))).Should().ContainSingle().Subject;
        reading.VehicleName.Should().Be("Van A");
        reading.CalibratedLiters.Should().Be(30m);
        (await session.Ok(new GetVehicleFuelHistoryQuery(b.VehicleId))).Should().BeEmpty();

        var refill = (await session.Ok(new GetFuelRefillEventsQuery())).Should().ContainSingle().Subject;
        (refill.VehicleName, refill.DriverName, refill.FuelAddedLiters).Should().Be(("Van A", "Driver A", 25m));
        (await session.Ok(new GetFuelRefillEventsQuery(b.VehicleId))).Should().BeEmpty();

        var theft = (await session.Ok(new GetFuelTheftAlertsQuery())).Should().ContainSingle().Subject;
        (theft.VehicleName, theft.FuelLostLiters, theft.AlertStatus).Should().Be(("Van A", 10m, "Open"));
        (await session.Ok(new GetFuelTheftAlertsQuery(b.VehicleId))).Should().BeEmpty();

        var record = (await session.Ok(new GetFuelConsumptionReportQuery())).Should().ContainSingle().Subject;
        (record.VehicleName, record.DriverName, record.KmPerLiter).Should().Be(("Van A", "Driver A", 8m));
        (await session.Ok(new GetFuelConsumptionReportQuery(b.VehicleId))).Should().BeEmpty();
    }

    [TravelLiveSqlFact]
    public async Task The_dashboard_counts_the_companys_own_refills_and_unsolved_theft_alerts()
    {
        var a = await FleetAsync("A", 30m);
        await FleetAsync("B", 44m);
        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("""
                INSERT INTO FuelRefillEvents (TenantId, VehicleId, PreviousLevelLiters, NewLevelLiters, FuelAddedLiters, EventTime)
                VALUES (@TenantId, @VehicleId, 5, 20, 15, DATEADD(DAY, -8, GETUTCDATE()));
                INSERT INTO FuelTheftAlerts (TenantId, VehicleId, PreviousLevelLiters, CurrentLevelLiters, FuelLostLiters, Severity, AlertStatus, EventTime)
                VALUES (@TenantId, @VehicleId, 30, 20, 10, N'Low', N'Investigating', GETUTCDATE()),
                       (@TenantId, @VehicleId, 30, 20, 10, N'Low', N'FalsePositive', GETUTCDATE());
                """, new { a.Company.TenantId, a.VehicleId });
        using var session = fixture.Open(a.Company);

        (await session.Ok(new GetFuelDashboardQuery())).Should().Be(new FuelDashboardDto(
            TotalFuelAvailableLiters: 30m, TodayConsumptionLiters: 12m, TodayFuelExpensesPkr: 1200m,
            RefuelingEventsThisWeek: 1, OpenTheftAlerts: 2, AverageKmPerLiter: null, VehiclesWithSensors: 1, TotalVehicles: 1));

        var open = (await session.Ok(new GetFuelTheftAlertsQuery(Status: "Open"))).Should().ContainSingle().Subject;
        await session.Ok(new ResolveFuelTheftAlertCommand(open.Id, new ResolveFuelTheftAlertRequest("Resolved", "Checked")));
        (await session.Ok(new GetFuelDashboardQuery())).OpenTheftAlerts.Should().Be(1);
    }

    [TravelLiveSqlFact]
    public async Task A_moved_vehicle_shows_nothing_across_companies()
    {
        var old = await FleetAsync("old", 30m);
        var next = await fixture.CreateTenantAsync(Unique("fm-next"), enableTravel: false);
        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("UPDATE Vehicles SET TenantId = @To, Name = N'Private name' WHERE Id = @Id", new { To = next.TenantId, Id = old.VehicleId });

        using var everyLeak = new AssertionScope(); // report all of them, not only the first

        // The old company no longer sees the vehicle or its new name.
        using (var session = fixture.Open(old.Company))
        {
            (await session.Ok(new GetFleetFuelStatusQuery())).Should().BeEmpty();
            (await session.Ok(new GetVehicleFuelHistoryQuery(old.VehicleId))).Should().BeEmpty();
            (await session.Ok(new GetFuelRefillEventsQuery())).Should().BeEmpty();
            (await session.Ok(new GetFuelTheftAlertsQuery())).Should().BeEmpty();
            (await session.Ok(new GetFuelConsumptionReportQuery())).Should().BeEmpty();
            var dashboard = await session.Ok(new GetFuelDashboardQuery());
            (dashboard.RefuelingEventsThisWeek, dashboard.OpenTheftAlerts, dashboard.VehiclesWithSensors).Should().Be((0, 0, 0));
        }

        // The new company sees its vehicle, but not the old company's driver or sensor.
        using (var session = fixture.Open(next))
        {
            var status = (await session.Ok(new GetFleetFuelStatusQuery())).Should().ContainSingle().Subject;
            (status.VehicleName, status.DriverId, status.DriverName, status.Status).Should().Be(("Private name", null, null, "NoSensor"));
            (await session.Ok(new GetVehicleFuelCurrentQuery(old.VehicleId))).Should().Be(status);
        }
    }

    [TravelLiveSqlFact]
    public async Task Date_filters_are_applied_and_an_empty_range_gives_an_empty_list()
    {
        var a = await FleetAsync("A", 30m);
        using var session = fixture.Open(a.Company);
        var (from, to) = (DateTime.UtcNow.AddDays(-20), DateTime.UtcNow.AddDays(-10));

        (await session.Ok(new GetVehicleFuelHistoryQuery(a.VehicleId, from, to))).Should().BeEmpty();
        (await session.Ok(new GetFuelRefillEventsQuery(null, from, to))).Should().BeEmpty();
        (await session.Ok(new GetFuelTheftAlertsQuery(null, null, from, to))).Should().BeEmpty();
        (await session.Ok(new GetFuelConsumptionReportQuery(null, null, "Daily", from, to))).Should().BeEmpty();

        var wide = DateTime.UtcNow.AddDays(1);
        (await session.Ok(new GetVehicleFuelHistoryQuery(a.VehicleId, from, wide))).Should().ContainSingle();
        (await session.Ok(new GetFuelRefillEventsQuery(null, from, wide))).Should().ContainSingle();
        (await session.Ok(new GetFuelTheftAlertsQuery(null, null, from, wide))).Should().ContainSingle();
        (await session.Ok(new GetFuelConsumptionReportQuery(null, null, "Daily", from, wide))).Should().ContainSingle();
    }
}
