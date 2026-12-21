using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Tenants;

namespace SheikhTravelSystem.Tests.Tenants;

public class ProvisionTenantCommandHandlerTests
{
    private const int NewTenantId = 41;
    private const int OperatorUserId = 7;

    private readonly Mock<ITenantRepository> _tenants = new();
    private readonly Mock<IPlatformScope> _scope = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<ITenantProvisioningService> _provisioning = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IPlatformRepository> _platformRepo = new();
    private readonly Mock<ISubscriptionModuleSync> _moduleSync = new();
    private readonly Mock<ISecurityEngine> _security = new();
    private readonly Mock<IAdminInvitationService> _invitations = new();

    private ProvisionTenantCommand? _provisioned;
    private IReadOnlyDictionary<string, string>? _policies;

    public ProvisionTenantCommandHandlerTests()
    {
        _scope.Setup(s => s.HasPermission(PlatformPermissions.TenantsManage)).Returns(true);
        _currentUser.SetupGet(u => u.UserId).Returns(OperatorUserId);
        _tenants.Setup(t => t.SlugExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _users.Setup(u => u.EmailExistsInAnyCompanyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _provisioning
            .Setup(p => p.ProvisionAsync(
                It.IsAny<ProvisionTenantCommand>(), It.IsAny<SubscriptionSetup>(),
                It.IsAny<SubscriptionActor>(), It.IsAny<DateTimeOffset>(),
                It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .Callback<ProvisionTenantCommand, SubscriptionSetup, SubscriptionActor, DateTimeOffset, int?, CancellationToken>(
                (command, _, _, _, _, _) => _provisioned = command)
            .ReturnsAsync(NewTenantId);
        _security
            .Setup(s => s.SetCompanyPoliciesAsync(
                It.IsAny<int>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .Callback<int, IReadOnlyDictionary<string, string>, int?, CancellationToken>((_, values, _, _) => _policies = values)
            .Returns(Task.CompletedTask);
    }

    private ProvisionTenantCommandHandler CreateHandler() => new(
        _tenants.Object, _scope.Object, _currentUser.Object, _provisioning.Object,
        _users.Object, _platformRepo.Object, _moduleSync.Object, _security.Object, _invitations.Object,
        NullLogger<ProvisionTenantCommandHandler>.Instance);

    private static ProvisionTenantCommand ValidCommand() => new()
    {
        Name = "Test Travel Co",
        Slug = "test-travel",
        AdminFullName = "Jane Admin",
        AdminEmail = "admin@test-travel.example",
        AdminPassword = "password123"
    };

    [Fact]
    public async Task The_security_choices_are_written_as_policies_for_the_new_company()
    {
        var command = ValidCommand() with
        {
            PasswordExpiryDays = 60,
            SessionTimeoutMinutes = 45,
            IsGdprEnabled = false,
            IsVatEnabled = true
        };

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        result.Success.Should().BeTrue();
        _security.Verify(s => s.SetCompanyPoliciesAsync(
            NewTenantId, It.IsAny<IReadOnlyDictionary<string, string>>(), OperatorUserId, It.IsAny<CancellationToken>()),
            Times.Once);
        _policies.Should().NotBeNull();
        _policies![SecurityPolicyKeys.PasswordMaxAgeDays].Should().Be("60");
        _policies[SecurityPolicyKeys.SessionIdleTimeoutMinutes].Should().Be("45");
        _policies[SecurityPolicyKeys.ComplianceGdprLogging].Should().Be("false");
        _policies[SecurityPolicyKeys.ComplianceVatEnabled].Should().Be("true");
        _policies[SecurityPolicyKeys.ComplianceMfaRequired].Should().Be("false");
    }

    [Fact]
    public async Task Password_expiry_switched_off_is_written_as_zero()
    {
        await CreateHandler().Handle(ValidCommand() with { PasswordExpiryDays = 0 }, CancellationToken.None);

        _policies![SecurityPolicyKeys.PasswordMaxAgeDays].Should().Be("0");
    }

    [Fact]
    public async Task Audit_stays_on_even_when_the_request_switches_it_off()
    {
        await CreateHandler().Handle(ValidCommand() with { IsAuditLoggingEnabled = false }, CancellationToken.None);

        _policies![SecurityPolicyKeys.AuditLevel].Should().Be("Always");
        _provisioned!.IsAuditLoggingEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task The_company_is_still_created_when_the_policies_cannot_be_written()
    {
        _security
            .Setup(s => s.SetCompanyPoliciesAsync(
                It.IsAny<int>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("policy registry unavailable"));

        var result = await CreateHandler().Handle(ValidCommand(), CancellationToken.None);

        result.Success.Should().BeTrue();
        _moduleSync.Verify(m => m.SyncAsync(NewTenantId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task No_provisioning_when_the_slug_is_taken()
    {
        _tenants.Setup(t => t.SlugExistsAsync("test-travel", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var act = () => CreateHandler().Handle(ValidCommand(), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("tenant_slug_taken");
        _provisioning.Verify(
            p => p.ProvisionAsync(
                It.IsAny<ProvisionTenantCommand>(), It.IsAny<SubscriptionSetup>(),
                It.IsAny<SubscriptionActor>(), It.IsAny<DateTimeOffset>(),
                It.IsAny<int?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _security.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task No_provisioning_when_the_admin_email_is_taken()
    {
        _users.Setup(u => u.EmailExistsInAnyCompanyAsync("admin@test-travel.example", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => CreateHandler().Handle(ValidCommand(), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Code.Should().Be("admin_email_taken");
        _provisioning.Verify(
            p => p.ProvisionAsync(
                It.IsAny<ProvisionTenantCommand>(), It.IsAny<SubscriptionSetup>(),
                It.IsAny<SubscriptionActor>(), It.IsAny<DateTimeOffset>(),
                It.IsAny<int?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task A_typed_password_is_used_as_given_and_nobody_is_invited()
    {
        var result = await CreateHandler().Handle(ValidCommand(), CancellationToken.None);

        result.Data.Should().Be(new ProvisionTenantResult(NewTenantId, ProvisionTenantResult.InvitationNotRequested));
        _provisioned!.AdminPassword.Should().Be("password123");
        _invitations.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task An_invited_administrator_gets_a_random_password_and_the_invitation()
    {
        _invitations
            .Setup(i => i.InviteAsync(NewTenantId, "admin@test-travel.example", "Test Travel Co", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var command = ValidCommand() with { AdminPassword = "", SendAdminInvitation = true };

        var result = await CreateHandler().Handle(command, CancellationToken.None);
        var firstPassword = _provisioned!.AdminPassword;
        await CreateHandler().Handle(command, CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data.Should().Be(new ProvisionTenantResult(NewTenantId, ProvisionTenantResult.InvitationSent));
        firstPassword.Length.Should().BeGreaterThanOrEqualTo(40);
        _provisioned.AdminPassword.Should().NotBe(firstPassword, "every invited administrator gets a different random password");
        result.Message.Should().NotContain(firstPassword);
    }

    [Fact]
    public async Task The_company_is_created_and_the_operator_is_told_when_the_invitation_is_not_sent()
    {
        _invitations
            .Setup(i => i.InviteAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await CreateHandler().Handle(
            ValidCommand() with { AdminPassword = "", SendAdminInvitation = true }, CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data.Should().Be(new ProvisionTenantResult(NewTenantId, ProvisionTenantResult.InvitationFailed));
        result.Message.Should().Contain("could not be sent");
    }

    [Fact]
    public async Task A_crash_while_inviting_does_not_undo_the_company()
    {
        _invitations
            .Setup(i => i.InviteAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("smtp down"));

        var result = await CreateHandler().Handle(
            ValidCommand() with { AdminPassword = "", SendAdminInvitation = true }, CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data!.AdminInvitation.Should().Be(ProvisionTenantResult.InvitationFailed);
    }

    [Fact]
    public async Task Module_sync_failure_after_commit_still_returns_success()
    {
        _moduleSync
            .Setup(m => m.SyncAsync(NewTenantId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("sync failed"));

        var result = await CreateHandler().Handle(ValidCommand(), CancellationToken.None);

        result.Success.Should().BeTrue();
    }
}
