using Dapper;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.WhatsApp;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Infrastructure.Services;
using SheikhTravelSystem.Infrastructure.Services.Notifications;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Delivery outcomes and the "Failed" number on a real SQL Server (throwaway database of the fixture).
/// Without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are reported as SKIPPED.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class NotificationDeliveryStatusLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private sealed record Row(string DeliveryStatus, bool IsSent, int RetryCount, DateTime? NextRetryAt);

    private Task<TenantSeed> NewCompanyAsync() =>
        fixture.CreateTenantAsync($"delivery-{Guid.NewGuid():N}"[..17], enableTravel: false);

    private async Task<int> SendPushAsync(TenantSeed company, ChannelSendResult answer)
    {
        var sender = new Mock<INotificationChannelSender>();
        sender.SetupGet(s => s.Channel).Returns(NotificationChannels.Push);
        sender.Setup(s => s.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        var service = new NotificationService(
            fixture.Factory, Mock.Of<ITenantContext>(), [sender.Object], Mock.Of<INotificationRealtimePublisher>(),
            Mock.Of<IDistributedCache>(), Mock.Of<IAlertNotificationAudit>(),
            new ConfigurationBuilder().Build(), NullLogger<NotificationService>.Instance);

        return await service.CreateAndDispatchAsync(new NotificationCreateOptions(
            company.UserId, company.TenantId, "Zone entry", "LEB-1 entered Depot", NotificationType.TripDelayed,
            Channel: NotificationChannels.Push, SendNow: true));
    }

    private async Task<Row> ReadAsync(int id)
    {
        await using var db = fixture.OpenDb();
        return await db.QuerySingleAsync<Row>(
            "SELECT DeliveryStatus, IsSent, RetryCount, NextRetryAt FROM Notifications WHERE Id = @id", new { id });
    }

    [TravelLiveSqlFact]
    public async Task Skipped_and_permanent_failures_are_final_and_other_failures_are_retried()
    {
        var company = await NewCompanyAsync();

        var skipped = await ReadAsync(await SendPushAsync(company, new(false, "Skipped", "No app")));
        var refused = await ReadAsync(await SendPushAsync(company, new(false, "Failed", "Bad number", Permanent: true)));
        var timedOut = await ReadAsync(await SendPushAsync(company, new(false, "Failed", "Timeout")));

        skipped.Should().Be(new Row("Skipped", false, 0, null));
        refused.Should().Be(new Row("Failed", false, 0, null));
        timedOut.DeliveryStatus.Should().Be("Pending");
        timedOut.RetryCount.Should().Be(1);
        timedOut.NextRetryAt.Should().NotBeNull();
    }

    [TravelLiveSqlFact]
    public async Task Failed_counts_each_notification_once_and_matches_the_failed_tab()
    {
        var company = await NewCompanyAsync();
        var other = await NewCompanyAsync();
        var failedId = await SendPushAsync(company, new(false, "Failed", "Bad number", Permanent: true));
        await SendPushAsync(company, new(false, "Skipped", "No app"));
        await SendPushAsync(company, new(false, "Unconfigured", "Off"));
        await SendPushAsync(company, new(false, "Failed", "Timeout"));
        await SendPushAsync(other, new(false, "Failed", "Bad number", Permanent: true));
        await using (var db = fixture.OpenDb())
        {
            // Two earlier attempts of the same notification, as the retry loop logs them.
            await db.ExecuteAsync("""
                INSERT INTO NotificationDeliveryLogs (NotificationId, TenantId, Channel, Status, RetryCount, CreatedAt)
                VALUES (@Id, @TenantId, N'Push', N'Failed', 1, GETUTCDATE()), (@Id, @TenantId, N'Push', N'Failed', 2, GETUTCDATE());
                """, new { Id = failedId, company.TenantId });
        }

        var repository = new NotificationRepository(fixture.Factory);
        var stats = await repository.GetStatsAsync(company.TenantId, company.UserId);
        var tab = await repository.GetPagedAsync(
            company.TenantId, company.UserId, 1, 50, null, null, null, null, null, null, null, null,
            archived: false, trash: false, failedOnly: true);

        stats.Failed.Should().Be(1);
        tab.Items.Select(n => n.Id).Should().Equal(failedId);

        // Another company's id with this user sees nothing.
        (await repository.GetStatsAsync(other.TenantId, company.UserId)).Failed.Should().Be(0);
    }

    [TravelLiveSqlFact]
    public async Task WhatsApp_reads_the_number_from_the_profile_only_inside_the_same_company()
    {
        var company = await NewCompanyAsync();
        var other = await NewCompanyAsync();
        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("UPDATE Users SET Phone = N'03012345678' WHERE Id = @UserId", new { company.UserId });

        var account = new WhatsAppAccountRow(1, 1, "PK", "Test", "+920000000000", "Sales", "pn", null, true, true);
        var inbox = new Mock<IWhatsAppInboxRepository>();
        inbox.Setup(r => r.ListActiveAccountRowsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([account]);
        inbox.Setup(r => r.GetLastIncomingMessageAtAsync(1, 1, "+923012345678", It.IsAny<CancellationToken>()))
            .ReturnsAsync(DateTime.UtcNow.AddMinutes(-5));
        var credentials = new Mock<IWhatsAppAccountConfig>();
        credentials.Setup(c => c.ResolveCredentials(account)).Returns(new WhatsAppAccountCredentials("pn", "token", null));
        var routing = new Mock<IWhatsAppRoutingService>();
        routing.Setup(r => r.ResolveAccountCode(It.IsAny<string?>())).Returns("PK");
        var cloud = new Mock<IWhatsAppCloudApiService>();
        cloud.Setup(c => c.SendTextAsync(account, "923012345678", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(WhatsAppCloudApiResult.Ok("wamid"));
        var sender = new WhatsAppNotificationSender(
            new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["WhatsApp:Enabled"] = "true" }).Build(),
            Options.Create(new WhatsAppOptions()), cloud.Object, inbox.Object, Mock.Of<IWhatsAppTemplateRepository>(),
            credentials.Object, routing.Object, Mock.Of<IWhatsAppAccountResolver>(), fixture.Factory,
            NullLogger<WhatsAppNotificationSender>.Instance);
        ChannelSendRequest For(int tenantId) => new(
            1, company.UserId, tenantId, "Zone entry", "LEB-1 entered Depot", NotificationChannels.WhatsApp);

        (await sender.SendAsync(For(company.TenantId))).Success.Should().BeTrue();

        var wrongCompany = await sender.SendAsync(For(other.TenantId));
        wrongCompany.Status.Should().Be("Failed");
        wrongCompany.Response.Should().Contain("No recipient phone");
        cloud.Verify(c => c.SendTextAsync(
            It.IsAny<WhatsAppAccountRow>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
