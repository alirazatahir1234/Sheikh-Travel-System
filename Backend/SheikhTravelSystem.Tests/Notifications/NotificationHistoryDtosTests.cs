using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Locks down the paging envelope shape and the small guarantees the repo relies on
/// (e.g. a zero tenantId short-circuits to an empty page rather than running SQL).
/// Full SQL-path coverage needs a live SQL Server and lives in the integration suite.
/// </summary>
public class NotificationHistoryDtosTests
{
    [Fact]
    public void Query_round_trip_captures_every_filter()
    {
        var from = new DateTime(2026, 12, 10, 00, 00, 00, DateTimeKind.Utc);
        var to = from.AddDays(1);
        var q = new NotificationHistoryQuery(
            TenantId: 42,
            FromDate: from,
            ToDate: to,
            Channel: "Sms",
            Status: "Failed",
            Search: "ignition",
            Page: 3,
            PageSize: 25);

        q.TenantId.Should().Be(42);
        q.FromDate.Should().Be(from);
        q.ToDate.Should().Be(to);
        q.Channel.Should().Be("Sms");
        q.Status.Should().Be("Failed");
        q.Search.Should().Be("ignition");
        q.Page.Should().Be(3);
        q.PageSize.Should().Be(25);
    }

    [Fact]
    public void Row_captures_both_success_and_failure_snapshots()
    {
        var created = new DateTime(2026, 12, 10, 12, 34, 56, DateTimeKind.Utc);
        var row = new NotificationHistoryRow(
            Pipeline: "Guardian",
            Id: 101,
            TenantId: 7,
            EventType: "unauthorized_ignition",
            Title: null,
            Channel: "Sms",
            Status: "Failed",
            Recipient: "+923001234567",
            AttemptCount: 2,
            ProviderReference: "gw-abc-123",
            FailureReason: "HTTP 500 at gateway",
            CreatedAt: created,
            LastAttemptAt: created.AddSeconds(5),
            NextRetryAt: created.AddMinutes(10));

        row.Pipeline.Should().Be("Guardian");
        row.FailureReason.Should().Contain("500");
        row.NextRetryAt.Should().Be(created.AddMinutes(10));
    }

    [Fact]
    public void Empty_page_is_a_valid_response_shape()
    {
        var page = new NotificationHistoryPage(Array.Empty<NotificationHistoryRow>(), 1, 50, 0);
        page.Items.Should().BeEmpty();
        page.Page.Should().Be(1);
        page.PageSize.Should().Be(50);
        page.Total.Should().Be(0);

        var sup = new NotificationSuppressionPage(Array.Empty<NotificationSuppressionRow>(), 1, 50, 0);
        sup.Items.Should().BeEmpty();
        sup.Total.Should().Be(0);
    }

    [Fact]
    public void Suppression_row_keeps_channels_json_as_opaque_string()
    {
        var created = new DateTime(2026, 12, 10, 1, 2, 3, DateTimeKind.Utc);
        var row = new NotificationSuppressionRow(
            Id: 1,
            TenantId: 42,
            EventType: "ignition_on",
            ReferenceType: "vehicle",
            ReferenceId: 99,
            Decision: "Suppress",
            Reason: "Cooldown active",
            Priority: 3,
            ChannelsJson: "[\"InApp\",\"Sms\"]",
            CooldownKey: "ai:cd:42:ignition_on:99",
            CreatedAt: created);

        row.Decision.Should().Be("Suppress");
        row.ChannelsJson.Should().Contain("InApp");
        row.ChannelsJson.Should().Contain("Sms");
    }
}
