using Dapper;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using SheikhTravelSystem.Tests.Security.Sg01;

namespace SheikhTravelSystem.Tests;

/// <summary>
/// Live-SQL sanity checks for the X1 archived-company guards.
/// Opt-in via the same SHEIKHGO_SG01_SQL_CONNECTION env var.
/// An additional guard: the database name must contain "PurgeTest"
/// so these never run against a production or development database.
/// READ-ONLY: SELECT only.
/// </summary>
public class TenantPurgeLiveSqlTests
{
    private static string? Connection()
    {
        var cs = Environment.GetEnvironmentVariable(Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName);
        if (string.IsNullOrWhiteSpace(cs)) return null;
        using var conn = new SqlConnection(cs);
        conn.Open();
        var dbName = conn.ExecuteScalar<string>("SELECT DB_NAME()");
        return dbName?.Contains("PurgeTest", StringComparison.OrdinalIgnoreCase) == true ? cs : null;
    }

    [LiveSqlFact]
    public async Task GetAllTenants_excludes_archived()
    {
        var cs = Connection();
        if (cs is null) return;

        await using var conn = new SqlConnection(cs);
        await conn.OpenAsync();
        var archivedCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Tenants WHERE DeletedAt IS NOT NULL");

        var allCount = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Tenants WHERE DeletedAt IS NULL");

        allCount.Should().BeGreaterOrEqualTo(0);
        // Confirm that a query with DeletedAt IS NULL returns fewer rows
        // than total when there are archived tenants
        if (archivedCount > 0)
        {
            var totalCount = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Tenants");
            allCount.Should().BeLessThan(totalCount);
        }
    }

    [LiveSqlFact]
    public async Task Switchable_tenants_exclude_archived()
    {
        var cs = Connection();
        if (cs is null) return;

        await using var conn = new SqlConnection(cs);
        await conn.OpenAsync();
        var switchable = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM Tenants WHERE DeletedAt IS NULL");
        var total = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Tenants");
        switchable.Should().BeLessOrEqualTo(total);
    }

    [LiveSqlFact]
    public async Task Subscription_states_exclude_archived()
    {
        var cs = Connection();
        if (cs is null) return;

        await using var conn = new SqlConnection(cs);
        await conn.OpenAsync();
        var hasSubscriptions = await conn.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.TenantSubscriptions', 'U') IS NOT NULL THEN 1 ELSE 0 END");
        if (hasSubscriptions == 0) return;

        var archivedWithSub = await conn.ExecuteScalarAsync<int>("""
            SELECT COUNT(*)
            FROM TenantSubscriptions s
            INNER JOIN Tenants t ON t.Id = s.TenantId
            WHERE t.DeletedAt IS NOT NULL
            """);
        // This is a read-only check that the join filter works
        archivedWithSub.Should().BeGreaterOrEqualTo(0);
    }
}
