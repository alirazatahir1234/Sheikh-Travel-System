using FluentAssertions;

namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// SG-01 Stage 1 — tenant SQL guard. Scans source for tenant-owned SQL without TenantId.
/// Failures are suppressed only by <see cref="Sg01TenantSqlGuardAllowlist"/> (may only shrink)
/// or a <c>// PLATFORM-SCOPE</c> marker on the method.
/// </summary>
public class Sg01TenantSqlGuardTests
{
    [Fact]
    public void Tenant_owned_SQL_without_TenantId_must_be_allowlisted_or_platform_scope()
    {
        var backend = FindBackendRoot();
        var findings = Sg01TenantSqlGuardScanner.Scan(backend);

        findings.Should().BeEmpty(because: Format(findings));
    }

    [Fact]
    public void Allowlist_is_seeded_from_pass1_sweep_and_may_only_shrink()
    {
        Sg01TenantSqlGuardAllowlist.Entries.Count.Should().BeLessThanOrEqualTo(Sg01TenantSqlGuardAllowlist.Stage1SeedCount,
            because: "allowlist may only shrink; never raise Stage1SeedCount");

        Sg01TenantSqlGuardAllowlist.Entries.Count(e => e.Classification == "LEAK")
            .Should().BeLessThanOrEqualTo(41);
        Sg01TenantSqlGuardAllowlist.Entries.Count(e => e.Classification == "AUTHORIZATION BUG")
            .Should().BeLessThanOrEqualTo(8);

        foreach (var e in Sg01TenantSqlGuardAllowlist.Entries)
        {
            (e.Classification == "LEAK" || e.Classification == "AUTHORIZATION BUG")
                .Should().BeTrue(because: $"{e.ScannerId} must be LEAK or AUTHORIZATION BUG");
            e.FileName.Should().EndWith(".cs");
            e.MethodName.Should().NotBeNullOrWhiteSpace();
            e.QueryId.Should().NotBeNullOrWhiteSpace();
            e.SweepNote.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void Allowlist_source_files_exist()
    {
        var backend = FindBackendRoot();
        foreach (var fileName in Sg01TenantSqlGuardAllowlist.Entries.Select(e => e.FileName).Distinct())
        {
            Directory.EnumerateFiles(backend, fileName, SearchOption.AllDirectories)
                .Should().NotBeEmpty(because: $"allowlist file {fileName} must exist");
        }
    }

    [Fact]
    public void Scanner_would_fail_a_new_unfiltered_handler()
    {
        const string source = """
            namespace Demo;
            public class NewUnfilteredHandler
            {
                public Task Handle()
                {
                    const string sql = "SELECT * FROM Vehicles WHERE IsDeleted = 0";
                    return Task.CompletedTask;
                }
            }
            """;

        var findings = Sg01TenantSqlGuardScanner.ScanText("NewUnfilteredHandler.cs", source);
        findings.Should().NotBeEmpty();
        findings[0].ScannerId.Should().Be("NewUnfilteredHandler.cs::Handle");
        findings[0].Table.Should().Be("Vehicles");
    }

    [Fact]
    public void Scanner_honors_PLATFORM_SCOPE_marker()
    {
        const string source = """
            namespace Demo;
            public class PlatformCatalog
            {
                // PLATFORM-SCOPE: Tenants catalog is not tenant-owned ERP data.
                public Task ListTenants()
                {
                    const string sql = "SELECT * FROM Users WHERE IsDeleted = 0";
                    return Task.CompletedTask;
                }
            }
            """;

        Sg01TenantSqlGuardScanner.ScanText("PlatformCatalog.cs", source)
            .Should().BeEmpty();
    }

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

    private static string Format(IReadOnlyList<Sg01TenantSqlGuardScanner.Finding> findings)
    {
        if (findings.Count == 0) return "no findings";
        return "SG-01 tenant SQL guard violations (fix, allowlist-shrink after fix, or // PLATFORM-SCOPE):\n"
               + string.Join("\n", findings.Select(f =>
                   $"- {f.ScannerId} @ {f.RelativePath}:{f.Line} :: {f.Table} :: {f.Snippet}"));
    }
}
