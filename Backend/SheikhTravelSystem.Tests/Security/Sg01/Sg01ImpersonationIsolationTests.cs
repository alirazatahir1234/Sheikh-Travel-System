using System.Text.RegularExpressions;
using FluentAssertions;

namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// Support sessions belong to the viewed company. Every statement filters on or writes its TenantId,
/// except the one that closes the operator's previous session, which is keyed by the operator.
/// </summary>
public class Sg01ImpersonationIsolationTests
{
    private static readonly string Source = ReadSource();

    [Fact]
    public void Candidates_are_users_of_the_asked_company_only()
    {
        Normalized().Should().Contain("WHERE u.TenantId = @TenantId AND u.IsDeleted = 0 AND u.IsActive = 1");
        Normalized().Should().Contain("AND u.Role <> @DriverRole AND u.Id <> @ActorUserId");
    }

    [Fact]
    public void Ending_and_checking_a_session_filter_on_the_company()
    {
        Normalized().Should().Contain("WHERE Id = @SessionId AND TenantId = @TenantId AND ActorUserId = @ActorUserId AND EndedAtUtc IS NULL");
        Normalized().Should().Contain("WHERE s.Id = @SessionId AND s.TenantId = @TenantId AND s.EndedAtUtc IS NULL AND s.ExpiresAtUtc > SYSUTCDATETIME()");
        Normalized().Should().Contain("viewed.TenantId = s.TenantId");
    }

    [Fact]
    public void Recorded_requests_carry_the_company()
        => Normalized().Should().Contain("INSERT INTO ImpersonationRequests (SessionId, TenantId, Method, Path)");

    [Fact]
    public void Audit_rows_share_the_transaction_and_fail_closed()
    {
        Normalized().Should().Contain("FailPolicy: AuditFailPolicy.FailClosed), connection, tx, cancellationToken);");
        var start = Normalized();
        start = start[start.IndexOf("public async Task StartAsync", StringComparison.Ordinal)..start.IndexOf("public async Task<bool> EndAsync", StringComparison.Ordinal)];
        start.IndexOf("await AuditAsync(connection, tx, \"Start\"", StringComparison.Ordinal)
            .Should().BeGreaterThan(0).And.BeLessThan(start.IndexOf("tx.Commit();", StringComparison.Ordinal));
    }

    private static string Normalized() => Regex.Replace(Source, @"\s+", " ");

    private static string ReadSource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var file = Path.Combine(dir.FullName, "Backend", "SheikhTravelSystem.Infrastructure",
                "Persistence", "Repositories", "ImpersonationRepository.cs");
            if (File.Exists(file))
                return File.ReadAllText(file);
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate ImpersonationRepository.cs.");
    }
}
