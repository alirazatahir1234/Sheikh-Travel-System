using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

/// <summary>
/// Answers "will an alert SMS reach me?" for the signed-in user and sends the test SMS.
/// It reads the same settings and rules the sender uses, so the screen and the sender agree.
/// </summary>
public sealed class SmsAlertService(
    IConfiguration configuration,
    IDbConnectionFactory dbFactory,
    ISmsDeliveryPolicy policy,
    INotificationService notifications,
    IHttpClientFactory httpClientFactory,
    IMemoryCache memoryCache,
    ILogger<SmsAlertService> logger) : ISmsAlertService
{
    public const int TestsPerHour = 3;
    private const string GatewaySeenCacheKey = "sms:gateway-last-seen";

    public async Task<SmsAlertStatusDto> GetStatusAsync(
        int tenantId, int userId, CancellationToken cancellationToken = default)
    {
        var section = configuration.GetSection("Notifications:Sms");
        var provider = section.GetValue<string>("Provider") ?? "Console";
        var gatewayReady = IsGatewayReady(section, provider);

        using var connection = dbFactory.CreateConnection();
        var user = await connection.QuerySingleOrDefaultAsync<(string? Phone, bool? SmsEnabled)>(new CommandDefinition(
            """
            SELECT u.Phone, p.SmsEnabled
            FROM Users u
            LEFT JOIN NotificationPreferences p ON p.UserId = u.Id
            WHERE u.Id = @UserId AND u.TenantId = @TenantId AND u.IsDeleted = 0
            """,
            new { UserId = userId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        var country = section.GetValue<string>("DefaultCountryCode") ?? PhoneNumberNormalizer.DefaultCountryCode;
        var hasPhone = !string.IsNullOrWhiteSpace(user.Phone);
        var e164 = PhoneNumberNormalizer.ToE164(user.Phone, country);
        var userSmsEnabled = user.SmsEnabled ?? true;

        var companyEnabled = await policy.IsCompanySmsEnabledAsync(tenantId, cancellationToken);
        var sent = await policy.CountSentLast24HoursAsync(tenantId, cancellationToken);
        var cap = policy.DailyCapPerCompany;

        var reason =
            !gatewayReady ? SmsBlockedReasons.GatewayOff
            : !companyEnabled ? SmsBlockedReasons.CompanyOff
            : !userSmsEnabled ? SmsBlockedReasons.UserOff
            : !hasPhone ? SmsBlockedReasons.NoPhone
            : e164 is null ? SmsBlockedReasons.InvalidPhone
            : cap > 0 && sent >= cap ? SmsBlockedReasons.DailyLimit
            : null;

        DateTime? lastSeen = null;
        if (gatewayReady && string.Equals(provider, SmsNotificationSender.AndroidGatewayProvider, StringComparison.OrdinalIgnoreCase))
            lastSeen = await GetGatewayLastSeenAsync(section.GetSection(SmsNotificationSender.AndroidGatewayProvider), cancellationToken);

        return new SmsAlertStatusDto(
            gatewayReady,
            provider,
            companyEnabled,
            userSmsEnabled,
            hasPhone ? PhoneNumberNormalizer.Mask(user.Phone) : null,
            e164 is not null,
            sent,
            cap,
            reason,
            MessageFor(reason, cap),
            lastSeen);
    }

    public async Task<SmsTestResultDto> SendTestAsync(
        int tenantId, int userId, CancellationToken cancellationToken = default)
    {
        var status = await GetStatusAsync(tenantId, userId, cancellationToken);

        // The daily limit is checked by the sender itself; every other reason means nothing can be sent.
        if (status.BlockedReason is not null && status.BlockedReason != SmsBlockedReasons.DailyLimit)
            return new SmsTestResultDto(false, "Blocked", status.BlockedMessage ?? "SMS cannot be sent.", status.PhoneMasked);

        if (await policy.CountTestsLastHourAsync(tenantId, userId, cancellationToken) >= TestsPerHour)
        {
            return new SmsTestResultDto(
                false, "RateLimited",
                $"You can send {TestsPerHour} test SMS per hour. Try again later.", status.PhoneMasked);
        }

        var id = await notifications.CreateAndDispatchAsync(new NotificationCreateOptions(
            userId,
            tenantId,
            "SheikhGo test SMS",
            $"{SmsText.BrandPrefix}Test SMS. Vehicle alerts for your company will arrive on this number.",
            NotificationType.EngineCommandSent,
            Priority: 2,
            Channel: NotificationChannels.Sms,
            TemplateKey: SmsNotificationSender.TestTemplateKey,
            SendNow: true,
            Module: "Notifications",
            IsInboxVisible: false), cancellationToken);

        if (id <= 0)
        {
            return new SmsTestResultDto(
                false, "Blocked", MessageFor(SmsBlockedReasons.UserOff, status.DailyCap)!, status.PhoneMasked);
        }

        using var connection = dbFactory.CreateConnection();
        var outcome = await connection.QuerySingleOrDefaultAsync<(string? DeliveryStatus, string? Response)>(new CommandDefinition(
            """
            SELECT n.DeliveryStatus,
                   (SELECT TOP 1 l.Response FROM NotificationDeliveryLogs l
                    WHERE l.NotificationId = n.Id AND l.TenantId = n.TenantId
                    ORDER BY l.Id DESC) AS Response
            FROM Notifications n
            WHERE n.Id = @Id AND n.TenantId = @TenantId
            """,
            new { Id = id, TenantId = tenantId },
            cancellationToken: cancellationToken));

        var deliveryStatus = outcome.DeliveryStatus ?? "Pending";
        var sent = string.Equals(deliveryStatus, "Sent", StringComparison.OrdinalIgnoreCase);
        var message = sent
            ? $"Test SMS sent to {status.PhoneMasked}. It can take up to a minute to arrive."
            : string.IsNullOrWhiteSpace(outcome.Response)
                ? $"Test SMS was not sent ({deliveryStatus})."
                : $"Test SMS was not sent: {outcome.Response}";

        return new SmsTestResultDto(sent, deliveryStatus, message, status.PhoneMasked);
    }

    private static bool IsGatewayReady(IConfigurationSection section, string provider)
    {
        if (!section.GetValue("Enabled", false))
            return false;

        if (string.Equals(provider, "Http", StringComparison.OrdinalIgnoreCase))
            return !string.IsNullOrWhiteSpace(section.GetValue<string>("Http:BaseUrl"));

        if (string.Equals(provider, SmsNotificationSender.AndroidGatewayProvider, StringComparison.OrdinalIgnoreCase))
        {
            return !string.IsNullOrWhiteSpace(section.GetValue<string>("AndroidGateway:Username"))
                && !string.IsNullOrWhiteSpace(section.GetValue<string>("AndroidGateway:Password"));
        }

        return false;
    }

    private static string? MessageFor(string? reason, int dailyCap) => reason switch
    {
        SmsBlockedReasons.GatewayOff => "SMS sending is not set up on the server yet.",
        SmsBlockedReasons.CompanyOff => "SMS is switched off for your company. Turn on \"SMS Notifications\" in Settings → Notifications.",
        SmsBlockedReasons.UserOff => "SMS is switched off in your notification preferences.",
        SmsBlockedReasons.NoPhone => "Your profile has no phone number. Add one in My Profile.",
        SmsBlockedReasons.InvalidPhone => "The phone number on your profile is not a valid mobile number.",
        SmsBlockedReasons.DailyLimit => $"Your company reached today's SMS limit ({dailyCap}). Critical alerts are still sent.",
        _ => null
    };

    /// <summary>
    /// When the gateway phone last talked to its server. A phone that is switched off or offline
    /// is the usual reason an SMS is accepted but never arrives.
    /// </summary>
    private async Task<DateTime?> GetGatewayLastSeenAsync(IConfigurationSection gateway, CancellationToken cancellationToken)
    {
        if (memoryCache.TryGetValue(GatewaySeenCacheKey, out DateTime? cached))
            return cached;

        DateTime? lastSeen = null;
        try
        {
            var baseUrl = gateway.GetValue<string>("BaseUrl");
            if (string.IsNullOrWhiteSpace(baseUrl))
                baseUrl = SmsNotificationSender.DefaultAndroidGatewayBaseUrl;

            var token = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
                $"{gateway.GetValue<string>("Username")}:{gateway.GetValue<string>("Password")}"));

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));

            var client = httpClientFactory.CreateClient(SmsNotificationSender.HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl.TrimEnd('/')}/devices");
            request.Headers.TryAddWithoutValidation("Authorization", $"Basic {token}");
            using var response = await client.SendAsync(request, timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var device in doc.RootElement.EnumerateArray())
                    {
                        if (device.ValueKind == JsonValueKind.Object
                            && device.TryGetProperty("lastSeen", out var seen)
                            && seen.ValueKind == JsonValueKind.String
                            && DateTime.TryParse(seen.GetString(), null,
                                System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed)
                            && (lastSeen is null || parsed > lastSeen))
                        {
                            lastSeen = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug(ex, "Could not read the SMS phone gateway's device list");
        }

        memoryCache.Set(GatewaySeenCacheKey, lastSeen, TimeSpan.FromSeconds(60));
        return lastSeen;
    }
}
