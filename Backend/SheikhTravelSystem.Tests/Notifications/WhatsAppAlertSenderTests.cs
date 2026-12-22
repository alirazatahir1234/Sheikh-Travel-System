using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.WhatsApp;
using SheikhTravelSystem.Application.Features.WhatsApp.DTOs;
using SheikhTravelSystem.Infrastructure.Services.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

public class WhatsAppAlertSenderTests
{
    private const string Template = "fleet_alert";

    private static readonly WhatsAppAccountRow Account = new(
        1, 1, "PK", "SheikhGo", "+920000000000", "Sales", "pn-test", null, true, true);

    private readonly Mock<IWhatsAppCloudApiService> _cloud = new();
    private readonly Mock<IWhatsAppInboxRepository> _inbox = new();
    private IReadOnlyList<string>? _sentParameters;
    private string? _sentTo;

    [Theory]
    [InlineData("Alert: {{1}}. {{2}}", new[] { "Zone entry", "LEB-1 entered Depot" })]
    [InlineData("Fleet update: {{ 1 }}", new[] { "Zone entry: LEB-1 entered Depot" })]
    public async Task The_template_carries_the_alert_text(string body, string[] expected)
    {
        var result = await SendAsync(body);

        result.Success.Should().BeTrue();
        _sentParameters.Should().Equal(expected);
    }

    [Theory]
    [InlineData("We have an update for you.")]
    [InlineData(null)]
    [InlineData("{{1}} {{2}} {{3}}")]
    public async Task A_template_that_cannot_carry_the_alert_is_not_sent(string? body)
    {
        var result = await SendAsync(body);

        result.Status.Should().Be("Failed");
        result.Permanent.Should().BeTrue();
        result.Response.Should().Contain("{{1}}");
        _sentTo.Should().BeNull();
    }

    [Fact]
    public void Line_breaks_are_flattened_because_meta_refuses_them()
    {
        WhatsAppNotificationSender.BuildTemplateParameters("{{1}} {{2}}", "Zone\nentry", "a\r\n\tb     c")
            .Should().Equal("Zone entry", "a b c");
    }

    [Theory]
    [InlineData("0301 2345678", "923012345678")]
    [InlineData("+971501234567", "971501234567")]
    [InlineData("971501234567", "971501234567")]
    public async Task Numbers_are_sent_with_their_country_code(string typed, string sent)
    {
        await SendAsync("{{1}}", typed);

        _sentTo.Should().Be(sent);
    }

    [Fact]
    public async Task An_impossible_number_fails_once_without_showing_the_number()
    {
        var result = await SendAsync("{{1}}", "0301234");

        result.Permanent.Should().BeTrue();
        result.Response.Should().NotContain("0301234");
        _sentTo.Should().BeNull();
    }

    [Theory]
    [InlineData(WhatsAppCloudErrorKind.InvalidRecipient, true)]
    [InlineData(WhatsAppCloudErrorKind.InvalidToken, true)]
    [InlineData(WhatsAppCloudErrorKind.TemplateError, true)]
    [InlineData(WhatsAppCloudErrorKind.NetworkFailure, false)]
    [InlineData(WhatsAppCloudErrorKind.RateLimited, false)]
    [InlineData(WhatsAppCloudErrorKind.MetaApiError, false)]
    public async Task Only_errors_that_a_retry_can_fix_are_retried(WhatsAppCloudErrorKind kind, bool permanent)
    {
        var result = await SendAsync("{{1}}", answer: WhatsAppCloudApiResult.Fail(kind, "refused"));

        result.Status.Should().Be("Failed");
        result.Permanent.Should().Be(permanent);
    }

    private Task<ChannelSendResult> SendAsync(
        string? templateBody, string phone = "+923012345678", WhatsAppCloudApiResult? answer = null)
    {
        _inbox.Setup(r => r.ListActiveAccountRowsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Account]);
        var templates = new Mock<IWhatsAppTemplateRepository>();
        templates.Setup(t => t.GetByNameAsync(1, 1, Template, "en", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WhatsAppTemplateDto(1, 1, "PK", Template, "en", "UTILITY", "Approved", null, templateBody));
        var credentials = new Mock<IWhatsAppAccountConfig>();
        credentials.Setup(c => c.ResolveCredentials(Account)).Returns(new WhatsAppAccountCredentials("pn-test", "token", null));
        var routing = new Mock<IWhatsAppRoutingService>();
        routing.Setup(r => r.ResolveAccountCode(It.IsAny<string?>())).Returns("PK");
        _cloud.Setup(c => c.SendTemplateAsync(Account, It.IsAny<string>(), Template, "en",
                It.IsAny<IReadOnlyList<string>?>(), It.IsAny<CancellationToken>()))
            .Callback((WhatsAppAccountRow _, string to, string _, string _, IReadOnlyList<string>? values, CancellationToken _) =>
            {
                _sentTo = to;
                _sentParameters = values;
            })
            .ReturnsAsync(answer ?? WhatsAppCloudApiResult.Ok("wamid.test"));

        // The request carries a phone, so no database connection is opened (Strict proves it).
        return new WhatsAppNotificationSender(
                new ConfigurationBuilder().AddInMemoryCollection(
                    new Dictionary<string, string?> { ["WhatsApp:Enabled"] = "true" }).Build(),
                Options.Create(new WhatsAppOptions { NotificationTemplateName = Template }),
                _cloud.Object, _inbox.Object, templates.Object, credentials.Object, routing.Object,
                Mock.Of<IWhatsAppAccountResolver>(), Mock.Of<IDbConnectionFactory>(MockBehavior.Strict),
                NullLogger<WhatsAppNotificationSender>.Instance)
            .SendAsync(new ChannelSendRequest(
                101, 5, 1, "Zone entry", "LEB-1 entered Depot", NotificationChannels.WhatsApp, Phone: phone));
    }
}
