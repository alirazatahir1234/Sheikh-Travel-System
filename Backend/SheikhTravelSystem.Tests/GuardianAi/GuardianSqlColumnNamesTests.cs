using System.Text.RegularExpressions;
using Dapper;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.GuardianAi;

/// <summary>
/// Source guard for one class of runtime failure: a query that reads a column called <c>Timestamp</c> from a
/// table that has none. <c>GpsPositions</c> keeps its time in <c>RecordedAt</c> and
/// <c>VehicleCurrentLocation</c> in <c>LastUpdate</c>; SQL Server reports the mistake
/// ("Invalid column name 'Timestamp'") only when the query runs, so it compiles and passes every other test.
/// The guard reads the raw-string SQL blocks of the backend projects; SQL built from ordinary string
/// literals is not covered.
/// </summary>
public class GuardianSqlColumnNamesTests
{
    private static readonly string[] TablesWithoutTimestampColumn = ["GpsPositions", "VehicleCurrentLocation"];

    // These do have a Timestamp column, so a block that also reads one of them may name it.
    private static readonly string[] TablesWithTimestampColumn = ["GpsAlertEvents", "VehicleTracking"];

    private static readonly string[] ScannedProjects =
        ["SheikhTravelSystem.Infrastructure", "SheikhTravelSystem.Application", "SheikhTravelSystem.API"];

    [Fact]
    public void No_sql_block_reads_a_Timestamp_column_from_GpsPositions_or_VehicleCurrentLocation()
    {
        var backend = FindBackendRoot();
        var offenders = new List<string>();

        foreach (var project in ScannedProjects)
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(backend, project), "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(backend, file).Replace('\\', '/');
                if (relative.Contains("/bin/") || relative.Contains("/obj/")) continue;

                // Raw string literals: every odd segment between """ markers is the text of one block.
                var segments = File.ReadAllText(file).Split("\"\"\"");
                var line = 1;
                for (var i = 0; i < segments.Length; i++)
                {
                    if (i % 2 == 1 && ReadsTimestampFromATableWithoutIt(segments[i]))
                        offenders.Add($"{relative}:{line}");
                    line += segments[i].Count(c => c == '\n');
                }
            }
        }

        offenders.Should().BeEmpty(
            "GpsPositions has RecordedAt and VehicleCurrentLocation has LastUpdate; neither has a Timestamp column " +
            "(write \"RecordedAt AS Timestamp\" when the result needs that name)");
    }

    [Theory]
    [InlineData("SELECT TOP 1 vcl.Timestamp FROM dbo.VehicleCurrentLocation vcl WHERE vcl.VehicleId = v.Id", true)]
    [InlineData("SELECT Latitude, Speed, Timestamp FROM dbo.GpsPositions WHERE Timestamp >= @SinceUtc ORDER BY Timestamp", true)]
    [InlineData("SELECT p.[Timestamp] FROM GpsPositions p", true)]
    [InlineData("SELECT TOP 1 vcl.LastUpdate FROM dbo.VehicleCurrentLocation vcl WHERE vcl.VehicleId = v.Id", false)]
    [InlineData("SELECT Speed, RecordedAt AS Timestamp FROM GpsPositions WHERE RecordedAt >= @FromDate", false)]
    [InlineData("INSERT INTO GpsPositions (VehicleId, RecordedAt) VALUES (@VehicleId, @Timestamp)", false)]
    [InlineData("INSERT INTO GpsPositions (VehicleId, RecordedAt) SELECT VehicleId, Timestamp FROM VehicleTracking", false)]
    [InlineData("SELECT ga.Timestamp FROM dbo.GpsAlertEvents ga", false)]
    public void The_guard_tells_a_wrong_column_from_an_alias_or_a_parameter(string sql, bool expected)
        => ReadsTimestampFromATableWithoutIt(sql).Should().Be(expected);

    private static bool ReadsTimestampFromATableWithoutIt(string sql)
    {
        if (!TablesWithoutTimestampColumn.Any(table => MentionsTable(sql, table))) return false;
        if (TablesWithTimestampColumn.Any(table => MentionsTable(sql, table))) return false;

        var withoutAliases = Regex.Replace(sql, @"\bAS\s+\[?Timestamp\]?", string.Empty, RegexOptions.IgnoreCase);
        // "@Timestamp" is a parameter and "LastTimestamp" another name; neither is the column.
        return Regex.IsMatch(withoutAliases, @"(?<![@\w])Timestamp\b", RegexOptions.IgnoreCase);
    }

    private static bool MentionsTable(string sql, string table)
        => Regex.IsMatch(sql, $@"\b{table}\b", RegexOptions.IgnoreCase);

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(Path.Combine(backend, "SheikhTravelSystem.Infrastructure")))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend/ root.");
    }
}

