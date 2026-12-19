using Dapper;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Infrastructure.Services.Gps;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Vehicles;

/// <summary>
/// The odometer a user enters (<c>Vehicles.CurrentMileage</c>) moves forward with the tracker's distance
/// counter, on a real SQL Server. Runs on the throwaway database of <see cref="TravelNexusLiveDbFixture"/>;
/// without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED. Every test makes its own vehicles.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class VehicleOdometerTrackingLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static readonly DateTime T0 = new(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc);

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    private async Task<int> VehicleAsync(int tenantId, decimal currentMileage)
    {
        await using var db = fixture.OpenDb();
        return await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (TenantId, Name, RegistrationNumber, CurrentMileage)
            OUTPUT INSERTED.Id VALUES (@TenantId, N'Odometer test van', @Plate, @CurrentMileage);
            """, new { TenantId = tenantId, Plate = Unique("ODO"), CurrentMileage = currentMileage });
    }

    private async Task<decimal> OdometerAsync(int vehicleId)
    {
        await using var db = fixture.OpenDb();
        return await db.ExecuteScalarAsync<decimal>("SELECT CurrentMileage FROM Vehicles WHERE Id = @Id", new { Id = vehicleId });
    }

    /// <summary>One position through the production ingestion path (no tracker row, as from a phone or sync without a device).</summary>
    private async Task FixAsync(int vehicleId, decimal? trackerKm, DateTime at)
    {
        await using var db = fixture.OpenDb();
        await new GpsPositionIngestionHelper().IngestAsync(
            db,
            new IngestPositionDto(vehicleId, null, null, null, 32.26, 74.66, 0m, TotalDistanceKm: trackerKm),
            at);
    }

    private async Task DeviceFixAsync(int tenantId, int vehicleId, int deviceId, decimal trackerKm, DateTime at)
    {
        await using var db = fixture.OpenDb();
        await GpsPositionIngestionHelper.AdvanceOdometerAsync(db, tenantId, vehicleId, deviceId, trackerKm, at, CancellationToken.None);
    }

    [TravelLiveSqlFact]
    public async Task The_migration_added_three_empty_columns_and_running_it_again_keeps_the_odometer()
    {
        var company = await fixture.CreateTenantAsync(Unique("odo-mig"), enableTravel: false);
        var van = await VehicleAsync(company.TenantId, 77990m);
        await FixAsync(van, 12036m, T0);

        await using (var db = fixture.OpenDb())
        {
            (await db.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM sys.columns
                WHERE object_id = OBJECT_ID('dbo.Vehicles') AND is_nullable = 1
                  AND name IN (N'OdometerTrackerKm', N'OdometerTrackerDeviceId', N'OdometerTrackerAt');
                """)).Should().Be(3);
        }

        await VehicleOdometerTrackingMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        await VehicleOdometerTrackingMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);

        (await OdometerAsync(van)).Should().Be(77990m);
    }

    [TravelLiveSqlFact]
    public async Task The_entered_odometer_grows_by_what_the_tracker_counted_after_it()
    {
        var company = await fixture.CreateTenantAsync(Unique("odo-grow"), enableTravel: false);
        var van = await VehicleAsync(company.TenantId, 77990m);

        await FixAsync(van, 12036m, T0);
        (await OdometerAsync(van)).Should().Be(77990m, "the first reading is only remembered");

        await FixAsync(van, 12040.5m, T0.AddMinutes(10));
        await FixAsync(van, 12050m, T0.AddMinutes(20));
        (await OdometerAsync(van)).Should().Be(78004m);
    }

    [TravelLiveSqlFact]
    public async Task A_new_value_entered_by_hand_keeps_growing_from_there()
    {
        var company = await fixture.CreateTenantAsync(Unique("odo-edit"), enableTravel: false);
        var van = await VehicleAsync(company.TenantId, 77990m);
        await FixAsync(van, 12036m, T0);

        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("UPDATE Vehicles SET CurrentMileage = 78500 WHERE Id = @Id", new { Id = van });

        await FixAsync(van, 12046m, T0.AddMinutes(10));
        (await OdometerAsync(van)).Should().Be(78510m);
    }

    [TravelLiveSqlFact]
    public async Task An_older_fix_arriving_late_adds_nothing()
    {
        var company = await fixture.CreateTenantAsync(Unique("odo-late"), enableTravel: false);
        var van = await VehicleAsync(company.TenantId, 1000m);
        await FixAsync(van, 500m, T0);
        await FixAsync(van, 520m, T0.AddMinutes(30));

        await FixAsync(van, 510m, T0.AddMinutes(15));
        await FixAsync(van, 525m, T0.AddMinutes(40));

        (await OdometerAsync(van)).Should().Be(1025m);
    }

    [TravelLiveSqlFact]
    public async Task A_counter_reset_or_a_huge_jump_adds_nothing_and_counting_goes_on_from_the_new_reading()
    {
        var company = await fixture.CreateTenantAsync(Unique("odo-jump"), enableTravel: false);
        var van = await VehicleAsync(company.TenantId, 1000m);
        await FixAsync(van, 500m, T0);

        await FixAsync(van, 3m, T0.AddMinutes(10));          // counter reset
        await FixAsync(van, 13m, T0.AddMinutes(20));         // +10
        await FixAsync(van, 5013m, T0.AddMinutes(30));       // bad 5,000 km jump
        await FixAsync(van, 5020m, T0.AddMinutes(40));       // +7

        (await OdometerAsync(van)).Should().Be(1017m);
    }

    [TravelLiveSqlFact]
    public async Task A_different_tracker_starts_over_without_adding_its_counter()
    {
        var company = await fixture.CreateTenantAsync(Unique("odo-dev"), enableTravel: false);
        var van = await VehicleAsync(company.TenantId, 1000m);
        await DeviceFixAsync(company.TenantId, van, 11, 500m, T0);
        await DeviceFixAsync(company.TenantId, van, 11, 510m, T0.AddMinutes(10));   // +10

        await DeviceFixAsync(company.TenantId, van, 12, 900m, T0.AddMinutes(20));   // new tracker
        await DeviceFixAsync(company.TenantId, van, 12, 905m, T0.AddMinutes(30));   // +5

        (await OdometerAsync(van)).Should().Be(1015m);
    }

    [TravelLiveSqlFact]
    public async Task A_vehicle_whose_odometer_was_never_entered_starts_at_the_tracker_reading()
    {
        var company = await fixture.CreateTenantAsync(Unique("odo-zero"), enableTravel: false);
        var van = await VehicleAsync(company.TenantId, 0m);

        await FixAsync(van, 12036m, T0);
        await FixAsync(van, 12040m, T0.AddMinutes(10));

        (await OdometerAsync(van)).Should().Be(12040m);
    }

    [TravelLiveSqlFact]
    public async Task A_fix_without_a_tracker_counter_changes_nothing()
    {
        var company = await fixture.CreateTenantAsync(Unique("odo-none"), enableTravel: false);
        var van = await VehicleAsync(company.TenantId, 0m);

        await FixAsync(van, null, T0);

        (await OdometerAsync(van)).Should().Be(0m);
        await using var db = fixture.OpenDb();
        (await db.ExecuteScalarAsync<decimal?>("SELECT OdometerTrackerKm FROM Vehicles WHERE Id = @Id", new { Id = van }))
            .Should().BeNull();
    }

    [TravelLiveSqlFact]
    public async Task Another_companys_vehicle_is_never_changed()
    {
        var mine = await fixture.CreateTenantAsync(Unique("odo-a"), enableTravel: false);
        var other = await fixture.CreateTenantAsync(Unique("odo-b"), enableTravel: false);
        var otherVan = await VehicleAsync(other.TenantId, 5000m);

        await DeviceFixAsync(mine.TenantId, otherVan, 11, 100m, T0);
        await DeviceFixAsync(mine.TenantId, otherVan, 11, 150m, T0.AddMinutes(10));

        (await OdometerAsync(otherVan)).Should().Be(5000m);
        await using var db = fixture.OpenDb();
        (await db.ExecuteScalarAsync<decimal?>("SELECT OdometerTrackerKm FROM Vehicles WHERE Id = @Id", new { Id = otherVan }))
            .Should().BeNull();
    }
}
