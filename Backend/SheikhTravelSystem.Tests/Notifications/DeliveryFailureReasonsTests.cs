using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>Every answer the channel senders give today lands on a cause somebody can act on.</summary>
public class DeliveryFailureReasonsTests
{
    [Theory]
    [InlineData("No device tokens", "no_app")]
    [InlineData("The mobile app is not installed or not signed in for this user", "no_app")]
    [InlineData("Daily SMS limit reached (300 in 24 hours)", "limit")]
    [InlineData("Push needs the owner's user account. Set an owner on the vehicle's security profile.", "no_contact")]
    [InlineData("No recipient phone (Users.Phone empty)", "no_contact")]
    [InlineData("No recipient email address", "no_contact")]
    [InlineData("Phone number is not valid (***123)", "no_contact")]
    [InlineData("SMS is switched off for this company (Settings → Notifications)", "switched_off")]
    [InlineData("Blocked by user preferences", "switched_off")]
    [InlineData("FCM not configured; no device tokens", "not_configured")]
    [InlineData("Not sent (Console mode — SMS provider unconfigured)", "not_configured")]
    [InlineData("SMTP not configured — email not sent", "not_configured")]
    [InlineData("SMTP Username/Password missing", "credentials")]
    [InlineData("Failed to obtain FCM access token", "credentials")]
    [InlineData("535: Authentication failed", "credentials")]
    [InlineData("Phone gateway HTTP 401: Unauthorized", "credentials")]
    [InlineData("Template required: messaging window closed", "template")]
    [InlineData("HTTP 429: slow down", "limit")]
    [InlineData("WhatsApp Graph request timed out.", "network")]
    [InlineData("Connection refused (gateway:443)", "network")]
    [InlineData("Unexpected Meta response.", "other")]
    [InlineData("", "other")]
    [InlineData(null, "other")]
    public void Classifies_the_senders_answers(string? response, string expected) =>
        DeliveryFailureReasons.Classify(response).Should().Be(expected);

    [Fact]
    public void Sql_escapes_quotes_and_covers_every_rule()
    {
        var sql = DeliveryFailureReasons.ToSqlCase("x.R");
        sql.Should().Contain("owner''s user account").And.EndWith("ELSE N'other' END");
        foreach (var rule in DeliveryFailureReasons.Rules)
            sql.Should().Contain($"THEN N'{rule.Code}'");
    }

    [Fact]
    public void Success_rate_ignores_what_was_never_attempted()
    {
        new NotificationChannelSummary("Push", Sent: 3, Failed: 1, NotSent: 50, Waiting: 2).SuccessRate.Should().Be(75);
        new NotificationChannelSummary("Push", 0, 0, 50, 0).SuccessRate.Should().BeNull();
    }
}
