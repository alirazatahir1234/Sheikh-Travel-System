using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SheikhTravelSystem.API.Controllers;
using SheikhTravelSystem.API.Middleware;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;
using SheikhTravelSystem.Infrastructure.Authentication;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

/// <summary>
/// Which company the Guardian AI endpoints read for each kind of caller (QA R3-SEC-07).
///
/// The tenant context is set the way <see cref="TenantResolutionMiddleware"/> leaves it: the company picked
/// in the header for platform staff, else the caller's own company. No database is involved; the tests
/// assert the company id handed to the repositories, which filter every query by it.
/// </summary>
public class GuardianAiControllerTenantScopeTests
{
    private const int PlatformHomeTenantId = 1;
    private const int SelectedCompanyId = 7;
    private const int OtherCompanyId = 9;
    private const int CompanyUserTenantId = 5;

    private sealed class Harness
    {
        public Mock<IGuardianSecurityRepository> Security { get; } = new();
        public Mock<IGuardianPhase2Repository> Incidents { get; } = new();
        public Mock<IGuardianPhase3Repository> Protection { get; } = new();
        public Mock<IAuditEngine> Audit { get; } = new();
        public GuardianAiController Controller { get; }

        public Harness(bool isPlatformStaff, int? contextTenantId, int? headerTenantId)
        {
            var currentUser = new Mock<ICurrentUserService>();
            currentUser.SetupGet(u => u.IsPlatformSuperAdmin).Returns(isPlatformStaff);
            currentUser.SetupGet(u => u.UserId).Returns(42);

            var tenantContext = new TenantContext();
            if (contextTenantId is int id)
                tenantContext.SetTenant(id);

            var http = new DefaultHttpContext();
            if (headerTenantId is int header)
                http.Request.Headers[TenantResolutionMiddleware.TenantIdHeader] = header.ToString();

            Controller = new GuardianAiController(
                Security.Object,
                Incidents.Object,
                Protection.Object,
                new Mock<IGuardianEntitlementService>().Object,
                currentUser.Object,
                tenantContext,
                Audit.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = http }
            };
        }

        /// <summary>Platform staff with a company picked in the header: the middleware scopes the context to it.</summary>
        public static Harness PlatformStaffWithCompanySelected() =>
            new(isPlatformStaff: true, contextTenantId: SelectedCompanyId, headerTenantId: SelectedCompanyId);

        /// <summary>Platform staff on "All companies": no header, the context keeps their home company.</summary>
        public static Harness PlatformStaffAllCompanies() =>
            new(isPlatformStaff: true, contextTenantId: PlatformHomeTenantId, headerTenantId: null);

