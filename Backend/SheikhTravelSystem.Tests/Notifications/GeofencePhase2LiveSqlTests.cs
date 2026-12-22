using Dapper;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.Geofences;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.Notifications.Commands;
using SheikhTravelSystem.Application.Features.Notifications.Queries;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Infrastructure.Services.Notifications;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Delivery dashboard, daily failure email and geofence templates on a real SQL Server (throwaway database of the
/// fixture). Without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are reported as SKIPPED.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class GeofencePhase2LiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    // 21 Dec 2026, 12:00 in Karachi (the fixture's time zone); its email is due from 03:00 UTC on the 22nd.
    private static readonly DateTime Noon = new(2026, 12, 21, 7, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime NextMorning = new(2026, 12, 22, 3, 30, 0, DateTimeKind.Utc);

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

    private (NotificationFailureDigestSender Digest, List<ChannelSendRequest> Mails) NewDigest(Func<ChannelSendResult> answer)
    {
        var mails = new List<ChannelSendRequest>();
        var email = new Mock<INotificationChannelSender>();
        email.SetupGet(s => s.Channel).Returns(NotificationChannels.Email);
        email.Setup(s => s.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ChannelSendRequest, CancellationToken>((r, _) => mails.Add(r))
            .ReturnsAsync(() => answer());
        var zones = new Mock<ITenantTimeZoneResolver>();
        zones.Setup(z => z.GetTenantTimeZoneAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi"));
        return (new NotificationFailureDigestSender(
            fixture.Factory, History, zones.Object, [email.Object],
            new ConfigurationBuilder().Build(), NullLogger<NotificationFailureDigestSender>.Instance), mails);
    }

    private async Task SwitchEmailAsync(TenantSeed company, bool on)
    {
        using var session = fixture.Open(company);
        var settings = session.Get<ISettingsRepository>();
        await new SetFailureDigestCommandHandler(settings).Handle(new(company.TenantId, on), default);
        (await new GetFailureDigestQueryHandler(settings).Handle(new(company.TenantId), default)).Data.Should().Be(on);
    }

    [TravelLiveSqlFact]
    public async Task Daily_email_is_opt_in_goes_to_this_companys_admins_and_only_once_a_day()
    {
        var on = await NewCompanyAsync();
        var off = await NewCompanyAsync();
        var quiet = await NewCompanyAsync();
        await AddAsync(on, "Push", "Failed", ["timeout"]);
        await AddAsync(off, "Push", "Failed", ["timeout"]);
        await AddAsync(quiet, "Push", "Sent", ["ok"]);
        await SwitchEmailAsync(on, true);
        await SwitchEmailAsync(quiet, true);
        string admin;
        await using (var db = fixture.OpenDb())
        {
            admin = (await db.ExecuteScalarAsync<string>("SELECT Email FROM Users WHERE Id = @UserId", new { on.UserId }))!;
            await db.ExecuteAsync("""
                INSERT INTO Users (TenantId, FullName, Email, PasswordHash, Phone, Role, IsActive)
                VALUES (@TenantId, N'Driver', @Email, N'x', N'', 3, 1)
                """, new { on.TenantId, Email = $"driver-{on.Slug}@example.test" });
        }

        var (digest, mails) = NewDigest(() => new ChannelSendResult(true, "Sent", null));
        await digest.RunAsync(NextMorning.AddHours(-1));
        mails.Should().BeEmpty("07:30 is before 08:00");

        await digest.RunAsync(NextMorning);
        await digest.RunAsync(NextMorning.AddMinutes(10));

        var mail = mails.Should().ContainSingle().Subject;
        mail.TenantId.Should().Be(on.TenantId);
        mail.Email.Should().Be(admin);
        mail.Title.Should().Contain("1 notification failed on 21 Dec 2026");
        mail.Message.Should().NotContain("LEB-1");

        await SwitchEmailAsync(on, false);
        await SwitchEmailAsync(quiet, false);
    }

    [TravelLiveSqlFact]
    public async Task Daily_email_that_did_not_go_out_is_tried_three_times_an_hour_apart()
    {
        var company = await NewCompanyAsync();
        await AddAsync(company, "Push", "Failed", ["timeout"]);
        await SwitchEmailAsync(company, true);
        var (digest, mails) = NewDigest(() => new ChannelSendResult(false, "Failed", "down"));

        await digest.RunAsync(NextMorning);
        await digest.RunAsync(NextMorning.AddMinutes(30));
        mails.Should().HaveCount(1);
        await digest.RunAsync(NextMorning.AddMinutes(61));
        await digest.RunAsync(NextMorning.AddMinutes(122));
        await digest.RunAsync(NextMorning.AddMinutes(183));
        mails.Should().HaveCount(3);

        await SwitchEmailAsync(company, false);
    }

    [TravelLiveSqlFact]
    public async Task Templates_keep_their_settings_and_stay_inside_the_company()
    {
        var a = await NewCompanyAsync();
        var b = await NewCompanyAsync();
        var settings = new GeofenceTemplateSettingsDto
        {
            Type = "Warehouse", Color = "#0f766e", AlertOnExit = true, SpeedLimitKmh = 30.5m, NotifyChannels = ["InApp", "Push"]
        };
        using var sessionA = fixture.Open(a);
        using var sessionB = fixture.Open(b);
        var repoA = sessionA.Get<IGeofenceWorkspaceRepository>();
        var repoB = sessionB.Get<IGeofenceWorkspaceRepository>();

        var id = (await repoA.CreateTemplateAsync(new(" Yard ", settings))).Data;
        (await repoA.CreateTemplateAsync(new("yard", settings))).Success.Should().BeFalse("names are unique in a company");

        var saved = (await repoA.GetTemplatesAsync()).Should().ContainSingle().Subject;
        saved.Name.Should().Be("Yard");
        saved.Settings.Should().BeEquivalentTo(settings);

        (await repoB.GetTemplatesAsync()).Should().BeEmpty();
        (await repoB.DeleteTemplateAsync(id)).Success.Should().BeFalse();
        (await repoB.CreateTemplateAsync(new("Yard", settings))).Success.Should().BeTrue();

        (await repoA.DeleteTemplateAsync(id)).Success.Should().BeTrue();
        (await repoA.GetTemplatesAsync()).Should().BeEmpty();
        (await repoA.CreateTemplateAsync(new("Yard", settings))).Success.Should().BeTrue("a deleted name can be used again");
    }

    [TravelLiveSqlFact]
    public async Task Migration_can_run_twice() =>
        await GeofencePhase2Migration.ApplyAsync(fixture.Factory, NullLogger.Instance);
}
