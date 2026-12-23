using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Auth.Commands;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.Tenants;

namespace SheikhTravelSystem.Tests.Tenants;

public class AdminInvitationServiceTests
{
    private const int TenantId = 41;
    private const int AdminUserId = 900;
    private const string AdminEmail = "admin@test-travel.example";

    private readonly Mock<IAuthRepository> _auth = new();
    private readonly Mock<INotificationChannelSender> _email = new();
    private readonly Mock<IConfiguration> _configuration = new();

    private string? _storedHash;
    private DateTime _storedExpiry;
    private ChannelSendRequest? _sent;

    public AdminInvitationServiceTests()
    {
        _auth.Setup(a => a.FindActiveUserByEmailAsync(AdminEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthPasswordResetUser(AdminUserId, TenantId, AdminEmail, "Jane <Admin>"));
        _auth.Setup(a => a.SetPasswordResetTokenAsync(AdminUserId, It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Callback<int, string, DateTime, CancellationToken>((_, hash, expiry, _) =>
            {
                _storedHash = hash;
                _storedExpiry = expiry;
            })
            .Returns(Task.CompletedTask);
        _email.SetupGet(e => e.Channel).Returns(NotificationChannels.Email);
        _email.Setup(e => e.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChannelSendRequest, CancellationToken>((request, _) => _sent = request)
            .ReturnsAsync(new ChannelSendResult(true, "Sent", null));
        _configuration.Setup(c => c["Notifications:Email:PortalUrl"]).Returns("https://erp.test/");
    }

    private AdminInvitationService CreateService(params INotificationChannelSender[] senders) => new(
        _auth.Object, senders, _configuration.Object, NullLogger<AdminInvitationService>.Instance);

    [Fact]
    public async Task The_administrator_is_emailed_a_link_whose_token_is_stored_only_as_a_hash()
    {
        var before = DateTime.UtcNow;

        var sent = await CreateService(_email.Object).InviteAsync(TenantId, AdminEmail, "Test Travel Co");

        sent.Should().BeTrue();
        _sent.Should().NotBeNull();
        _sent!.Email.Should().Be(AdminEmail);
        _sent.UserId.Should().Be(AdminUserId);
        _sent.TenantId.Should().Be(TenantId);

        var link = Regex.Match(_sent.Message, @"https://erp\.test/auth/reset-password\?token=([0-9A-F]+)");
        link.Success.Should().BeTrue("the email carries the set-password link on the configured portal");
        var token = link.Groups[1].Value;
        token.Length.Should().Be(64);
        _storedHash.Should().Be(ForgotPasswordCommandHandler.Sha256(token));
        _storedHash.Should().NotBe(token);
        _storedExpiry.Should().BeCloseTo(before.AddHours(72), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task The_email_names_the_company_and_escapes_what_was_typed()
    {
        await CreateService(_email.Object).InviteAsync(TenantId, AdminEmail, "Tom & Sons <Fleet>");

        _sent!.Message.Should().Contain("Tom &amp; Sons &lt;Fleet&gt;");
        _sent.Message.Should().Contain("Jane &lt;Admin&gt;");
        _sent.Message.Should().Contain("72 hours");
    }

    [Fact]
    public async Task A_reset_by_staff_says_so_and_carries_the_same_kind_of_link()
    {
        var sent = await CreateService(_email.Object).SendPasswordResetAsync(TenantId, AdminEmail, "Tom & Sons <Fleet>");

        sent.Should().BeTrue();
        _sent!.Title.Should().Be("Set a new SheikhGo password");
        _sent.Message.Should().Contain("password reset").And.Contain("Tom &amp; Sons &lt;Fleet&gt;");
        _sent.Message.Should().NotContain("An account has been created");
        _sent.Message.Should().MatchRegex(@"https://erp\.test/auth/reset-password\?token=[0-9A-F]{64}");
        _storedHash.Should().NotBeNull();
    }

    [Fact]
    public async Task A_reset_never_goes_to_another_company_s_user()
    {
        var sent = await CreateService(_email.Object).SendPasswordResetAsync(TenantId + 1, AdminEmail, "Other Co");

        sent.Should().BeFalse();
        _sent.Should().BeNull();
        _storedHash.Should().BeNull();
    }

    [Fact]
    public async Task A_user_of_another_company_is_never_sent_a_link()
    {
        _auth.Setup(a => a.FindActiveUserByEmailAsync(AdminEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthPasswordResetUser(AdminUserId, TenantId + 1, AdminEmail, "Someone Else"));

        var sent = await CreateService(_email.Object).InviteAsync(TenantId, AdminEmail, "Test Travel Co");

        sent.Should().BeFalse();
        _storedHash.Should().BeNull();
        _email.Verify(e => e.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_administrator_is_not_found()
    {
        _auth.Setup(a => a.FindActiveUserByEmailAsync(AdminEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AuthPasswordResetUser?)null);

        var sent = await CreateService(_email.Object).InviteAsync(TenantId, AdminEmail, "Test Travel Co");

        sent.Should().BeFalse();
        _storedHash.Should().BeNull();
    }

    [Fact]
    public async Task No_link_is_issued_when_there_is_no_email_channel()
    {
        var sms = new Mock<INotificationChannelSender>();
        sms.SetupGet(s => s.Channel).Returns("Sms");

        var sent = await CreateService(sms.Object).InviteAsync(TenantId, AdminEmail, "Test Travel Co");

        sent.Should().BeFalse();
        _storedHash.Should().BeNull();
        sms.Verify(s => s.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_failed_send_is_reported_as_not_sent()
    {
        _email.Setup(e => e.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChannelSendResult(false, "Failed", "No usable MX"));

        var sent = await CreateService(_email.Object).InviteAsync(TenantId, AdminEmail, "Test Travel Co");

        sent.Should().BeFalse();
    }
}
