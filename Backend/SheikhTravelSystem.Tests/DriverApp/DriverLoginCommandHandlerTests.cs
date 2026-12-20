using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.DriverApp.Commands;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Infrastructure.Authentication;
using Xunit;

namespace SheikhTravelSystem.Tests.DriverApp;

/// <summary>
/// Driver phone sign-in finds the company from the phone: the password picks the account, and a
/// company code is asked for only when the same phone and password match in two companies.
/// </summary>
public class DriverLoginCommandHandlerTests
{
    private const string Phone = "03001234567";

    private readonly Mock<IDriverAppRepository> _repo = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IJwtTokenService> _jwt = new();
    private readonly Mock<IAuthSessionService> _sessions = new();
    private readonly Mock<ITenantLookupService> _tenantLookup = new();
    private readonly Mock<IPlatformRepository> _platform = new();
    private readonly Mock<IEntitlementService> _entitlements = new();
    private readonly Mock<IAuthRepository> _authRepo = new();
    private readonly Mock<IAuditEngine> _audit = new();

    public DriverLoginCommandHandlerTests()
    {
        // Test hasher: the stored hash of "pw" is "H:pw".
        _hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string pw, string hash) => hash == "H:" + pw);
        _jwt.Setup(j => j.GenerateRefreshToken()).Returns("refresh");
        _jwt.Setup(j => j.GenerateDriverAccessToken(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid?>()))
            .Returns((int driverId, int userId, int tenantId, string _, string _, Guid? _) => $"access:{tenantId}:{driverId}");
        _sessions.Setup(s => s.CreateSessionAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthSessionCreateResult.Created(Guid.NewGuid()));
        // By default every company may sign in: active tenant, no subscription row.
        _platform.Setup(p => p.GetTenantSubscriptionAccessAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((true, "Active", (DateTime?)null, (DateTime?)null));
        _entitlements.Setup(e => e.GetAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("Subscription", 0));
        AcrossTenants();
    }

    private DriverLoginCommandHandler Handler() => new(
        _repo.Object, _authRepo.Object, _hasher.Object, _jwt.Object, _sessions.Object, _tenantLookup.Object,
        _platform.Object, _entitlements.Object, _audit.Object, NullLogger<DriverLoginCommandHandler>.Instance);

    private static DriverLoginRow Row(int tenantId, int userId, int driverId, string password, string company = "Co")
        => new()
        {
            TenantId = tenantId, UserId = userId, DriverId = driverId, FullName = $"Driver {driverId}",
            Phone = Phone, PasswordHash = "H:" + password, CompanyName = company
        };

    private void AcrossTenants(params DriverLoginRow[] rows)
        => _repo.Setup(r => r.GetDriverLoginCandidatesByPhoneAcrossTenantsAsync(Phone, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

    private Task<ApiResponse<Application.Features.DriverApp.DTOs.DriverAuthResultDto>> Login(string password, string? code = null)
        => Handler().Handle(new DriverLoginCommand(Phone, password, code), CancellationToken.None);

    [Fact]
    public async Task A_driver_of_a_non_default_company_signs_in_with_phone_and_password_only()
    {
        AcrossTenants(Row(tenantId: 7, userId: 70, driverId: 700, password: "pw"));

        var result = await Login("pw");

        result.Success.Should().BeTrue();
        result.Data!.AccessToken.Should().Be("access:7:700");
        _sessions.Verify(s => s.CreateSessionAsync(7, 70, "refresh", It.IsAny<DateTime>(),
            AuthSessionLimits.ClientKindDriver, It.IsAny<CancellationToken>()), Times.Once);
        _repo.Verify(r => r.GetDriverLoginCandidatesByPhoneAcrossTenantsAsync(Phone, DriverLoginCommandHandler.MaxCandidates, It.IsAny<CancellationToken>()), Times.Once);
        _repo.Verify(r => r.GetDriverLoginCandidatesByPhoneAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _tenantLookup.VerifyNoOtherCalls();
        _audit.Verify(a => a.RecordAsync(It.Is<AuditEventWrite>(w =>
            w.EventKey == AuditEventKeys.LoginSuccess && w.TenantId == 7 && w.UserId == 70), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task The_same_phone_in_two_companies_with_different_passwords_signs_into_the_company_whose_password_matches()
    {
        AcrossTenants(Row(7, 70, 700, "seven"), Row(9, 90, 900, "nine"));

        var result = await Login("nine");

        result.Success.Should().BeTrue();
        result.Data!.AccessToken.Should().Be("access:9:900");
        // Every candidate is checked, with no early exit.
        _hasher.Verify(h => h.Verify("nine", "H:seven"), Times.Once);
        _hasher.Verify(h => h.Verify("nine", "H:nine"), Times.Once);
    }

    [Fact]
    public async Task The_same_phone_and_password_in_two_companies_asks_for_the_company_code_and_names_no_company()
    {
        AcrossTenants(Row(7, 70, 700, "pw", company: "Alpha Transport"), Row(9, 90, 900, "pw", company: "Beta Cabs"));

        var result = await Login("pw");

        result.Success.Should().BeFalse();
        result.Code.Should().Be(DriverLoginCommandHandler.CompanyCodeRequiredCode).And.Be("COMPANY_CODE_REQUIRED");
        result.Data.Should().BeNull();
        result.Message.Should().NotContain("Alpha").And.NotContain("Beta");
        _sessions.Verify(s => s.CreateSessionAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task With_a_company_code_only_that_company_is_searched()
    {
        _tenantLookup.Setup(t => t.GetTenantIdBySlugAsync("acme", It.IsAny<CancellationToken>())).ReturnsAsync(9);
        _repo.Setup(r => r.GetDriverLoginCandidatesByPhoneAsync(Phone, 9, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Row(9, 90, 900, "pw")]);

        var result = await Login("pw", code: "  ACME ");

        result.Success.Should().BeTrue();
        result.Data!.AccessToken.Should().Be("access:9:900");
        _repo.Verify(r => r.GetDriverLoginCandidatesByPhoneAcrossTenantsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task An_unknown_company_code_gets_the_generic_failure_and_searches_nothing()
    {
        _tenantLookup.Setup(t => t.GetTenantIdBySlugAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((int?)null);

        var result = await Login("pw", code: "nope");

        result.Success.Should().BeFalse();
        result.Message.Should().Be("Invalid phone or password.");
        result.Code.Should().BeNull();
        _repo.Verify(r => r.GetDriverLoginCandidatesByPhoneAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _repo.Verify(r => r.GetDriverLoginCandidatesByPhoneAcrossTenantsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task No_account_for_the_phone_gets_the_generic_failure_after_a_dummy_password_check()
    {
        AcrossTenants();

        var result = await Login("pw");

        result.Success.Should().BeFalse();
        result.Message.Should().Be("Invalid phone or password.");
        result.Code.Should().BeNull();
        _hasher.Verify(h => h.Verify("pw", DriverLoginCommandHandler.DummyPasswordHash), Times.Once);
        _audit.Verify(a => a.RecordAsync(It.Is<AuditEventWrite>(w =>
            w.EventKey == AuditEventKeys.LoginFailed && w.TenantId == PlatformTenant.Id && !w.Success), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_wrong_password_gets_the_same_generic_failure()
    {
        AcrossTenants(Row(7, 70, 700, "pw"));

        var result = await Login("wrong");

        result.Success.Should().BeFalse();
        result.Message.Should().Be("Invalid phone or password.");
        result.Code.Should().BeNull();
    }

    [Fact]
    public async Task A_driver_of_a_suspended_company_is_blocked_by_the_subscription_gate()
    {
        AcrossTenants(Row(7, 70, 700, "pw"));
        var licensed = new HashSet<string>(["FLEET"], StringComparer.OrdinalIgnoreCase);
        _entitlements.Setup(e => e.GetAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Entitlements(
                7, SubscriptionStatus.Suspended, SubscriptionEvaluator.AccessFor(SubscriptionStatus.Suspended), licensed,
                EntitlementResolver.EffectiveModules(licensed, SubscriptionStatus.Suspended),
                new Dictionary<string, LimitUsage>(), null, null, true, "Starter", 2, "v"));

        var result = await Login("pw");

        result.Success.Should().BeFalse();
        result.Code.Should().Be(SubscriptionBlockCodes.Suspended);
        _sessions.Verify(s => s.CreateSessionAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_driver_of_a_deactivated_company_is_blocked()
    {
        AcrossTenants(Row(7, 70, 700, "pw"));
        _platform.Setup(p => p.GetTenantSubscriptionAccessAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync((false, "Active", (DateTime?)null, (DateTime?)null));

        var result = await Login("pw");

        result.Success.Should().BeFalse();
        result.Code.Should().Be(SubscriptionLoginGate.CodeTenantDeactivated);
        result.Message.Should().Be(SubscriptionLoginGate.SwitchedOffMessage);
        result.Message.Should().NotContainEquivalentOf("billing");
    }

    [Fact]
    public async Task Two_matching_accounts_in_one_company_get_the_generic_failure()
    {
        AcrossTenants(Row(7, 70, 700, "pw"), Row(7, 71, 701, "pw"));

        var result = await Login("pw");

        result.Success.Should().BeFalse();
        result.Message.Should().Be("Invalid phone or password.");
        result.Code.Should().BeNull();
    }

    [Fact]
    public async Task One_user_linked_to_two_driver_rows_counts_as_one_account()
    {
        AcrossTenants(Row(7, 70, 702, "pw"), Row(7, 70, 700, "pw"));

        var result = await Login("pw");

        result.Success.Should().BeTrue();
        result.Data!.AccessToken.Should().Be("access:7:700");
    }

    [Fact]
    public async Task A_malformed_stored_hash_does_not_break_the_sign_in()
    {
        var broken = Row(7, 70, 700, "other");
        broken.PasswordHash = "BAD";
        AcrossTenants(broken, Row(9, 90, 900, "pw"));
        _hasher.Setup(h => h.Verify(It.IsAny<string>(), "BAD")).Throws(new FormatException("bad salt"));

        var result = await Login("pw");

        result.Success.Should().BeTrue();
        result.Data!.AccessToken.Should().Be("access:9:900");
    }

    [Fact]
    public async Task The_company_session_cap_still_answers_session_limit_reached()
    {
        AcrossTenants(Row(7, 70, 700, "pw"));
        _sessions.Setup(s => s.CreateSessionAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AuthSessionCreateResult.Blocked());

        var result = await Login("pw");

        result.Success.Should().BeFalse();
        result.Code.Should().Be(AuthSessionLimits.LimitReachedCode);
    }

    [Fact]
    public async Task A_failing_audit_write_never_blocks_the_sign_in()
    {
        AcrossTenants(Row(7, 70, 700, "pw"));
        _audit.Setup(a => a.RecordAsync(It.IsAny<AuditEventWrite>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("audit down"));

        var result = await Login("pw");

        result.Success.Should().BeTrue();
    }

    [Fact]
    public void The_dummy_hash_is_a_real_bcrypt_hash_that_matches_nothing()
    {
        var hasher = new BcryptPasswordHasher();

        var verify = () => hasher.Verify("pw", DriverLoginCommandHandler.DummyPasswordHash);

        verify.Should().NotThrow();
        verify().Should().BeFalse();
    }
}
