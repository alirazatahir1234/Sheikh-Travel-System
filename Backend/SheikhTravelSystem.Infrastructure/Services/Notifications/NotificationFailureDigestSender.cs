using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.Settings;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

/// <summary>
/// Mails yesterday's failure counts to the administrators of each company that switched the email on. One row per
/// company and local day in NotificationDigestRuns is claimed before mailing, so a restart or a second server never
/// mails the same day twice. When no mail went out at all, the day is tried again after an hour, three times in all.
/// </summary>
public sealed class NotificationFailureDigestSender(
    IDbConnectionFactory dbFactory,
    INotificationHistoryRepository history,
    ITenantTimeZoneResolver zones,
    IEnumerable<INotificationChannelSender> senders,
    IConfiguration configuration,
    ILogger<NotificationFailureDigestSender> logger)
{
    private const int MaxAttempts = 3;
    private static readonly string[] AdminRoleCodes = ["TENANT_ADMIN", "OWNER"];

    private sealed record Company(int Id, string Name);

    // PLATFORM-SCOPE: background job over every company that opted in; each company is then handled by its own id.
    public async Task RunAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        List<Company> companies;
        using (var connection = dbFactory.CreateConnection())
        {
            companies = (await connection.QueryAsync<Company>(new CommandDefinition(
                """
                SELECT t.Id, t.Name
                FROM Tenants t
                INNER JOIN PlatformSettings ps ON ps.TenantId = t.Id AND ps.Category = @Category AND ps.[Key] = @Key
                WHERE t.IsActive = 1 AND (t.Status = N'Active' OR t.Status IS NULL) AND ps.IsActive = 1 AND LOWER(ps.Value) = N'true'
                """,
                new { Category = SettingsCategories.Notifications, Key = NotificationFailureDigest.SettingKey },
                cancellationToken: cancellationToken))).ToList();
        }

        foreach (var company in companies)
        {
            try
            {
                await RunForCompanyAsync(company, nowUtc, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Daily failure email failed for tenant {TenantId}", company.Id);
            }
        }
    }

    private async Task RunForCompanyAsync(Company company, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var zone = await zones.GetTenantTimeZoneAsync(company.Id, cancellationToken);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), zone);
        if (NotificationFailureDigest.DayToReport(localNow) is not { } day)
            return;

        if (!await ClaimAsync(company.Id, day, nowUtc, cancellationToken))
            return;

        var (from, to) = TenantTimeZoneHelper.LocalDayRangeUtc(day, day, zone);
        var summary = await history.GetSummaryAsync(company.Id, from, to, cancellationToken);
        var failed = NotificationFailureDigest.FailedCount(summary);
        if (failed == 0)
        {
            await FinishAsync(company.Id, day, "Nothing failed", failed, 0, cancellationToken);
            return;
        }

        var sender = senders.First(s => s.Channel == NotificationChannels.Email);
        var portalUrl = configuration["Notifications:Email:PortalUrl"] ?? configuration["Portal:ReturnBaseUrl"];
        var html = NotificationFailureDigest.BuildHtml(company.Name, day, summary, portalUrl);
        var sent = 0;
        foreach (var email in await AdminEmailsAsync(company.Id, cancellationToken))
        {
            var result = await sender.SendAsync(new ChannelSendRequest(
                0, null, company.Id, NotificationFailureDigest.Subject(day, failed), html,
                NotificationChannels.Email, Email: email), cancellationToken);
            // "Skipped" (address cannot receive mail) is reported as handled, but nothing went out.
            if (result.Success && !string.Equals(result.Status, "Skipped", StringComparison.OrdinalIgnoreCase))
                sent++;
        }

        await FinishAsync(company.Id, day, sent > 0 ? "Sent" : "NotSent", failed, sent, cancellationToken);
        logger.LogInformation(
            "Daily failure email for tenant {TenantId}: {Failed} failed, mailed to {Sent} administrator(s)", company.Id, failed, sent);
    }

    private async Task<bool> ClaimAsync(int tenantId, DateOnly day, DateTime nowUtc, CancellationToken cancellationToken)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SET NOCOUNT ON;
            DECLARE @Claimed INT = 0;
            UPDATE NotificationDigestRuns
            SET Status = N'Sending', Attempts = Attempts + 1, LastAttemptAt = @Now
            WHERE TenantId = @TenantId AND LocalDate = @Day AND Status = N'NotSent'
              AND Attempts < @MaxAttempts AND LastAttemptAt <= DATEADD(HOUR, -1, @Now);
            SET @Claimed = @@ROWCOUNT;
            IF @Claimed = 0
            BEGIN
                INSERT INTO NotificationDigestRuns (TenantId, LocalDate, Status, Attempts, LastAttemptAt)
                SELECT @TenantId, @Day, N'Sending', 1, @Now
                WHERE NOT EXISTS (SELECT 1 FROM NotificationDigestRuns WITH (UPDLOCK, HOLDLOCK)
                                  WHERE TenantId = @TenantId AND LocalDate = @Day);
                SET @Claimed = @@ROWCOUNT;
            END
            SELECT @Claimed;
            """,
            new { TenantId = tenantId, Day = day.ToDateTime(TimeOnly.MinValue), Now = nowUtc, MaxAttempts },
            cancellationToken: cancellationToken)) > 0;
    }

    private async Task FinishAsync(
        int tenantId, DateOnly day, string status, int failed, int recipients, CancellationToken cancellationToken)
    {
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE NotificationDigestRuns SET Status = @Status, FailedCount = @Failed, Recipients = @Recipients
            WHERE TenantId = @TenantId AND LocalDate = @Day
            """,
            new { TenantId = tenantId, Day = day.ToDateTime(TimeOnly.MinValue), Status = status, Failed = failed, Recipients = recipients },
            cancellationToken: cancellationToken));
    }

    /// <summary>Active administrators of this company (legacy Admin role, or the TENANT_ADMIN / OWNER role).</summary>
    private async Task<IReadOnlyList<string>> AdminEmailsAsync(int tenantId, CancellationToken cancellationToken)
    {
        using var connection = dbFactory.CreateConnection();
        return (await connection.QueryAsync<string>(new CommandDefinition(
            """
            SELECT DISTINCT u.Email
            FROM Users u
            WHERE u.TenantId = @TenantId AND u.IsActive = 1 AND u.IsDeleted = 0 AND NULLIF(u.Email, N'') IS NOT NULL
              AND (u.Role = @Admin OR EXISTS (
                    SELECT 1 FROM UserRoles ur
                    INNER JOIN Roles r ON r.Id = ur.RoleId AND r.TenantId = u.TenantId AND r.IsActive = 1
                    WHERE ur.UserId = u.Id AND r.Code IN @Codes))
            """,
            new { TenantId = tenantId, Admin = (int)UserRole.Admin, Codes = AdminRoleCodes },
            cancellationToken: cancellationToken))).ToList();
    }
}