/// <summary>
/// The backup-tracker query that named a missing column, and the failover sweep built on it, run on a real
/// SQL Server (the throwaway database of <see cref="TravelNexusLiveDbFixture"/>). Skipped unless
/// <see cref="TravelLiveSqlFactAttribute.ConnectionEnv"/> is set.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class GuardianDualTrackerLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private async Task<TenantSeed> NewCompanyAsync(string prefix)
        => await fixture.CreateTenantAsync($"{prefix}-{Guid.NewGuid():N}"[..24], enableTravel: false);

    private async Task<int> NewVehicleAsync(int tenantId)
    {
        await using var conn = fixture.OpenDb();
        return await conn.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (TenantId, Name, RegistrationNumber)
            OUTPUT INSERTED.Id VALUES (@TenantId, N'Guardian test vehicle', @Plate);
            """, new { TenantId = tenantId, Plate = $"GRD-{Guid.NewGuid():N}"[..16] });
    }

    private async Task SetLiveLocationAsync(int vehicleId, DateTime lastUpdateUtc)
    {
        await using var conn = fixture.OpenDb();
        await conn.ExecuteAsync("""
            INSERT INTO VehicleCurrentLocation (VehicleId, Latitude, Longitude, LastUpdate)
            VALUES (@VehicleId, 24.8607, 67.0011, @LastUpdate);
            """, new { VehicleId = vehicleId, LastUpdate = lastUpdateUtc });
    }

    private async Task AddBackupTrackerAsync(int tenantId, int vehicleId, string failoverState)
    {
        await using var conn = fixture.OpenDb();
        await conn.ExecuteAsync("""
            INSERT INTO dbo.VehicleBackupTrackers (TenantId, VehicleId, BackupImei, FailoverState)
            VALUES (@TenantId, @VehicleId, @Imei, @State);
            """, new { TenantId = tenantId, VehicleId = vehicleId, Imei = $"86{Random.Shared.NextInt64(1_000_000_000_000, 9_999_999_999_999)}", State = failoverState });
    }

    [TravelLiveSqlFact]
    public async Task Backup_trackers_carry_the_primary_trackers_last_update_and_stay_inside_their_company()
    {
        var owner = await NewCompanyAsync("grd-trk-a");
        var other = await NewCompanyAsync("grd-trk-b");
        var vehicleId = await NewVehicleAsync(owner.TenantId);
        var lastUpdate = new DateTime(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc);
        await SetLiveLocationAsync(vehicleId, lastUpdate);
        await AddBackupTrackerAsync(owner.TenantId, vehicleId, GuardianDualTrackerEvaluator.StateStandby);

        using var scope = fixture.Provider.CreateScope();
        var trackers = scope.ServiceProvider.GetRequiredService<IGuardianDualTrackerService>();

        var own = (await trackers.GetBackupTrackersAsync(owner.TenantId, vehicleId)).Should().ContainSingle().Subject;
        own.TenantId.Should().Be(owner.TenantId);
        own.PrimaryLastSeenAt.Should().Be(lastUpdate);

        (await trackers.GetBackupTrackersAsync(other.TenantId, vehicleId)).Should().BeEmpty();
        (await trackers.GetBackupTrackersAsync(other.TenantId)).Should().NotContain(t => t.VehicleId == vehicleId);
    }

    [TravelLiveSqlFact]
    public async Task The_failover_sweep_returns_a_tracker_to_standby_once_the_primary_reports_again()
    {
        var company = await NewCompanyAsync("grd-sweep");
        var vehicleId = await NewVehicleAsync(company.TenantId);
        await SetLiveLocationAsync(vehicleId, DateTime.UtcNow);
        await AddBackupTrackerAsync(company.TenantId, vehicleId, GuardianDualTrackerEvaluator.StateFailoverActive);

        using var scope = fixture.Provider.CreateScope();
        var trackers = scope.ServiceProvider.GetRequiredService<IGuardianDualTrackerService>();

        var transitions = await trackers.EvaluateFailoverHealthSweepAsync();

        transitions.Should().BeGreaterThanOrEqualTo(1);
        (await trackers.GetBackupTrackersAsync(company.TenantId, vehicleId)).Should().ContainSingle()
            .Which.FailoverState.Should().Be(GuardianDualTrackerEvaluator.StateStandby);
        (await trackers.GetFailoverLogsAsync(company.TenantId, vehicleId)).Should().ContainSingle()
            .Which.EventType.Should().Be("PrimaryRestored");
    }
}
