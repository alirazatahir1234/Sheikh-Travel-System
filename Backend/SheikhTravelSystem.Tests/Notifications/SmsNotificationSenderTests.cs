using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Infrastructure.Services.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

public class SmsNotificationSenderTests
{
    private const int TenantId = 7;

    private static readonly Dictionary<string, string?> PhoneGateway = new()
    {
        ["Notifications:Sms:Enabled"] = "true",
        ["Notifications:Sms:Provider"] = "AndroidGateway",
        ["Notifications:Sms:AndroidGateway:Username"] = "user",
        ["Notifications:Sms:AndroidGateway:Password"] = "pass-for-tests",
    };

    [Fact]
    public async Task ConsoleMode_SendsNothingAndSaysUnconfigured()
    {
        var harness = new Harness(new() { ["Notifications:Sms:Enabled"] = "false" });

        var result = await harness.Sender.SendAsync(Request());

        result.Success.Should().BeFalse();
        result.Status.Should().Be("Unconfigured");
        harness.Http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task CompanySwitchOff_SkipsWithoutCallingTheGateway()
    {
        var harness = new Harness(PhoneGateway, companyEnabled: false);

        var result = await harness.Sender.SendAsync(Request());

        result.Status.Should().Be("Skipped");
        result.Response.Should().Contain("switched off for this company");
        harness.Http.Requests.Should().BeEmpty();
        harness.Recorded.Should().BeEmpty();
    }

    [Fact]
    public async Task NoCompany_IsRefused()
    {
        var harness = new Harness(PhoneGateway);

        var result = await harness.Sender.SendAsync(Request() with { TenantId = null });

        result.Success.Should().BeFalse();
        result.Status.Should().Be("Failed");
        harness.Http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task InvalidNumber_FailsWithoutCallingTheGateway()
    {
        var harness = new Harness(PhoneGateway);

        var result = await harness.Sender.SendAsync(Request() with { Phone = "12345" });

        result.Success.Should().BeFalse();
        result.Status.Should().Be("Failed");
        result.Response.Should().Contain("not valid").And.NotContain("12345");
        harness.Http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task CapReached_SkipsAndLogsTheReason()
    {
        var harness = new Harness(PhoneGateway, cap: new SmsCapDecision(false, "Daily SMS limit reached (300 in 24 hours)"));

        var result = await harness.Sender.SendAsync(Request());

        result.Status.Should().Be("Skipped");
        harness.Http.Requests.Should().BeEmpty();
        harness.Recorded.Should().ContainSingle()
            .Which.Should().Match<SmsSendLogEntry>(e => e.Status == "Skipped" && e.TenantId == TenantId);
    }

    [Fact]
    public async Task PhoneGateway_PostsTheNumberInInternationalFormWithBasicAuth()
    {
        var harness = new Harness(PhoneGateway);
        harness.Http.Answer = (HttpStatusCode.Accepted, """{"id":"msg-1","state":"Pending"}""");

        var result = await harness.Sender.SendAsync(Request() with { Phone = "0301 2345678" });

        result.Success.Should().BeTrue();
        result.Status.Should().Be("Sent");
        result.Provider.Should().Be("AndroidGateway");

        var sent = harness.Http.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be("POST");
        sent.Url.Should().Be("https://api.sms-gate.app/3rdparty/v1/messages");
        sent.Authorization.Should().Be("Basic " + Convert.ToBase64String("user:pass-for-tests"u8.ToArray()));

        using var body = JsonDocument.Parse(sent.Body);
        body.RootElement.GetProperty("phoneNumbers")[0].GetString().Should().Be("+923012345678");
        body.RootElement.GetProperty("textMessage").GetProperty("text").GetString()
            .Should().Be("Ignition ON\nVehicle LEB-8825: ignition / ACC turned ON.");
        body.RootElement.GetProperty("priority").GetInt32().Should().Be(0);
        body.RootElement.GetProperty("ttl").GetInt32().Should().Be(900);

        harness.Recorded.Should().ContainSingle()
            .Which.Should().Match<SmsSendLogEntry>(e =>
                e.Status == "Sent" && e.GatewayMessageId == "msg-1" && e.PhoneE164 == "+923012345678"
                && e.Source == SmsSendSources.Alert && e.Segments == 1);
    }

    [Fact]
    public async Task PhoneGateway_CriticalAlertGoesAheadOfTheQueue()
    {
        var harness = new Harness(PhoneGateway);

        await harness.Sender.SendAsync(Request() with { Priority = 4 });

        using var body = JsonDocument.Parse(harness.Http.Requests.Single().Body);
        body.RootElement.GetProperty("priority").GetInt32().Should().Be(100);
    }

    [Fact]
    public async Task PhoneGateway_ErrorAnswerIsAFailureAndIsLogged()
    {
        var harness = new Harness(PhoneGateway);
        harness.Http.Answer = (HttpStatusCode.ServiceUnavailable, """{"error":"QueueLimitExceeded"}""");

        var result = await harness.Sender.SendAsync(Request());

        result.Success.Should().BeFalse();
        result.Status.Should().Be("Failed");
        result.Response.Should().Contain("503");
        harness.Recorded.Should().ContainSingle().Which.Status.Should().Be("Failed");
    }

    [Fact]
    public async Task PhoneGateway_WithoutCredentials_FailsWithoutCalling()
    {
        var harness = new Harness(new()
        {
            ["Notifications:Sms:Enabled"] = "true",
            ["Notifications:Sms:Provider"] = "AndroidGateway",
        });

        var result = await harness.Sender.SendAsync(Request());

        result.Success.Should().BeFalse();
        result.Response.Should().Contain("Username/Password missing");
        harness.Http.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task HttpProvider_GetsTheNumberInTheConfiguredFormat()
    {
        var harness = new Harness(new()
        {
            ["Notifications:Sms:Enabled"] = "true",
            ["Notifications:Sms:Provider"] = "Http",
            ["Notifications:Sms:NumberFormat"] = "Digits",
            ["Notifications:Sms:Http:BaseUrl"] = "https://gateway.example/send",
        });

        var result = await harness.Sender.SendAsync(Request() with { Phone = "03012345678" });

        result.Success.Should().BeTrue();
        using var body = JsonDocument.Parse(harness.Http.Requests.Single().Body);
        body.RootElement.GetProperty("to").GetString().Should().Be("923012345678");
    }

    [Fact]
    public async Task TestSmsAndGuardianSmsAreLoggedUnderTheirOwnSource()
    {
        var harness = new Harness(PhoneGateway);

        await harness.Sender.SendAsync(Request() with { TemplateKey = SmsNotificationSender.TestTemplateKey });
        await harness.Sender.SendAsync(Request() with { Module = "GuardianAI" });

        harness.Recorded.Select(e => e.Source).Should().Equal(SmsSendSources.Test, SmsSendSources.Guardian);
    }

    private static ChannelSendRequest Request() => new(
        NotificationId: 101,
        UserId: 5,
        TenantId: TenantId,
        Title: "Ignition ON",
        Message: "Vehicle LEB-8825: ignition / ACC turned ON.",
        Channel: NotificationChannels.Sms,
        Phone: "+923012345678");

    private sealed class Harness
    {
        public StubHandler Http { get; } = new();
        public List<SmsSendLogEntry> Recorded { get; } = [];
        public SmsNotificationSender Sender { get; }

        public Harness(Dictionary<string, string?> settings, bool companyEnabled = true, SmsCapDecision? cap = null)
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

            var policy = new Mock<ISmsDeliveryPolicy>();
            policy.Setup(p => p.IsCompanySmsEnabledAsync(TenantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(companyEnabled);
            policy.Setup(p => p.CheckCapsAsync(TenantId, It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(cap ?? SmsCapDecision.Ok);
            policy.Setup(p => p.RecordAsync(It.IsAny<SmsSendLogEntry>(), It.IsAny<CancellationToken>()))
                .Callback<SmsSendLogEntry, CancellationToken>((entry, _) => Recorded.Add(entry))
                .Returns(Task.CompletedTask);

            var clients = new Mock<IHttpClientFactory>();
            clients.Setup(f => f.CreateClient(SmsNotificationSender.HttpClientName))
                .Returns(() => new HttpClient(Http, disposeHandler: false));

            // The request always carries a phone, so the sender never opens a database connection here.
            Sender = new SmsNotificationSender(
                configuration,
                Mock.Of<IDbConnectionFactory>(MockBehavior.Strict),
                clients.Object,
                policy.Object,
                NullLogger<SmsNotificationSender>.Instance);
        }
    }

    private sealed record SentRequest(string Method, string Url, string? Authorization, string Body);

    private sealed class StubHandler : HttpMessageHandler
    {
        public List<SentRequest> Requests { get; } = [];
        public (HttpStatusCode Status, string Body) Answer { get; set; } = (HttpStatusCode.Accepted, """{"id":"m","state":"Pending"}""");

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new SentRequest(
                request.Method.Method,
                request.RequestUri!.ToString(),
                request.Headers.TryGetValues("Authorization", out var values) ? values.Single() : null,
                body));
            return new HttpResponseMessage(Answer.Status) { Content = new StringContent(Answer.Body) };
        }
    }
}
