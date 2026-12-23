using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Tenants;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>
/// "Reset admin password" on the company page used to give every Role = 1 user of the company the
/// typed password, with no audit and live sessions left running. Now it reaches one user only.
/// </summary>
public class ResetTenantAdminPasswordCommandTests
{
    private const int TenantId = 12;
    private const int AdminId = 345;
    private const string AdminEmail = "owner@fleet.example";

    private readonly Mock<IPlatformRepository> _platform = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IPlatformScope> _scope = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IAuthSessionService> _sessions = new();
    private readonly Mock<IAdminInvitationService> _links = new();
    private readonly Mock<IAuditEngine> _audit = new();

    private readonly List<string> _hashedPasswords = [];
    private AuditEventWrite? _audited;

    public ResetTenantAdminPasswordCommandTests()
    {
        _platform.Setup(p => p.GetTenantDetailRowAsync(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(Company());
        _platform.Setup(p => p.GetTenantAdminInfoAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantAdminInfoDto(AdminId, "Owner", AdminEmail, null, true, "Active"));
        _hasher.Setup(h => h.Hash(It.IsAny<string>()))
            .Returns<string>(p => { _hashedPasswords.Add(p); return "hash:" + p.Length; });
        _audit.Setup(a => a.RecordAsync(It.IsAny<AuditEventWrite>(), It.IsAny<CancellationToken>()))
            .Callback<AuditEventWrite, CancellationToken>((w, _) => _audited = w)
            .Returns(Task.CompletedTask);
    }

    private ResetTenantAdminPasswordCommandHandler Handler() => new(
        _platform.Object, _users.Object, _scope.Object, _hasher.Object, _sessions.Object,
        _links.Object, _audit.Object, NullLogger<ResetTenantAdminPasswordCommandHandler>.Instance);

    private static TenantDetailDto Company() => new(
        TenantId, "Fleet & Sons", "fleet", "F1", null, null, "SharedDatabase", "Active", true, null,
        DateTime.UtcNow, null, "Starter", null, null, null, null, null, null, null, null, null, null, 0, 0, 0, null);

    [Fact]
    public async Task Temporary_password_reaches_the_shown_administrator_only_and_ends_their_sessions()
    {
        var result = await Handler().Handle(
            new ResetTenantAdminPasswordCommand(TenantId, TenantAdminPasswordResetMode.TemporaryPassword), default);

        result.Success.Should().BeTrue();
        result.Data!.TemporaryPassword.Should().HaveLength(TemporaryPasswordGenerator.Length);
        result.Data.EmailSent.Should().BeFalse();
        _users.Verify(u => u.AdminResetPasswordAsync(AdminId, TenantId, "hash:12", It.IsAny<CancellationToken>()), Times.Once);
        _users.Verify(u => u.AdminResetPasswordAsync(It.Is<int>(id => id != AdminId), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _sessions.Verify(s => s.RevokeAllForUserAsync(AdminId, AuthSessionLimits.RevokeReasonPasswordReset, It.IsAny<CancellationToken>()), Times.Once);
        _links.Verify(l => l.SendPasswordResetAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task The_reset_is_audited_against_the_company_without_the_password()
    {
        var result = await Handler().Handle(
            new ResetTenantAdminPasswordCommand(TenantId, TenantAdminPasswordResetMode.TemporaryPassword), default);

        _audited.Should().NotBeNull();
        _audited!.EventKey.Should().Be(TenantAuditEventKeys.AdminPasswordReset);
        _audited.EventKey.Should().NotStartWith("auth.", "a company's login-events switch must not hide it");
        _audited.TargetTenantId.Should().Be(TenantId);
        _audited.EntityType.Should().Be("User");
        _audited.EntityId.Should().Be(AdminId);
        _audited.FailPolicy.Should().Be(AuditFailPolicy.FailLoud);
        var everything = $"{_audited.Message}|{_audited.OldValues}|{_audited.NewValues}|{_audited.Action}";
        everything.Should().NotContain(result.Data!.TemporaryPassword!);
    }

    [Fact]
    public async Task Link_emails_the_administrator_then_retires_the_old_password_and_returns_no_password()
    {
        _links.Setup(l => l.SendPasswordResetAsync(TenantId, AdminEmail, "Fleet & Sons", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await Handler().Handle(new ResetTenantAdminPasswordCommand(TenantId, TenantAdminPasswordResetMode.Link), default);

        result.Success.Should().BeTrue();
        result.Data!.EmailSent.Should().BeTrue();
        result.Data.TemporaryPassword.Should().BeNull();
        result.Data.AdminEmail.Should().Be(AdminEmail);
        _users.Verify(u => u.AdminResetPasswordAsync(AdminId, TenantId, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        _hashedPasswords.Single().Length.Should().BeGreaterThan(30, "the retired password is a long random value nobody sees");
        _sessions.Verify(s => s.RevokeAllForUserAsync(AdminId, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        _audited!.Action.Should().Be(TenantAdminPasswordResetMode.Link);
    }

    [Fact]
    public async Task Link_that_could_not_be_emailed_changes_nothing()
    {
        _links.Setup(l => l.SendPasswordResetAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await Handler().Handle(new ResetTenantAdminPasswordCommand(TenantId, TenantAdminPasswordResetMode.Link), default);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("nothing was changed");
        _users.Verify(u => u.AdminResetPasswordAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _sessions.Verify(s => s.RevokeAllForUserAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _audited.Should().BeNull();
    }

    [Fact]
    public async Task A_link_that_throws_counts_as_not_sent()
    {
        _links.Setup(l => l.SendPasswordResetAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("SMTP down"));

        var result = await Handler().Handle(new ResetTenantAdminPasswordCommand(TenantId, TenantAdminPasswordResetMode.Link), default);

        result.Success.Should().BeFalse();
        _users.Verify(u => u.AdminResetPasswordAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task No_administrator_or_a_disabled_one_is_refused()
    {
        _platform.Setup(p => p.GetTenantAdminInfoAsync(TenantId, It.IsAny<CancellationToken>())).ReturnsAsync((TenantAdminInfoDto?)null);
        (await Handler().Handle(new ResetTenantAdminPasswordCommand(TenantId, TenantAdminPasswordResetMode.TemporaryPassword), default))
            .Success.Should().BeFalse();

        _platform.Setup(p => p.GetTenantAdminInfoAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TenantAdminInfoDto(AdminId, "Owner", AdminEmail, null, false, "Disabled"));
        var disabled = await Handler().Handle(new ResetTenantAdminPasswordCommand(TenantId, TenantAdminPasswordResetMode.TemporaryPassword), default);
        disabled.Success.Should().BeFalse();
        disabled.Message.Should().Contain("disabled");

        _users.Verify(u => u.AdminResetPasswordAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Another_platform_scope_is_refused_before_anything_is_read()
    {
        _scope.Setup(s => s.EnsureTenantAccess(TenantId)).Throws(new UnauthorizedAccessException());

        var act = () => Handler().Handle(new ResetTenantAdminPasswordCommand(TenantId, TenantAdminPasswordResetMode.TemporaryPassword), default);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        _platform.Verify(p => p.GetTenantAdminInfoAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Link", null, true)]
    [InlineData("TemporaryPassword", null, true)]
    [InlineData("CustomPassword", "CustomAdmin#2026", true)]
    [InlineData("CustomPassword", null, false)]
    [InlineData("CustomPassword", "12345", false)]
    [InlineData("CustomPassword", "      ", false)]
    [InlineData("Link", "ShouldNotBeHere123", false)]
    [InlineData("TemporaryPassword", "ShouldNotBeHere123", false)]
    [InlineData("password123", null, false)]
    [InlineData("", null, false)]
    [InlineData("link", null, false)]
    public void Mode_and_custom_password_rules_are_enforced(string mode, string? newPassword, bool valid)
        => new ResetTenantAdminPasswordCommandValidator()
            .Validate(new ResetTenantAdminPasswordCommand(TenantId, mode, newPassword)).IsValid.Should().Be(valid);

    [Fact]
    public async Task Custom_password_sets_the_supplied_password_ends_sessions_and_never_audits_the_password()
    {
        const string customPassword = "AdminCustomPassword#99";

        var result = await Handler().Handle(
            new ResetTenantAdminPasswordCommand(TenantId, TenantAdminPasswordResetMode.CustomPassword, customPassword), default);

        result.Success.Should().BeTrue();
        result.Data!.Mode.Should().Be(TenantAdminPasswordResetMode.CustomPassword);
        result.Data.TemporaryPassword.Should().BeNull();
        result.Data.EmailSent.Should().BeFalse();
        _hashedPasswords.Should().ContainSingle().Which.Should().Be(customPassword);
        _users.Verify(u => u.AdminResetPasswordAsync(AdminId, TenantId, $"hash:{customPassword.Length}", It.IsAny<CancellationToken>()), Times.Once);
        _sessions.Verify(s => s.RevokeAllForUserAsync(AdminId, AuthSessionLimits.RevokeReasonPasswordReset, It.IsAny<CancellationToken>()), Times.Once);

        _audited.Should().NotBeNull();
        var everything = $"{_audited!.Message}|{_audited.OldValues}|{_audited.NewValues}|{_audited.Action}";
        everything.Should().NotContain(customPassword);
    }

    [Fact]
    public void Temporary_passwords_mix_all_character_kinds()
    {
        for (var i = 0; i < 200; i++)
        {
            var password = TemporaryPasswordGenerator.Generate();
            password.Should().HaveLength(12);
            password.Should().MatchRegex("[A-Z]").And.MatchRegex("[a-z]").And.MatchRegex("[0-9]").And.MatchRegex("[!@#$%]");
            password.Should().NotContainAny("I", "l", "O", "0", "1");
        }
    }
}