        public static Harness CompanyUser(int? tenantId = CompanyUserTenantId) =>
            new(isPlatformStaff: false, contextTenantId: tenantId, headerTenantId: null);
    }

    /// <summary>Every list/summary the Guardian page shows, with the check that it was read for one company.</summary>
    public static TheoryData<string> ScopedReads => new()
    {
        "overview", "kpis", "alerts", "rules", "tamper-events", "incidents", "deliveries", "risk-assessments",
        "audit-logs", "operators", "device-health", "immobilization/commands", "unknown-alarms",
    };

    private static async Task CallAsync(Harness h, string read, int? queryTenantId = null)
    {
        var c = h.Controller;
        var ct = CancellationToken.None;
        _ = read switch
        {
            "overview" => await c.GetOverview(queryTenantId, ct),
            "kpis" => await c.GetKpis(queryTenantId, ct),
            "alerts" => await c.GetAlerts(queryTenantId, status: null, limit: 100, ct),
            "rules" => await c.GetRules(queryTenantId, ct),
            "tamper-events" => await c.GetTamperEvents(queryTenantId, 100, ct),
            "incidents" => await c.GetIncidents(queryTenantId, status: null, limit: 100, ct),
            "deliveries" => await c.GetDeliveries(queryTenantId, alertId: null, incidentId: null, limit: 100, ct),
            "risk-assessments" => await c.GetRiskAssessments(queryTenantId, vehicleId: null, limit: 100, ct),
            "audit-logs" => await c.GetAuditLogs(queryTenantId, 100, ct),
            "operators" => await c.GetOperators(queryTenantId, ct),
            "device-health" => await c.GetDeviceHealth(queryTenantId, vehicleId: null, limit: 100, ct),
            "immobilization/commands" => await c.GetImmobilizationCommands(queryTenantId, vehicleId: null, limit: 100, ct),
            "unknown-alarms" => await c.GetUnknownAlarmLogs(queryTenantId, 100, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(read), read, "Unknown Guardian read."),
        };
    }

    private static void VerifyReadFor(Harness h, string read, int? expectedTenantId, Times times)
    {
        var any = It.IsAny<CancellationToken>();
        switch (read)
        {
            case "overview":
                h.Security.Verify(r => r.GetOverviewAsync(expectedTenantId, any), times);
                break;
            case "kpis":
                h.Security.Verify(r => r.GetKpisAsync(expectedTenantId, any), times);
                break;
            case "alerts":
                h.Security.Verify(r => r.GetAlertsAsync(expectedTenantId, It.IsAny<string?>(), It.IsAny<int>(), any), times);
                break;
            case "rules":
                h.Security.Verify(r => r.GetRulesAsync(expectedTenantId, any), times);
                break;
            case "tamper-events":
                h.Security.Verify(r => r.GetTamperEventsAsync(expectedTenantId, It.IsAny<int>(), any), times);
                break;
            case "incidents":
                h.Incidents.Verify(r => r.GetTheftIncidentsAsync(expectedTenantId, It.IsAny<string?>(), It.IsAny<int>(), any), times);
                break;
            case "deliveries":
                h.Incidents.Verify(r => r.GetDeliveriesAsync(expectedTenantId, It.IsAny<long?>(), It.IsAny<long?>(), It.IsAny<int>(), any), times);
                break;
            case "risk-assessments":
                h.Incidents.Verify(r => r.GetRiskAssessmentsAsync(expectedTenantId, It.IsAny<int?>(), It.IsAny<int>(), any), times);
                break;
            case "audit-logs":
                h.Incidents.Verify(r => r.GetAuditLogsAsync(expectedTenantId, It.IsAny<int>(), any), times);
                break;
            case "operators":
                h.Incidents.Verify(r => r.GetOperatorsAsync(expectedTenantId, any), times);
                break;
            case "device-health":
                h.Protection.Verify(r => r.GetDeviceHealthHistoryAsync(expectedTenantId, It.IsAny<int?>(), It.IsAny<int>(), any), times);
                break;
            case "immobilization/commands":
                h.Protection.Verify(r => r.GetImmobilizationCommandsAsync(expectedTenantId, It.IsAny<int?>(), It.IsAny<int>(), any), times);
                break;
            case "unknown-alarms":
                h.Protection.Verify(r => r.GetUnknownAlarmLogsAsync(expectedTenantId, It.IsAny<int>(), any), times);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(read), read, "Unknown Guardian read.");
        }
    }

    [Theory]
    [MemberData(nameof(ScopedReads))]
    public async Task Platform_staff_with_a_company_selected_read_only_that_company(string read)
    {
        var h = Harness.PlatformStaffWithCompanySelected();

        await CallAsync(h, read);

        VerifyReadFor(h, read, SelectedCompanyId, Times.Once());
        // Before the fix the header was ignored and every company's rows came back.
        VerifyReadFor(h, read, null, Times.Never());
    }

    [Theory]
    [MemberData(nameof(ScopedReads))]
    public async Task Platform_staff_on_all_companies_keep_the_platform_wide_view(string read)
    {
        var h = Harness.PlatformStaffAllCompanies();

        await CallAsync(h, read);

        // No company picked: all companies, never silently the staff member's home company.
        VerifyReadFor(h, read, null, Times.Once());
        VerifyReadFor(h, read, PlatformHomeTenantId, Times.Never());
    }

    [Fact]
    public async Task Platform_staff_naming_a_company_in_the_query_read_that_company_and_it_is_audited()
    {
        var h = Harness.PlatformStaffWithCompanySelected();

        await h.Controller.GetOverview(OtherCompanyId, CancellationToken.None);

        h.Security.Verify(r => r.GetOverviewAsync(OtherCompanyId, It.IsAny<CancellationToken>()), Times.Once);
        h.Audit.Verify(a => a.RecordAsync(
            It.Is<AuditEventWrite>(w => w.EventKey == "guardian.cross_tenant_read" && w.TargetTenantId == OtherCompanyId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [MemberData(nameof(ScopedReads))]
    public async Task Company_users_read_their_own_company_even_when_the_query_names_another(string read)
    {
        var h = Harness.CompanyUser();

        await CallAsync(h, read, queryTenantId: OtherCompanyId);

        VerifyReadFor(h, read, CompanyUserTenantId, Times.Once());
        VerifyReadFor(h, read, OtherCompanyId, Times.Never());
        VerifyReadFor(h, read, null, Times.Never());
        h.Audit.Verify(a => a.RecordAsync(It.IsAny<AuditEventWrite>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [MemberData(nameof(ScopedReads))]
    public async Task A_company_user_without_a_company_is_refused_instead_of_reading_every_company(string read)
    {
        var h = Harness.CompanyUser(tenantId: null);

        var act = () => CallAsync(h, read);

        // Before the fix a missing company fell through as "no filter" and returned all companies' rows.
        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        VerifyReadFor(h, read, null, Times.Never());
    }

    [Fact]
    public async Task By_id_actions_follow_the_same_company_scope()
    {
        var selected = Harness.PlatformStaffWithCompanySelected();
        await selected.Controller.AcknowledgeAlert(15, tenantId: null, CancellationToken.None);
        selected.Security.Verify(
            r => r.AcknowledgeAlertAsync(SelectedCompanyId, 15, It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);

        var companyUser = Harness.CompanyUser();
        await companyUser.Controller.AcknowledgeAlert(15, tenantId: OtherCompanyId, CancellationToken.None);
        companyUser.Security.Verify(
            r => r.AcknowledgeAlertAsync(CompanyUserTenantId, 15, It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);

        var noCompany = Harness.CompanyUser(tenantId: null);
        var act = () => noCompany.Controller.AcknowledgeAlert(15, tenantId: null, CancellationToken.None);
        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        noCompany.Security.Verify(
            r => r.AcknowledgeAlertAsync(It.IsAny<int?>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
