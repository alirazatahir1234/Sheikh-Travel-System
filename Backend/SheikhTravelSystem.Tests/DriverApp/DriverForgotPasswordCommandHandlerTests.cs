using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.DriverApp.Commands;
using SheikhTravelSystem.Application.Features.Notifications;
using Xunit;

namespace SheikhTravelSystem.Tests.DriverApp;

/// <summary>
/// Driver forgot-password finds the accounts from the phone in every company, sends each its own
/// reset code by SMS, and always answers the same, so the caller learns nothing about the phone.
/// </summary>
public class DriverForgotPasswordCommandHandlerTests
{
    private const string Phone = "03001234567";

    private readonly Mock<IDriverAppRepository> _repo = new();
    private readonly Mock<IAuthRepository> _auth = new();
    private readonly Mock<ITenantLookupService> _tenantLookup = new();
    private readonly Mock<INotificationChannelSender> _sms = new();
    private readonly List<ChannelSendRequest> _sent = [];

    public DriverForgotPasswordCommandHandlerTests()
    {
        _sms.SetupGet(s => s.Channel).Returns(NotificationChannels.Sms);
        _sms.Setup(s => s.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()))
            .Callback((ChannelSendRequest r, CancellationToken _) => _sent.Add(r))
            .ReturnsAsync(new ChannelSendResult(true, "Sent", null));
        AcrossTenants();
    }

    private DriverForgotPasswordCommandHandler Handler(bool devMode = false)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["PortalAuth:DevMode"] = devMode ? "true" : "false" })
            .Build();
        return new DriverForgotPasswordCommandHandler(
            _repo.Object, _auth.Object, _tenantLookup.Object, [_sms.Object], config,
            NullLogger<DriverForgotPasswordCommandHandler>.Instance);
    }

    private static DriverLoginRow Row(int tenantId, int userId, int driverId, string company)
        => new() { TenantId = tenantId, UserId = userId, DriverId = driverId, Phone = Phone, CompanyName = company };

    private void AcrossTenants(params DriverLoginRow[] rows)
        => _repo.Setup(r => r.GetDriverLoginCandidatesByPhoneAcrossTenantsAsync(Phone, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows);

    private Task<ApiResponse<object>> Forgot(string? code = null, bool devMode = false)
        => Handler(devMode).Handle(new DriverForgotPasswordCommand(Phone, code), CancellationToken.None);

    [Fact]
    public async Task No_account_answers_the_generic_message_and_sends_nothing()
    {
        var result = await Forgot();

        result.Success.Should().BeTrue();
        result.Message.Should().Be(DriverForgotPasswordCommandHandler.OkMessage);
        _sent.Should().BeEmpty();
        _auth.Verify(a => a.SetPasswordResetTokenAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task One_account_in_any_company_gets_one_reset_code_without_a_company_code()
    {
        AcrossTenants(Row(7, 70, 700, "Alpha Transport"));

        var result = await Forgot();

        result.Message.Should().Be(DriverForgotPasswordCommandHandler.OkMessage);
        _auth.Verify(a => a.SetPasswordResetTokenAsync(70, It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        _sent.Should().ContainSingle();
        _sent[0].TenantId.Should().Be(7);
        _sent[0].Message.Should().StartWith("SheikhGo Fleet reset code: ").And.NotContain("Alpha");
        _repo.Verify(r => r.GetDriverLoginCandidatesByPhoneAcrossTenantsAsync(Phone, DriverForgotPasswordCommandHandler.MaxCandidates, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Accounts_in_two_companies_each_get_their_own_code_naming_the_company_and_the_answer_does_not_change()
    {
        AcrossTenants(Row(7, 70, 700, "Alpha Transport"), Row(9, 90, 900, "Beta Cabs"));

        var result = await Forgot();

        result.Success.Should().BeTrue();
        result.Message.Should().Be(DriverForgotPasswordCommandHandler.OkMessage);
        JsonSerializer.Serialize(result.Data).Should().Be("{}");
        _auth.Verify(a => a.SetPasswordResetTokenAsync(70, It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        _auth.Verify(a => a.SetPasswordResetTokenAsync(90, It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        _sent.Should().HaveCount(2);
        _sent.Single(s => s.TenantId == 7).Message.Should().Contain("Alpha Transport");
        _sent.Single(s => s.TenantId == 9).Message.Should().Contain("Beta Cabs");
    }

    [Fact]
    public async Task With_a_company_code_only_that_company_is_searched()
    {
        _tenantLookup.Setup(t => t.GetTenantIdBySlugAsync("acme", It.IsAny<CancellationToken>())).ReturnsAsync(9);
        _repo.Setup(r => r.GetDriverLoginCandidatesByPhoneAsync(Phone, 9, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Row(9, 90, 900, "Beta Cabs")]);

        await Forgot(code: "Acme");

        _sent.Should().ContainSingle().Which.TenantId.Should().Be(9);
        _repo.Verify(r => r.GetDriverLoginCandidatesByPhoneAcrossTenantsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task An_unknown_company_code_answers_the_generic_message_and_sends_nothing()
    {
        var result = await Forgot(code: "nope");

        result.Message.Should().Be(DriverForgotPasswordCommandHandler.OkMessage);
        _sent.Should().BeEmpty();
        _repo.Verify(r => r.GetDriverLoginCandidatesByPhoneAcrossTenantsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task One_user_linked_to_two_driver_rows_gets_one_code()
    {
        AcrossTenants(Row(7, 70, 700, "Alpha"), Row(7, 70, 701, "Alpha"));

        await Forgot();

        _sent.Should().ContainSingle();
        _auth.Verify(a => a.SetPasswordResetTokenAsync(70, It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Dev_mode_keeps_the_debug_token_shape_and_lists_every_code()
    {
        AcrossTenants(Row(7, 70, 700, "Alpha"), Row(9, 90, 900, "Beta"));

        var result = await Forgot(devMode: true);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(result.Data));
        var first = json.RootElement.GetProperty("debugToken").GetString();
        first.Should().MatchRegex("^[0-9A-F]{8}$");
        json.RootElement.GetProperty("debugTokens").EnumerateArray().Select(e => e.GetString())
            .Should().HaveCount(2).And.StartWith(first);
        _sent[0].Message.Should().Contain(first!);
    }
}
