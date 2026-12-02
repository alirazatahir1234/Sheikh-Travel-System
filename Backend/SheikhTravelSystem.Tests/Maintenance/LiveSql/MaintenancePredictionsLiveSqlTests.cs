using Dapper;
using FluentAssertions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;
using Xunit;

namespace SheikhTravelSystem.Tests.Maintenance.LiveSql;

/// <summary>Signals are stored per vehicle and day under the vehicle's own company; predictions and health read only that company's data.</summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class MaintenancePredictionsLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private async Task<(TenantSeed Company, int VehicleId)> CompanyWithVehicleAsync(string prefix)
    {
        var t = await fixture.CreateTenantAsync($"{prefix}-{Guid.NewGuid():N}"[..24], enableTravel: false);
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync("""
            IF NOT EXISTS (SELECT 1 FROM TenantBranding WHERE TenantId = @TenantId)
                INSERT INTO TenantBranding (TenantId, CurrencyCode, TimeZone) VALUES (@TenantId, N'PKR', N'Asia/Karachi');
            """, new { t.TenantId });
        var vehicleId = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (Name, RegistrationNumber, TenantId, BranchId, CurrentMileage, Status)
            OUTPUT INSERTED.Id VALUES (N'Every', @Plate, @TenantId, @BranchId, 11033, 1);
            """, new { Plate = $"BWY-{Random.Shared.Next(100, 999)}", t.TenantId, t.BranchId });
        return (t, vehicleId);
    }

    [TravelLiveSqlFact]
    public async Task Signals_are_kept_per_day_with_min_max_and_codes_and_feed_a_battery_prediction()
    {
        var (a, vehicleId) = await CompanyWithVehicleAsync("pr-signal");
        using var s = fixture.Open(a);
        var recorder = s.Get<IVehicleSignalRecorder>();
        var today = DateTime.UtcNow.Date;

        // Nine days of a falling resting voltage, written as the tracker would (the 5-minute throttle is per day).
        for (var i = 0; i < 9; i++)
        {
            var day = today.AddDays(i - 8).AddHours(2);
            await recorder.RecordAsync(vehicleId, [new(SignalNames.RestVoltage, 12.45m - 0.045m * i, null)], day);
        }
        await recorder.RecordAsync(vehicleId, [new(SignalNames.FaultCodes, null, "P0128")], today.AddHours(3));
        await recorder.RecordAsync(vehicleId, [new(SignalNames.FaultCodes, null, "P0301")], today.AddHours(4));
        await recorder.RecordAsync(vehicleId, [new(SignalNames.PowerVoltage, 13.9m, null)], today.AddHours(5));
        await recorder.RecordAsync(vehicleId, [new(SignalNames.PowerVoltage, 9.8m, null)], today.AddHours(6));

        await using (var db = fixture.OpenDb())
        {
            var codes = await db.QuerySingleAsync<(int TenantId, string Codes)>(
                "SELECT TenantId, Codes FROM VehicleSignalDaily WHERE VehicleId = @Id AND Day = @Day AND Signal = N'FaultCodes'",
                new { Id = vehicleId, Day = today });
            codes.Should().Be((a.TenantId, "P0128,P0301"), "the company comes from the vehicle; codes of the day are merged");
            (await db.QuerySingleAsync<(decimal Min, decimal Max)>(
                "SELECT MinValue, MaxValue FROM VehicleSignalDaily WHERE VehicleId = @Id AND Day = @Day AND Signal = N'PowerVoltage'",
                new { Id = vehicleId, Day = today })).Should().Be((9.8m, 13.9m));
        }

        var fleet = await s.Ok(new GetFleetPredictionsQuery());
        fleet.Predictions.Should().ContainSingle(p => p.VehicleId == vehicleId && p.Component == Components.Battery);
        fleet.Coverage.Single(c => c.Signal == "Voltage").Vehicles.Should().Be(1);
        fleet.Heatmap.Single(h => h.VehicleId == vehicleId).Score.Should().NotBeNull();
        fleet.CurrencyCode.Should().Be("PKR");

        var center = await s.Ok(new GetMaintenanceCommandCenterQuery());
        center.Attention.Should().Contain(x => x.Source == AttentionSources.FaultCode && x.VehicleId == vehicleId);

        await s.Ok(new SavePredictionFeedbackCommand(new PredictionFeedbackDto(vehicleId, Components.Battery, "Inaccurate", "Battery is new")));
        var after = await s.Ok(new GetFleetPredictionsQuery());
        after.Predictions.Single(p => p.Component == Components.Battery).Confidence
            .Should().Be(fleet.Predictions.Single(p => p.Component == Components.Battery).Confidence - 20);
    }

    [TravelLiveSqlFact]
    public async Task Vehicle_health_shows_the_tasks_cost_and_profile_of_that_vehicle()
    {
        var (a, vehicleId) = await CompanyWithVehicleAsync("pr-health");
        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("""
                INSERT INTO VehicleMaintenanceSchedules (TenantId, VehicleId, ServiceTypeName, IntervalType, IntervalValue, LastServiceMileage, NextDueMileage, Priority, IsActive)
                VALUES (@TenantId, @VehicleId, N'Engine oil & filter', N'Mileage', 5000, 6000, 11000, N'High', 1);
                INSERT INTO WorkOrders (TenantId, WorkOrderNumber, VehicleId, ServiceTypeName, MaintenanceType, Status, LaborCost, PartsCost, ClosedAt, OdometerOut, CurrencyCode, CreatedAt)
                VALUES (@TenantId, N'WO-H1', @VehicleId, N'Tyre rotation', N'Preventive', N'Closed', 1500, 3000, DATEADD(DAY, -20, SYSUTCDATETIME()), 10100, N'PKR', DATEADD(DAY, -21, SYSUTCDATETIME()));
                """, new { a.TenantId, VehicleId = vehicleId });

        using var s = fixture.Open(a);
        await s.Ok(new SaveVehicleMaintenanceProfileCommand(vehicleId, new VehicleProfileDto(DateTime.UtcNow.AddYears(2), 100_000, 2_500_000)));
        var h = await s.Ok(new GetVehicleHealthQuery(vehicleId));
        h.ServiceOverdue.Should().BeTrue("11,033 km is past the oil task's 11,000 km");
        h.Tasks.Should().ContainSingle().Which.Status.Should().Be("Overdue");
        h.Cost.Total.Should().Be(4_500m);
        h.Cost.Preventive.Should().Be(4_500m);
        h.Profile.ResaleValue.Should().Be(2_500_000m);
        h.Timeline.Should().Contain(t => t.Kind == "WorkOrder" && t.Title.Contains("WO-H1"));
        h.Components.Single(c => c.Component == Components.Tyres).Health.Should().NotBeNull("a tyre job is on record");
        h.Components.Single(c => c.Component == Components.Battery).Note.Should().Be("No data yet");
    }

    [TravelLiveSqlFact]
    public async Task No_prediction_method_reads_or_changes_another_companys_vehicle()
    {
        var (a, vehicleId) = await CompanyWithVehicleAsync("pr-iso-a");
        var (b, _) = await CompanyWithVehicleAsync("pr-iso-b");
        using (var sa = fixture.Open(a))
            await sa.Get<IVehicleSignalRecorder>().RecordAsync(vehicleId, [new(SignalNames.FaultCodes, null, "P0420")], DateTime.UtcNow);

        using var sb = fixture.Open(b);
        var repo = sb.Get<IMaintenancePredictionRepository>();
        var now = DateTime.UtcNow;

        (await repo.LoadFactsAsync(b.TenantId, vehicleId, now)).Vehicles.Should().BeEmpty();
        (await repo.LoadFactsAsync(b.TenantId, null, now)).Vehicles.Should().NotContain(v => v.VehicleId == vehicleId);
        (await repo.LoadVehicleHealthAsync(b.TenantId, vehicleId, now)).Should().BeNull();
        (await repo.SaveFeedbackAsync(b.TenantId, new PredictionFeedbackDto(vehicleId, Components.Engine, "Inaccurate", null), b.UserId)).Should().BeFalse();
        (await repo.SaveProfileAsync(b.TenantId, vehicleId, new VehicleProfileDto(null, null, 1), b.UserId)).Should().BeFalse();

        var fleetB = await sb.Ok(new GetFleetPredictionsQuery());
        fleetB.Heatmap.Should().NotContain(h => h.VehicleId == vehicleId);
        (await sb.Ok(new GetMaintenanceCommandCenterQuery())).Attention.Should().NotContain(x => x.VehicleId == vehicleId);

        await using var db = fixture.OpenDb();
        (await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM MaintenancePredictionFeedback WHERE VehicleId = @Id", new { Id = vehicleId })).Should().Be(0);
        (await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM VehicleMaintenanceProfile WHERE VehicleId = @Id", new { Id = vehicleId })).Should().Be(0);
    }
}
