using System.Data;
using Dapper;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Infrastructure.Services.Tenants;
using Xunit.Abstractions;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>Skipped unless SHEIKHGO_PURGE_TEST_SQL_CONNECTION is set.</summary>
public sealed class PurgeLiveSqlFactAttribute : FactAttribute
{
    public PurgeLiveSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TenantPurgeLiveSqlTests.ConnectionEnv)))
            Skip = $"{TenantPurgeLiveSqlTests.ConnectionEnv} is not set.";
    }
}

/// <summary>
/// Runs a real permanent delete. DESTRUCTIVE: only against a throwaway copy whose database name contains
/// "PurgeTest" (anything else is refused). Checks that the company's rows are gone, the platform company's
/// rows are untouched, and SheikhGo billing and the audit log for the company stay.
/// </summary>
public class TenantPurgeLiveSqlTests(ITestOutputHelper output)
{
    public const string ConnectionEnv = "SHEIKHGO_PURGE_TEST_SQL_CONNECTION";
    private const int Platform = 1;

    private sealed class Factory(string cs) : IDbConnectionFactory
    {
        public IDbConnection CreateConnection()
        {
            var c = new SqlConnection(cs);
            c.Open();
            return c;
        }
    }

    private static string ConnectionString()
    {
        var cs = Environment.GetEnvironmentVariable(ConnectionEnv)!;
        var db = new SqlConnectionStringBuilder(cs).InitialCatalog;
        if (!db.Contains("PurgeTest", StringComparison.OrdinalIgnoreCase))
            Assert.Fail($"Refusing to run a destructive test against database '{db}'.");
        return cs;
    }

    [PurgeLiveSqlFact]
    public async Task Purge_removes_one_company_and_nothing_else()
    {
        var factory = new Factory(ConnectionString());
        await TenantSoftDeleteMigration.ApplyAsync(factory, NullLogger.Instance);
        await TenantPurgeMigration.ApplyAsync(factory, NullLogger.Instance);

        using var db = factory.CreateConnection();
        var target = await db.ExecuteScalarAsync<int>(
            "SELECT TOP 1 Id FROM Tenants WHERE Id <> 1 AND PurgedAt IS NULL ORDER BY Id");
        target.Should().BeGreaterThan(0, "the copy needs a company other than the platform one");

        var tenantTables = (await db.QueryAsync<string>("""
            SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name) FROM sys.tables t
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = 'TenantId')
            """)).ToList();

        async Task<Dictionary<string, long>> Counts(int tenantId)
        {
            var d = new Dictionary<string, long>();
            foreach (var t in tenantTables)
                d[t] = await db.ExecuteScalarAsync<long>($"SELECT COUNT_BIG(*) FROM {t} WHERE TenantId = @Id", new { Id = tenantId });
            return d;
        }

        var platformBefore = await Counts(Platform);
        var targetBefore = await Counts(target);

        var service = new TenantPurgeService(factory, new ServiceCollection().BuildServiceProvider(),
            new TenantPurgeSignal(), NullLogger<TenantPurgeService>.Instance);

        await db.ExecuteAsync("UPDATE Tenants SET DeletedAt = SYSUTCDATETIME(), IsActive = 0 WHERE Id = @Id", new { Id = target });
        var preview = await service.PreviewAsync(target);
        output.WriteLine($"Company {target} '{preview.Name}': {preview.RowsToDelete} rows to delete");
        foreach (var t in preview.Deleted) output.WriteLine($"  delete {t.Table}: {t.Rows}");
        foreach (var t in preview.Kept) output.WriteLine($"  keep   {t.Table}: {t.Rows}");
        foreach (var t in preview.LinksCleared) output.WriteLine($"  clear  {t.Table}: {t.Rows}");
        foreach (var b in preview.Blockers) output.WriteLine($"  BLOCKER {b}");
        preview.Blockers.Should().BeEmpty();

        await db.ExecuteAsync("UPDATE Tenants SET PurgeRequestedAt = SYSUTCDATETIME(), PurgeError = NULL WHERE Id = @Id", new { Id = target });
        var removed = await service.PurgeAsync(target, CancellationToken.None);
        output.WriteLine($"Removed {removed} rows.");
        removed.Should().Be(preview.RowsToDelete);

        var platformAfter = await Counts(Platform);
        var targetAfter = await Counts(target);

        platformAfter.Should().Equal(platformBefore, "the platform company's rows must not change");

        var kept = TenantPurgePlanner.KeptTables;
        foreach (var (table, rows) in targetAfter)
        {
            var name = table.Split('.')[1].Trim('[', ']');
            if (kept.Contains(name) || preview.Kept.Any(k => k.Table == name))
                rows.Should().Be(targetBefore[table], $"{name} is kept");
            else
                rows.Should().Be(0, $"{name} belongs to the deleted company");
        }

        var tomb = await db.QuerySingleAsync<(string Status, string Slug, DateTime? PurgedAt)>(
            "SELECT Status, Slug, PurgedAt FROM Tenants WHERE Id = @Id", new { Id = target });
        tomb.Status.Should().Be("Deleted");
        tomb.Slug.Should().Be($"deleted-{target}");
        tomb.PurgedAt.Should().NotBeNull();

        // Running it again finds nothing left to do.
        await db.ExecuteAsync("UPDATE Tenants SET PurgedAt = NULL WHERE Id = @Id", new { Id = target });
        (await service.PurgeAsync(target, CancellationToken.None)).Should().Be(0);
    }
}
