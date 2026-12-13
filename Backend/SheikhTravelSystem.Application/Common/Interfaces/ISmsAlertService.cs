namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>Why an alert SMS cannot reach the signed-in user right now. Sent to clients as these strings.</summary>
public static class SmsBlockedReasons
{
    public const string GatewayOff = "gateway_off";
    public const string CompanyOff = "company_off";
    public const string UserOff = "user_off";
    public const string NoPhone = "no_phone";
    public const string InvalidPhone = "invalid_phone";
    public const string DailyLimit = "daily_limit";
}

/// <summary>What the signed-in user needs to know about alert SMS to their own number.</summary>
public sealed record SmsAlertStatusDto(
    bool GatewayReady,
    string Provider,
    bool CompanySmsEnabled,
    bool UserSmsEnabled,
    string? PhoneMasked,
    bool PhoneValid,
    int SentLast24Hours,
    int DailyCap,
    string? BlockedReason,
    string? BlockedMessage,
    DateTime? GatewayLastSeenUtc);

public sealed record SmsTestResultDto(bool Sent, string Status, string Message, string? PhoneMasked);

public interface ISmsAlertService
{
    Task<SmsAlertStatusDto> GetStatusAsync(int tenantId, int userId, CancellationToken cancellationToken = default);

    /// <summary>Sends one test SMS to the user's own profile number. At most three an hour per user.</summary>
    Task<SmsTestResultDto> SendTestAsync(int tenantId, int userId, CancellationToken cancellationToken = default);
}
