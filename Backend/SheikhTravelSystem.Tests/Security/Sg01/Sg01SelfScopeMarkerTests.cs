using FluentAssertions;

namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// SG-01 — the <c>// SELF-SCOPE: &lt;reason&gt;</c> guard marker. It exempts a statement that acts only on
/// the caller's own account row. These tests prove it is honoured only when every rule holds, and that
/// a misused marker is reported rather than silently suppressing a tenant finding.
/// </summary>
public class Sg01SelfScopeMarkerTests
{
    private const string Reason = "caller's own row, keyed by the JWT user id";

    private static string Source(string markerLines, string sql) => $$"""
        namespace Demo;
        public class Repo
        {
        {{markerLines}}
            public Task Run(int userId)
            {
                const string sql = "{{sql}}";
                return Task.CompletedTask;
            }
        }
        """;

    private static IReadOnlyList<Sg01TenantSqlGuardScanner.Finding> Scan(string markerLines, string sql) =>
        Sg01TenantSqlGuardScanner.ScanText("Repo.cs", Source(markerLines, sql));

    [Fact]
    public void Valid_marker_on_an_own_account_statement_is_accepted()
    {
        Scan($"    // SELF-SCOPE: {Reason}", "UPDATE Users SET Theme = @Theme WHERE Id = @UserId")
            .Should().BeEmpty();
    }

    [Fact]
    public void Valid_marker_is_accepted_above_attributes_and_other_comments()
    {
        Scan($"    // SELF-SCOPE: {Reason}\n    // more notes\n    [Obsolete]",
                "SELECT EmailEnabled FROM NotificationPreferences WHERE UserId = @UserId")
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData("    // SELF-SCOPE")]
    [InlineData("    // SELF-SCOPE:")]
    [InlineData("    // SELF-SCOPE: own row")]
    [InlineData("    // SELF-SCOPE caller's own row keyed by JWT user id")]
    public void Marker_without_a_documented_reason_is_rejected(string marker)
    {
        var findings = Scan(marker, "UPDATE Users SET Theme = @Theme WHERE Id = @UserId");

        findings.Should().ContainSingle();
        findings[0].Note.Should().StartWith("SELF-SCOPE rejected:").And.Contain("reason");
    }

    [Theory]
    [InlineData("SELECT * FROM Vehicles WHERE Id = @Id", "Vehicles")]
    [InlineData("SELECT u.Id FROM Users u JOIN Trips t ON t.DriverUserId = u.Id WHERE u.Id = @UserId", "Trips")]
    public void Marker_on_tenant_data_other_than_the_account_row_is_rejected(string sql, string table)
    {
        var findings = Scan($"    // SELF-SCOPE: {Reason}", sql);

        findings.Should().NotBeEmpty(because: "SELF-SCOPE must never exempt ordinary tenant tables");
        findings.Should().OnlyContain(f => f.Note != null && f.Note.Contains(table));
    }

    [Fact]
    public void Marker_on_a_statement_not_keyed_by_user_id_is_rejected()
    {
        var findings = Scan($"    // SELF-SCOPE: {Reason}", "UPDATE Users SET IsActive = 0 WHERE IsDeleted = 0");

        findings.Should().ContainSingle();
        findings[0].Note.Should().Contain("not keyed");
    }

    [Fact]
    public void Marker_separated_from_the_method_does_not_apply()
    {
        var findings = Scan($"    // SELF-SCOPE: {Reason}\n", "UPDATE Users SET Theme = @Theme WHERE Id = @UserId");

        findings.Should().ContainSingle(because: "a blank line breaks the marker's attachment to the method");
        findings[0].Note.Should().BeNull();
    }

    [Fact]
    public void Marker_on_one_method_does_not_leak_onto_the_next()
    {
        const string source = $$"""
            namespace Demo;
            public class Repo
            {
                // SELF-SCOPE: {{Reason}}
                public Task Own(int userId)
                {
                    const string sql = "UPDATE Users SET Theme = @Theme WHERE Id = @UserId";
                    return Task.CompletedTask;
                }
                public Task Other()
                {
                    const string sql = "UPDATE Users SET IsActive = 0 WHERE Id = @Id";
                    return Task.CompletedTask;
                }
            }
            """;

        Sg01TenantSqlGuardScanner.ScanText("Repo.cs", source)
            .Select(f => f.MethodName).Should().Equal("Other");
    }

    [Fact]
    public void Unmarked_tenant_SQL_still_fails()
    {
        Scan("    // ordinary comment", "UPDATE Users SET Theme = @Theme WHERE Id = @UserId")
            .Should().ContainSingle();
    }

    /// <summary>
    /// The set of SELF-SCOPE methods is pinned. Adding one is a reviewed change to this list, the same
    /// way the allowlist may only shrink — the marker cannot spread silently.
    /// </summary>
    [Fact]
    public void Self_scope_inventory_is_exactly_the_reviewed_own_account_methods()
    {
        var uses = Sg01TenantSqlGuardScanner.FindSelfScopeUses(FindBackendRoot());

        uses.Should().OnlyContain(u => u.Accepted, because: "every SELF-SCOPE marker in the code must satisfy the rules");
        uses.Select(u => u.ScannerId).Should().BeEquivalentTo(
            "UserRepository.cs::UpdateProfileAsync",
            "UserRepository.cs::ChangePasswordAsync",
            "PlatformRepository.Access.cs::GetUserPasswordChangedAtAsync",
            "NotificationService.cs::IsChannelAllowedAsync");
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
}
