using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

public class NotificationFailureDigestTests
{
    [Theory]
    [InlineData(7, 59, false)]
    [InlineData(8, 0, true)]
    [InlineData(11, 59, true)]
    [InlineData(12, 0, false)]
    public void Reports_yesterday_only_in_the_morning_window(int hour, int minute, bool due)
    {
        var day = NotificationFailureDigest.DayToReport(new DateTime(2027, 1, 1, hour, minute, 0));
        day.Should().Be(due ? new DateOnly(2026, 12, 31) : null);
    }

    [Fact]
    public void Email_lists_counts_causes_and_the_link_with_names_encoded()
    {
        var html = NotificationFailureDigest.BuildHtml("A <b>& Co", new DateOnly(2026, 12, 21),
            new NotificationDeliverySummary(
                [new("Push", 5, 3, 9, 0), new("InApp", 40, 0, 0, 0)],
                [new("network", "Provider did not answer", 3, 0), new("no_app", "No app", 0, 9)]),
            "https://erp.test/");

        html.Should().Contain("A &lt;b&gt;&amp; Co: 3 did not arrive")
            .And.Contain("Provider did not answer: 3")
            .And.Contain("https://erp.test/notifications/history");
        html.Should().NotContain("InApp").And.NotContain("No app");
        NotificationFailureDigest.Subject(new DateOnly(2026, 12, 21), 1).Should().Contain("1 notification failed");
    }
}
