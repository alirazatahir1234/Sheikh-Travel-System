using System.Text.RegularExpressions;
using FluentAssertions;

namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// SG-01: <c>TenantSchemaMigration</c> gave 20 tables <c>TenantId INT NOT NULL DEFAULT 1</c>, so an INSERT
/// that leaves the column out silently files the row under the platform company. GPS alerts and GPS trips
/// did exactly that for every company. These tests pin the fix and keep the pattern from coming back.
/// </summary>
public class Sg01GpsAlertTripTenantTests
{
    private static readonly string Backend = FindBackendRoot();

    /// <summary>The tables that received <c>TenantId ... DEFAULT 1</c> (TenantSchemaMigration).</summary>
    private static readonly string[] DefaultOneTables =
    [
        "Users", "Customers", "Vehicles", "Drivers", "Routes", "Bookings", "Payments",
        "FuelLogs", "Maintenance", "GpsDevices", "Geofences", "GpsAlertRules", "GpsAlertEvents",
        "GpsDeviceCommands", "GpsPositions", "GpsTrips", "Notifications", "AuditLogs",
        "DriverAllowanceRules", "PromoCodes"
    ];

    /// <summary>
    /// Deliberately on the platform company: demo seed data, and Traccar devices imported before they are
    /// assigned (platform stock). Anything added here needs a reason.
    /// </summary>
    private static readonly (string File, string Table)[] Allowed =
    [
        ("DatabaseSeeder.cs", "*"),
        ("TraccarSyncOrchestrator.cs", "GpsDevices")
    ];

    private static readonly Regex Insert = new(
        @"INSERT\s+INTO\s+(?:dbo\.)?\[?(" + string.Join("|", DefaultOneTables) + @")\]?\s*\(([^)]*)\)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void Gps_alert_insert_sets_the_vehicles_company()
    {
        var sql = Read("SheikhTravelSystem.Infrastructure/Services/Gps/GpsAlertWriter.cs");
        Insert.Matches(sql).Where(m => m.Groups[1].Value == "GpsAlertEvents")
            .Should().NotBeEmpty().And.OnlyContain(m => Regex.IsMatch(m.Groups[2].Value, @"\bTenantId\b"));
        sql.Should().Contain("TenantId = tenantId.Value");
    }

    [Fact]
    public void Gps_trip_insert_takes_the_company_from_the_vehicle()
    {
        var sql = Read("SheikhTravelSystem.Infrastructure/Services/Gps/GpsTripPersistenceService.cs");
        Insert.Matches(sql).Where(m => m.Groups[1].Value == "GpsTrips")
            .Should().NotBeEmpty().And.OnlyContain(m => Regex.IsMatch(m.Groups[2].Value, @"\bTenantId\b"));
        sql.Should().MatchRegex(@"SELECT\s+v\.TenantId,[\s\S]*FROM\s+Vehicles\s+v\s+WHERE\s+v\.Id\s*=\s*@VehicleId");
    }

    [Fact]
    public void No_insert_into_a_default_one_table_leaves_TenantId_out()
    {
        var findings = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Backend, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(Backend, path).Replace('\\', '/');
            if (rel.Contains("/bin/") || rel.Contains("/obj/") || rel.Contains("/Migrations/")
                || rel.StartsWith("SheikhTravelSystem.Tests/")) continue;

            var text = File.ReadAllText(path);
            foreach (Match m in Insert.Matches(text))
            {
                if (Regex.IsMatch(m.Groups[2].Value, @"\bTenantId\b")) continue;
                var table = m.Groups[1].Value;
                var file = Path.GetFileName(path);
                if (Allowed.Any(a => a.File == file && (a.Table == "*" || a.Table.Equals(table, StringComparison.OrdinalIgnoreCase))))
                    continue;
                findings.Add($"{rel}:{text[..m.Index].Count(c => c == '\n') + 1} INSERT INTO {table} without TenantId");
            }
        }

        findings.Should().BeEmpty(
            "these tables default TenantId to the platform company, so the row would be filed under the wrong company");
    }

    [Fact]
    public void Repair_migration_is_registered_and_moves_rows_to_the_vehicles_company()
    {
        var registry = Read("SheikhTravelSystem.Infrastructure/Persistence/Migrations/DatabaseMigrationRegistry.cs");
        registry.Should().Contain("M(\"GpsAlertTripTenantRepairMigration\", GpsAlertTripTenantRepairMigration.ApplyAsync)");

        var migration = Read("SheikhTravelSystem.Infrastructure/Persistence/Migrations/GpsAlertTripTenantRepairMigration.cs");
        migration.Should().Contain("\"GpsAlertEvents\", \"GpsTrips\"");
        migration.Should().MatchRegex(@"SET r\.TenantId = v\.TenantId[\s\S]*INNER JOIN Vehicles v ON v\.Id = r\.VehicleId[\s\S]*WHERE r\.TenantId <> v\.TenantId");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(Backend, relative));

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
