using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.Notifications.DTOs;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Tests.Notifications;

public class NotificationInboxVisibilityTests
{
    [Theory]
    [InlineData("InApp")]
    [InlineData("inapp")]
    public void In_app_is_the_canonical_inbox_channel(string selectedChannel)
    {
        NotificationChannels.IsInboxChannel(selectedChannel, ["Browser", "InApp", "Push"])
            .Should().BeTrue();
        NotificationChannels.IsInboxChannel("Browser", ["Browser", "InApp", "Push"])
            .Should().BeFalse();
        NotificationChannels.IsInboxChannel("Sms", ["Sms", "Push", "Browser", "InApp"])
            .Should().BeFalse();
    }

    [Fact]
    public void First_channel_is_canonical_when_in_app_is_not_requested()
    {
        NotificationChannels.IsInboxChannel("Email", ["Email", "Sms"]).Should().BeTrue();
        NotificationChannels.IsInboxChannel("Sms", ["Email", "Sms"]).Should().BeFalse();
        NotificationChannels.IsInboxChannel("Browser", ["Sms", "Browser", "Push"]).Should().BeTrue();
    }

    [Fact]
    public void OrderForDispatch_puts_canonical_inbox_channel_first_and_deduplicates()
    {
        var ordered = NotificationChannels.OrderForDispatch(["Sms", "Push", "Browser", "InApp", "sms"]);

        ordered.Should().Equal("InApp", "Browser", "Push", "Sms");
    }

    [Theory]
    [InlineData("Ignition OFF: Ignition OFF", "Ignition OFF")]
    [InlineData("Ignition ON: Ignition ON", "Ignition ON")]
    [InlineData("ignition on: Ignition ON - Vehicle 1", "Ignition ON - Vehicle 1")]
    [InlineData("Ignition ON: LEB-8828", "Ignition ON: LEB-8828")]
    [InlineData("Fleet anomaly: off route", "Fleet anomaly: off route")]
    public void CollapseDuplicateTitlePrefix_removes_repeated_leading_subject_prefix(
        string input, string expected)
    {
        NotificationChannels.CollapseDuplicateTitlePrefix(input).Should().Be(expected);
    }

    [Fact]
    public void MarkTimesUtc_normalizes_historical_duplicate_title_prefixes()
    {
        var row = new NotificationDto(
            Id: 42,
            UserId: 7,
            Title: "Ignition OFF: Ignition OFF",
            Message: "Vehicle LEB-8828: ignition / ACC turned OFF.",
            Type: NotificationType.EngineCommandSent,
            IsRead: false,
            ReferenceId: 12,
            CreatedAt: new DateTime(2026, 12, 4, 7, 35, 0, DateTimeKind.Unspecified));

        var normalized = NotificationRepository.MarkTimesUtc(row);

        normalized.Title.Should().Be("Ignition OFF");
        normalized.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Migration_registry_includes_duplicate_cleanup_migration()
    {
        DatabaseMigrationRegistry.All.Select(m => m.Name)
            .Should().Contain("NotificationDuplicateCleanupMigration");
    }
}
