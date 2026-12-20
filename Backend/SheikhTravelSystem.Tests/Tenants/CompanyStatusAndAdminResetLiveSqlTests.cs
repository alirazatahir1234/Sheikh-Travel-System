using Dapper;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Multitenancy;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Tenants;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>
/// Company switch off/on and the administrator password reset on a real SQL Server, through the
/// real MediatR pipeline and repositories. Runs on the throwaway database of
/// <see cref="TravelNexusLiveDbFixture"/>; without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are SKIPPED.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class CompanyStatusAndAdminResetLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    private sealed class AuditRow
    {
        public string EventKey { get; set; } = "";
        public int? TargetTenantId { get; set; }
        public int? EntityId { get; set; }
        public string? NewValues { get; set; }
        public string? Message { get; set; }
    }

    private async Task<List<AuditRow>> AuditRowsAsync(int tenantId, string eventKeyPrefix)
    {
        await using var db = fixture.OpenDb();
        return (await db.QueryAsync<AuditRow>("""
            SELECT EventKey, TargetTenantId, EntityId, NewValues, Message
            FROM AuditEvents
            WHERE TargetTenantId = @TenantId AND EventKey LIKE @Prefix + N'%'
            ORDER BY Id
            """, new { TenantId = tenantId, Prefix = eventKeyPrefix })).ToList();
    }

    [TravelLiveSqlFact]
    public async Task Switching_a_company_off_and_on_changes_only_that_company_and_leaves_two_audit_rows()
    {
        var company = await fixture.CreateTenantAsync(Unique("st-off"), enableTravel: false);
        var bystander = await fixture.CreateTenantAsync(Unique("st-by"), enableTravel: false);

        using (var session = fixture.Open(fixture.A))
            (await session.Ok(new SetTenantActiveCommand(company.TenantId, false, "Unpaid since March"))).Should().BeTrue();

        await using (var db = fixture.OpenDb())
        {
            var row = await db.QuerySingleAsync<(bool IsActive, string Status)>(
                "SELECT CAST(IsActive AS BIT), Status FROM Tenants WHERE Id = @Id", new { Id = company.TenantId });
            row.IsActive.Should().BeFalse();
            row.Status.Should().Be("Suspended");
            (await db.ExecuteScalarAsync<bool>("SELECT CAST(IsActive AS BIT) FROM Tenants WHERE Id = @Id", new { Id = bystander.TenantId }))
                .Should().BeTrue();
        }

        using (var session = fixture.Open(fixture.A))
            (await session.Ok(new SetTenantActiveCommand(company.TenantId, true, "Invoice paid"))).Should().BeTrue();

        var rows = await AuditRowsAsync(company.TenantId, "platform.tenant.");
        rows.Select(r => r.EventKey).Should().Equal(TenantAuditEventKeys.Deactivate, TenantAuditEventKeys.Activate);
        rows[0].NewValues.Should().Contain("Unpaid since March");
        rows[1].NewValues.Should().Contain("Invoice paid");
        rows.Should().OnlyContain(r => r.EntityId == company.TenantId);
        (await AuditRowsAsync(bystander.TenantId, "platform.tenant.")).Should().BeEmpty();
    }

    [TravelLiveSqlFact]
    public async Task A_switched_off_company_shows_as_Deactivated_in_the_switcher_not_Suspended()
    {
        var company = await fixture.CreateTenantAsync(Unique("st-sw"), enableTravel: false);

        using (var session = fixture.Open(fixture.A))
            (await session.Ok(new SetTenantActiveCommand(company.TenantId, false, "Test switch off"))).Should().BeTrue();

        using (var session = fixture.Open(fixture.A))
        {
            var list = await session.Ok(new GetSwitchableTenantsQuery());
            list.Single(t => t.Id == company.TenantId).Status.Should().Be(SwitchableTenantStatus.Deactivated);
        }

        using (var session = fixture.Open(fixture.A))
            (await session.Ok(new SetTenantActiveCommand(company.TenantId, true, "Test switch on"))).Should().BeTrue();

        using (var session = fixture.Open(fixture.A))
        {
            var list = await session.Ok(new GetSwitchableTenantsQuery());
            list.Single(t => t.Id == company.TenantId).Status.Should().Be(SwitchableTenantStatus.Active);
        }
    }

    [TravelLiveSqlFact]
    public async Task Resetting_the_administrator_changes_one_user_ends_their_sessions_and_keeps_the_rest()
    {
        var company = await fixture.CreateTenantAsync(Unique("rs-adm"), enableTravel: false);
        int secondAdminId;
        await using (var db = fixture.OpenDb())
        {
            // A second Role = 1 user in the same company: the old reset gave it the same password.
            secondAdminId = await db.ExecuteScalarAsync<int>("""
                INSERT INTO Users (TenantId, FullName, Email, PasswordHash, Phone, Role, IsActive, BranchId)
                OUTPUT INSERTED.Id
                SELECT TenantId, N'Second admin', N'second-' + Email, N'second-untouched-hash', Phone, 1, 1, BranchId
                FROM Users WHERE Id = @Id
                """, new { Id = company.UserId });
        }

        using var scope = fixture.Provider.CreateScope();
        var sessions = scope.ServiceProvider.GetRequiredService<IAuthSessionService>();
        var adminSession = await sessions.CreateSessionAsync(company.TenantId, company.UserId, "rt-admin-" + Guid.NewGuid(), DateTime.UtcNow.AddDays(1), AuthSessionLimits.ClientKindWeb);
        var otherSession = await sessions.CreateSessionAsync(company.TenantId, secondAdminId, "rt-second-" + Guid.NewGuid(), DateTime.UtcNow.AddDays(1), AuthSessionLimits.ClientKindWeb);

        TenantAdminPasswordResetResult result;
        using (var session = fixture.Open(fixture.A))
            result = await session.Ok(new ResetTenantAdminPasswordCommand(company.TenantId, TenantAdminPasswordResetMode.TemporaryPassword));

        result.TemporaryPassword.Should().HaveLength(TemporaryPasswordGenerator.Length);
        await using (var db = fixture.OpenDb())
        {
            (await db.ExecuteScalarAsync<string>("SELECT PasswordHash FROM Users WHERE Id = @Id", new { Id = company.UserId }))
                .Should().NotBe("e2e-not-a-real-hash");
            (await db.ExecuteScalarAsync<string>("SELECT PasswordHash FROM Users WHERE Id = @Id", new { Id = secondAdminId }))
                .Should().Be("second-untouched-hash");
        }

        (await sessions.GetStatusAsync(adminSession.SessionId)).Should().Be(AuthSessionStatus.Revoked);
        (await sessions.GetStatusAsync(otherSession.SessionId)).Should().Be(AuthSessionStatus.Active);

        var audit = (await AuditRowsAsync(company.TenantId, TenantAuditEventKeys.AdminPasswordReset)).Single();
        audit.EntityId.Should().Be(company.UserId);
        $"{audit.NewValues}{audit.Message}".Should().NotContain(result.TemporaryPassword!);
    }
}
