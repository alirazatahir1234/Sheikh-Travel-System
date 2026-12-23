using System.Text.RegularExpressions;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;

namespace SheikhTravelSystem.Tests.Assignments;

/// <summary>
/// Fleet-v2 QA gaps (2026-11-30): the driver ranking waited ~51 s on the Traccar trips fan-out, trip dispatch
/// opened a second Active assignment on a vehicle (ASN-001001 / ASN-001005), and the rows already broken needed
/// a repair. SQL-text checks, like the other repository tests here.
/// </summary>
public class FleetV2QaGapsTests
{
    /* ---------------- driver ranking: saved trips only ---------------- */

    [Fact]
    public void Trips_query_defaults_to_the_full_path()
        => Assert.False(new GetGpsTripsQuery(null, null, null).PersistedOnly);

    [Fact]
    public void Driver_ranking_asks_for_saved_trips_only()
    {
        var body = Squash(Method(ReadRepo("GpsTrackingRepository.cs"), "GetDriverScoreRankingAsync"));
        Assert.Contains("Unpaged: true, PersistedOnly: true, IgnoreDataScope: request.CompanyWide)", body);
    }

    [Fact]
    public void Saved_trips_only_skips_traccar_and_the_enrichers()
    {
        var trips = Squash(Method(ReadRepo("GpsTrackingRepository.cs"), "GetGpsTripsAsync"));
        Assert.Contains("if (!request.PersistedOnly) { allTrips = await EnrichTripEndpointsFromPositionsAsync(", trips);
        Assert.Contains("request.PersistedOnly)", trips); // passed on to the single-vehicle path

        var helpers = ReadRepo("GpsTrackingRepository.MovedHelpers.cs");
        var fleet = Squash(PrivateMethod(helpers, "HandleFleetWideAsync"));
        Assert.Contains("if (!request.PersistedOnly && opts.IsConfigured && opts.Enabled)", fleet);

        var single = Squash(PrivateMethod(helpers, "HandleSingleVehicleAsync"));
        Assert.Contains("if (!persistedOnly && opts.IsConfigured && opts.Enabled && source.TraccarDeviceId.HasValue)", single);
        Assert.Contains("if (!persistedOnly && opts.IsConfigured && opts.Enabled && !source.TraccarDeviceId.HasValue)", single);
        Assert.Contains("WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0", single);
    }

    /* ---------------- trip dispatch: one open assignment per vehicle and driver ---------------- */

    [Fact]
    public void Trip_dispatch_keeps_an_existing_hold_and_otherwise_closes_the_others_before_inserting()
    {
        var body = Squash(Method(ReadRepo("Sql", "TripLifecycleSql.cs"), "EnsureAssignmentHistoryAsync"));

        var check = body.IndexOf("WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND DriverId = @DriverId AND IsDeleted = 0 AND Status IN (N'Active', N'Scheduled')", StringComparison.Ordinal);
        var early = body.IndexOf("if (holdsVehicle) return;", StringComparison.Ordinal);
        var close = body.IndexOf("DriverAssignmentOps.CompleteActiveAssignmentsAsync( connection, tenantId, driverId, vehicleId, transaction, ct);", StringComparison.Ordinal);
        var insert = body.IndexOf("INSERT INTO AssignmentHistory", StringComparison.Ordinal);

        Assert.True(check >= 0, "hold check missing");
        Assert.True(early > check, "early return must follow the hold check");
        Assert.True(close > early, "other open assignments must be completed after the hold check");
        Assert.True(insert > close, "the trip row must go in after the others are completed");
        // The hold check no longer depends on the booking / trip marker: any open row of this driver on this vehicle counts.
        Assert.DoesNotContain("Notes LIKE @TripMarker", body[..insert]);
    }

    [Fact]
    public void Completing_other_assignments_stays_inside_the_tenant()
    {
        var body = Squash(Method(ReadRepo("Sql", "DriverAssignmentOps.cs"), "CompleteActiveAssignmentsAsync"));
        Assert.Contains("WHERE TenantId = @TenantId AND Status IN (N'Active', N'Scheduled') AND IsDeleted = 0", body);
    }

    /* ---------------- startup repair ---------------- */

    [Fact]
    public void Repair_runs_after_every_other_migration()
    {
        var names = DatabaseMigrationRegistry.All.Select(m => m.Name).ToList();
        Assert.Equal("FleetAssignmentRepairMigration", names[^1]);
        Assert.Single(names, n => n == "FleetAssignmentRepairMigration");
    }

    [Fact]
    public void Repair_ranks_within_a_company_and_leaves_future_bookings_alone()
    {
        var sql = Squash(FleetAssignmentRepairMigration.RepairSql);

        Assert.Contains("PARTITION BY a.TenantId, a.VehicleId ORDER BY a.StartAt DESC, a.Id DESC", sql);
        Assert.Contains("PARTITION BY a.TenantId, a.DriverId ORDER BY a.StartAt DESC, a.Id DESC", sql);
        // only rows in effect now are ranked: Active, or Scheduled whose start has passed
        Assert.Equal(2, Regex.Matches(sql, Regex.Escape("(a.Status = N'Active' OR (a.Status = N'Scheduled' AND a.StartAt <= @Now))")).Count);
        // vehicle join keeps the company
        Assert.Contains("INNER JOIN Vehicles v ON v.Id = a.VehicleId AND v.TenantId = a.TenantId", sql);
        Assert.Contains("(v.IsDeleted = 1 OR v.Status = 4)", sql);
    }

    [Fact]
    public void Repair_is_one_transaction_that_completes_rows_with_a_changelog_entry()
    {
        var sql = Squash(FleetAssignmentRepairMigration.RepairSql);

        Assert.Contains("SET XACT_ABORT ON; BEGIN TRANSACTION;", sql);
        Assert.Contains("COMMIT TRANSACTION;", sql);
        Assert.Contains("INSERT INTO FleetAssignmentChangelog", sql);
        Assert.Contains("SET a.Status = N'Completed'", sql);
        Assert.True(sql.IndexOf("INSERT INTO FleetAssignmentChangelog", StringComparison.Ordinal)
                    < sql.IndexOf("SET a.Status = N'Completed'", StringComparison.Ordinal),
            "changelog rows are written while the rows are still open");
        // Idempotent: it only ever touches rows still Active/Scheduled, which it completes.
        Assert.DoesNotContain("DELETE", sql);
    }

    /* ---------------- helpers ---------------- */

    private static string Squash(string s) => Regex.Replace(s, @"\s+", " ");

    private static string Method(string source, string name)
    {
        var start = source.IndexOf($" {name}(", StringComparison.Ordinal);
        Assert.True(start >= 0, $"{name} not found");
        var next = Regex.Match(source[(start + 1)..], @"\n    (public|internal|private) ");
        return next.Success ? source.Substring(start, next.Index + 1) : source[start..];
    }

    private static string PrivateMethod(string source, string name) => Method(source, name);

    private static string ReadRepo(params string[] parts)
    {
        var path = Path.Combine(new[] { AppContext.BaseDirectory, "..", "..", "..", "..",
            "SheikhTravelSystem.Infrastructure", "Persistence", "Repositories" }.Concat(parts).ToArray());
        return File.ReadAllText(Path.GetFullPath(path));
    }
}
