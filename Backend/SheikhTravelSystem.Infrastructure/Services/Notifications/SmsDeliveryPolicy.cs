using System.Security.Cryptography;
using System.Text;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Application.Features.Settings;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

/// <summary>
/// Dapper-backed <see cref="ISmsDeliveryPolicy"/>. The company switch is the "SmsEnabled" key the
/// Settings → Notifications screen already saves in PlatformSettings. Caps are counted from
/// SmsSendLog, so they hold across restarts and across both alert pipelines.
/// </summary>
public sealed class SmsDeliveryPolicy(
    IDbConnectionFactory dbFactory,
    IMemoryCache memoryCache,
    IConfiguration configuration,
    ILogger<SmsDeliveryPolicy> logger) : ISmsDeliveryPolicy
{
    public const string CompanySwitchKey = "SmsEnabled";
    private static readonly TimeSpan SwitchCacheTime = TimeSpan.FromSeconds(30);

    public int DailyCapPerCompany =>
        Math.Max(0, configuration.GetValue("Notifications:Sms:DailyCapPerCompany", 300));

    private int HourlyCapPerNumber =>
        Math.Max(0, configuration.GetValue("Notifications:Sms:HourlyCapPerNumber", 20));

    public async Task<bool> IsCompanySmsEnabledAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0)
            return false;

        var cacheKey = $"sms:company-switch:{tenantId}";
        if (memoryCache.TryGetValue(cacheKey, out bool cached))
            return cached;

        using var connection = dbFactory.CreateConnection();
        var value = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            """
            SELECT TOP 1 Value FROM PlatformSettings
            WHERE TenantId = @TenantId AND Category = @Category AND [Key] = @Key AND IsActive = 1
            """,
            new { TenantId = tenantId, Category = SettingsCategories.Notifications, Key = CompanySwitchKey },
            cancellationToken: cancellationToken));

        var enabled = bool.TryParse(value, out var parsed) && parsed;
        memoryCache.Set(cacheKey, enabled, SwitchCacheTime);
        return enabled;
    }

    public async Task<SmsCapDecision> CheckCapsAsync(
        int tenantId, string phoneE164, int priority, CancellationToken cancellationToken = default)
    {
        // A cap must never hold back an SOS or a theft alert.
        if (priority >= 4)
            return SmsCapDecision.Ok;

        var dailyCap = DailyCapPerCompany;
        var hourlyCap = HourlyCapPerNumber;
        if (dailyCap == 0 && hourlyCap == 0)
            return SmsCapDecision.Ok;

        using var connection = dbFactory.CreateConnection();
        var counts = await connection.QuerySingleAsync<(int Company, int Number)>(new CommandDefinition(
            """
            SELECT
                (SELECT COUNT(*) FROM SmsSendLog
                 WHERE TenantId = @TenantId AND Status = 'Sent'
                   AND CreatedAt > DATEADD(HOUR, -24, SYSUTCDATETIME())) AS Company,
                (SELECT COUNT(*) FROM SmsSendLog
                 WHERE TenantId = @TenantId AND PhoneHash = @PhoneHash AND Status = 'Sent'
                   AND CreatedAt > DATEADD(HOUR, -1, SYSUTCDATETIME())) AS Number
            """,
            new { TenantId = tenantId, PhoneHash = HashPhone(phoneE164) },
            cancellationToken: cancellationToken));

        if (dailyCap > 0 && counts.Company >= dailyCap)
            return new SmsCapDecision(false, $"Daily SMS limit reached ({dailyCap} in 24 hours)");

        if (hourlyCap > 0 && counts.Number >= hourlyCap)
            return new SmsCapDecision(false, $"Hourly SMS limit for this number reached ({hourlyCap} in 1 hour)");

        return SmsCapDecision.Ok;
    }

    public async Task RecordAsync(SmsSendLogEntry entry, CancellationToken cancellationToken = default)
    {
        try
        {
            using var connection = dbFactory.CreateConnection();
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO SmsSendLog
                    (TenantId, UserId, NotificationId, Source, PhoneHash, PhoneMasked, Provider,
                     GatewayMessageId, Status, Reason, Segments)
                VALUES
                    (@TenantId, @UserId, @NotificationId, @Source, @PhoneHash, @PhoneMasked, @Provider,
                     @GatewayMessageId, @Status, @Reason, @Segments)
                """,
                new
                {
                    entry.TenantId,
                    entry.UserId,
                    entry.NotificationId,
                    entry.Source,
                    PhoneHash = HashPhone(entry.PhoneE164),
                    PhoneMasked = PhoneNumberNormalizer.Mask(entry.PhoneE164),
                    entry.Provider,
                    entry.GatewayMessageId,
                    entry.Status,
                    Reason = Truncate(entry.Reason, 300),
                    Segments = Math.Max(1, entry.Segments)
                },
                cancellationToken: cancellationToken));
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // The log feeds the caps and the usage count; losing a line must not lose the SMS result.
            logger.LogWarning(ex, "Could not write SmsSendLog for tenant {TenantId}", entry.TenantId);
        }
    }

    public async Task<int> CountSentLast24HoursAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM SmsSendLog
            WHERE TenantId = @TenantId AND Status = 'Sent'
              AND CreatedAt > DATEADD(HOUR, -24, SYSUTCDATETIME())
            """,
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));
    }

    public async Task<int> CountTestsLastHourAsync(int tenantId, int userId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT COUNT(*) FROM SmsSendLog
            WHERE TenantId = @TenantId AND UserId = @UserId AND Source = @Source
              AND CreatedAt > DATEADD(HOUR, -1, SYSUTCDATETIME())
            """,
            new { TenantId = tenantId, UserId = userId, Source = SmsSendSources.Test },
            cancellationToken: cancellationToken));
    }

    /// <summary>The per-number cap needs to recognise a number, not to read it, so only its hash is stored.</summary>
    public static string HashPhone(string phoneE164) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(phoneE164.Trim())));

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) || value.Length <= max ? value : value[..max];
}
