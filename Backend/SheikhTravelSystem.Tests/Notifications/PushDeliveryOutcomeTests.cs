using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Infrastructure.Services.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>What a push attempt reports, and which device tokens it retires.</summary>
public sealed class PushDeliveryOutcomeTests : IDisposable
{
    private const int TenantId = 7;
    private const int UserId = 5;

    private const string Unregistered = """
        {"error":{"code":404,"message":"Requested entity was not found.","status":"NOT_FOUND",
         "details":[{"@type":"type.googleapis.com/google.firebase.fcm.v1.FcmError","errorCode":"UNREGISTERED"}]}}
        """;

    private const string BadPayload = """
        {"error":{"code":400,"message":"Invalid value","status":"INVALID_ARGUMENT",
         "details":[{"@type":"type.googleapis.com/google.firebase.fcm.v1.FcmError","errorCode":"INVALID_ARGUMENT"}]}}
        """;

    private readonly string _credentials = Path.Combine(Path.GetTempPath(), $"fcm-test-{Guid.NewGuid():N}.json");
    private readonly Mock<IDeviceTokenService> _tokens = new();
    private readonly StubHandler _http = new();

    public PushDeliveryOutcomeTests()
    {
        using var rsa = RSA.Create(2048);
        File.WriteAllText(_credentials, JsonSerializer.Serialize(new
        {
            client_email = "push@test.invalid",
            private_key = rsa.ExportPkcs8PrivateKeyPem(),
            token_uri = "https://oauth.test.invalid/token"
        }));
    }

    public void Dispose() => File.Delete(_credentials);

    [Fact]
    public async Task A_user_without_the_app_is_skipped_not_failed()
    {
        var result = await SendAsync([]);

        result.Success.Should().BeFalse("nothing was delivered, so Guardian must not count it as sent");
        result.Status.Should().Be("Skipped");
        _http.PushedTokens.Should().BeEmpty();
    }

    [Fact]
    public async Task A_token_google_no_longer_knows_is_retired_and_the_live_phone_still_gets_the_push()
    {
        _http.Answers["dead"] = (HttpStatusCode.NotFound, Unregistered);

        var result = await SendAsync(["dead", "live"]);

        result.Success.Should().BeTrue();
        _http.PushedTokens.Should().Equal("dead", "live");
        VerifyRetiredOnly("dead");
    }

    [Fact]
    public async Task When_every_token_is_dead_the_push_is_skipped()
    {
        _http.Answers["dead"] = (HttpStatusCode.NotFound, Unregistered);

        var result = await SendAsync(["dead"]);

        result.Status.Should().Be("Skipped");
        VerifyRetiredOnly("dead");
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, BadPayload)]
    [InlineData(HttpStatusCode.InternalServerError, "oops")]
    [InlineData(HttpStatusCode.NotFound, """{"error":{"code":404,"status":"NOT_FOUND"}}""")]
    public async Task Any_other_error_keeps_the_token_and_stays_a_retryable_failure(HttpStatusCode status, string body)
    {
        _http.Answers["live"] = (status, body);

        var result = await SendAsync(["live"]);

        result.Status.Should().Be("Failed");
        result.Permanent.Should().BeFalse();
        _tokens.Verify(t => t.DeactivateAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerifyRetiredOnly(string token)
    {
        _tokens.Verify(t => t.DeactivateAsync(TenantId, UserId, token, It.IsAny<CancellationToken>()), Times.Once);
        _tokens.Verify(t => t.DeactivateAsync(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private Task<ChannelSendResult> SendAsync(IReadOnlyList<string> tokens)
    {
        _tokens.Setup(t => t.GetActiveTokensAsync(UserId, TenantId, It.IsAny<CancellationToken>())).ReturnsAsync(tokens);
        var clients = new Mock<IHttpClientFactory>();
        clients.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(_http, disposeHandler: false));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Notifications:Push:Enabled"] = "true",
            ["Notifications:Push:ProjectId"] = "test-project",
            ["Notifications:Push:CredentialsPath"] = _credentials,
        }).Build();

        return new PushNotificationSender(
                configuration, _tokens.Object,
                new FcmHttpV1Client(clients.Object, NullLogger<FcmHttpV1Client>.Instance),
                NullLogger<PushNotificationSender>.Instance)
            .SendAsync(new ChannelSendRequest(
                101, UserId, TenantId, "Zone entry", "LEB-1 entered Depot", NotificationChannels.Push));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public Dictionary<string, (HttpStatusCode Status, string Body)> Answers { get; } = [];
        public List<string> PushedTokens { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.Host == "oauth.test.invalid")
                return Json(HttpStatusCode.OK, """{"access_token":"t","expires_in":3600}""");

            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var token = doc.RootElement.GetProperty("message").GetProperty("token").GetString()!;
            PushedTokens.Add(token);
            return Answers.TryGetValue(token, out var answer) ? Json(answer.Status, answer.Body) : Json(HttpStatusCode.OK, "{}");
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body) };
    }
}
