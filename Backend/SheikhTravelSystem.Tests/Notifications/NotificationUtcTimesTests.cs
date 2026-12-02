using System.Text.Json;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications.DTOs;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Notification times are stored as UTC. Dapper hands them back as DateTimeKind.Unspecified,
/// which serializes without "Z", and the ERP then reads a UTC time as local time
/// (an off-route alert at 3:34 PM PKT showed as 10:34 AM, "7h ago").
/// </summary>
public class NotificationUtcTimesTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static NotificationDto RowAsDapperReadsIt(DateTime? sent = null, DateTime? read = null) => new(
        Id: 1, UserId: 7, Title: "Fleet anomaly: off route", Message: "m",
        Type: NotificationType.Sos, IsRead: false, ReferenceId: null,
        CreatedAt: new DateTime(2026, 12, 2, 10, 34, 0, DateTimeKind.Unspecified),
        SentDate: sent, ReadDate: read);

    [Fact]
    public void Unspecified_time_serializes_without_zone_which_is_the_bug()
    {
        var json = JsonSerializer.Serialize(RowAsDapperReadsIt(), WebJson);

        json.Should().Contain("\"createdAt\":\"2026-12-02T10:34:00\"");
    }

    [Fact]
    public void MarkTimesUtc_makes_createdAt_serialize_with_Z()
    {
        var dto = NotificationRepository.MarkTimesUtc(RowAsDapperReadsIt());

        dto.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        dto.CreatedAt.Should().Be(new DateTime(2026, 12, 2, 10, 34, 0)); // same wall time, not shifted
        JsonSerializer.Serialize(dto, WebJson).Should().Contain("\"createdAt\":\"2026-12-02T10:34:00Z\"");
    }

    [Fact]
    public void MarkTimesUtc_marks_sent_and_read_dates_and_keeps_nulls()
    {
        var sent = new DateTime(2026, 12, 2, 10, 35, 0, DateTimeKind.Unspecified);
        var read = new DateTime(2026, 12, 2, 11, 0, 0, DateTimeKind.Unspecified);

        var withDates = NotificationRepository.MarkTimesUtc(RowAsDapperReadsIt(sent, read));
        withDates.SentDate!.Value.Kind.Should().Be(DateTimeKind.Utc);
        withDates.ReadDate!.Value.Kind.Should().Be(DateTimeKind.Utc);
        withDates.ReadDate.Should().Be(read);

        var withoutDates = NotificationRepository.MarkTimesUtc(RowAsDapperReadsIt());
        withoutDates.SentDate.Should().BeNull();
        withoutDates.ReadDate.Should().BeNull();
    }
}
