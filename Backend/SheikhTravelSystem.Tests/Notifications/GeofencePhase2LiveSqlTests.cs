using Dapper;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Infrastructure.Services.Notifications;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Delivery dashboard on a real SQL Server (throwaway database of the
/// fixture). Without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are reported as SKIPPED.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class GeofencePhase2LiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    // 21 Dec 2026, 12:00 in Karachi (the fixture's time zone).
    private static readonly DateTime Noon = new(2026, 12, 21, 7, 0, 0, DateTimeKind.Utc);

    private NotificationHistoryRepository History => new(fixture.Factory);

    private Task<TenantSeed> NewCompanyAsync() =>
        fixture.CreateTenantAsync($"phase2-{Guid.NewGuid():N}"[..17], enableTravel: false);

    /// <summary>One notification with its delivery log, one log row per answer, a minute apart.</summary>
    private async Task<int> AddAsync(
        TenantSeed company, string channel, string status, string?[] answers, DateTime? at = null, DateTime? nextRetry = null)
    {
        var created = at ?? Noon;
        await using var db = fixture.OpenDb();
        var id = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Notifications (TenantId, UserId, Title, Message, Type, Channel, DeliveryStatus, IsSent, IsRead, IsDeleted,
                                       RetryCount, NextRetryAt, CreatedAt)
            OUTPUT INSERTED.Id
            VALUES (@TenantId, @UserId, N'Zone entry', N'LEB-1 entered Depot', 1, @channel, @status, @sent, 0, 0, @retries, @nextRetry, @created)
            """, new
        {
            company.TenantId, company.UserId, channel, status, sent = status == "Sent",
            retries = nextRetry is null ? 0 : answers.Length, nextRetry, created
        });
        for (var i = 0; i < answers.Length; i++)
        {
            await db.ExecuteAsync("""
                INSERT INTO NotificationDeliveryLogs (NotificationId, TenantId, Channel, Status, Response, RetryCount, CreatedAt)
                VALUES (@id, @TenantId, @channel, @status, @response, @i, @at)
                """, new { id, company.TenantId, channel, status, response = answers[i], i, at = created.AddMinutes(i) });
        }

        return id;
    }

    private Task<NotificationHistoryPage> PageAsync(TenantSeed c, string? status = null, string? reason = null) =>
        History.GetDeliveriesAsync(new NotificationHistoryQuery(c.TenantId, null, null, null, status, null, 1, 50, reason));

    [TravelLiveSqlFact]
    public async Task History_shows_what_the_last_attempt_answered_not_the_alert_text()
    {
        var company = await NewCompanyAsync();
        var failed = await AddAsync(company, "Sms", "Failed", ["HTTP 500: busy", "Connection refused", "HTTP 401: bad login"]);
        var waiting = await AddAsync(company, "Sms", "Pending", ["Connection refused"], nextRetry: Noon.AddMinutes(5));
        var skipped = await AddAsync(company, "Push", "Skipped", ["The mobile app is not installed"]);
        var sent = await AddAsync(company, "Push", "Sent", ["FCM delivered to 1/1 token(s)"]);

        var rows = (await PageAsync(company)).Items.ToDictionary(r => (int)r.Id);

        rows[failed].FailureReason.Should().Be("HTTP 401: bad login");
        rows[failed].AttemptCount.Should().Be(3);
        rows[failed].LastAttemptAt.Should().Be(Noon.AddMinutes(2));
        rows[failed].CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        rows[waiting].Status.Should().Be("RetryScheduled");
        rows[waiting].FailureReason.Should().Be("Connection refused");
        rows[skipped].FailureReason.Should().Be("The mobile app is not installed");
        rows[sent].FailureReason.Should().BeNull();

        (await PageAsync(company, status: "RetryScheduled")).Items.Select(r => (int)r.Id).Should().Equal(waiting);
        (await PageAsync(company, reason: "credentials")).Items.Select(r => (int)r.Id).Should().Equal(failed);
    }

    [TravelLiveSqlFact]
    public async Task Summary_counts_each_notification_once_and_only_this_company()
    {
        var company = await NewCompanyAsync();
        var other = await NewCompanyAsync();
        await AddAsync(company, "Push", "Failed", ["timeout", "timeout", "timeout"]);
        await AddAsync(company, "Push", "Sent", ["ok"]);
        await AddAsync(company, "Push", "Skipped", ["The mobile app is not installed"]);
        await AddAsync(company, "Push", "Pending", ["timeout"], nextRetry: Noon.AddMinutes(5));
        await AddAsync(company, "Push", "Failed", ["timeout"], at: Noon.AddDays(-3));
        await AddAsync(other, "Push", "Failed", ["timeout"]);
        await using (var db = fixture.OpenDb())
        {
            await db.ExecuteAsync("""
                INSERT INTO NotificationDeliveries (TenantId, Channel, EscalationLevel, Recipient, Status, AttemptCount, ResponsePayload, CreatedAt)
                VALUES (@TenantId, N'Sms', 1, N'x', N'Failed', 3, N'No recipient phone', @Noon);
                """, new { company.TenantId, Noon });
        }

        var summary = await History.GetSummaryAsync(company.TenantId, Noon.AddHours(-1), Noon.AddHours(1));

        summary.Channels.Should().BeEquivalentTo(
        [
            new NotificationChannelSummary("Push", Sent: 1, Failed: 1, NotSent: 1, Waiting: 1),
            new NotificationChannelSummary("Sms", Sent: 0, Failed: 1, NotSent: 0, Waiting: 0)
        ]);
        summary.Reasons.Select(r => (r.Code, r.Failed, r.NotSent)).Should().BeEquivalentTo(
            [("network", 1, 0), ("no_contact", 1, 0), ("no_app", 0, 1)]);

        // The cause's number and the list behind it agree with the rules used in memory.
        foreach (var code in summary.Reasons.Select(r => r.Code))
            (await PageAsync(company, reason: code)).Items.Should().OnlyContain(r => DeliveryFailureReasons.Classify(r.FailureReason) == code);
    }
}
