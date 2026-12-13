namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>One line of the SMS send log: what was handed to the gateway, or why it was not.</summary>
public sealed record SmsSendLogEntry(
    int TenantId,
    int? UserId,
    int? NotificationId,
    string Source,
    string PhoneE164,
    string Status,
    string? Reason,
    string? Provider,
    string? GatewayMessageId,
    int Segments);

public sealed record SmsCapDecision(bool Allowed, string? Reason)
{
    public static readonly SmsCapDecision Ok = new(true, null);
}

public static class SmsSendSources
{
    public const string Alert = "Alert";
    public const string Guardian = "Guardian";
    public const string Test = "Test";
}

/// <summary>
/// The rules every outgoing SMS passes, whichever pipeline raised it: the company's own SMS
/// switch, and the caps that protect the gateway SIM and the SMS bill.
/// </summary>
public interface ISmsDeliveryPolicy
{
    /// <summary>Settings → Notifications → "SMS Notifications" for this company. Off when never set.</summary>
    Task<bool> IsCompanySmsEnabledAsync(int tenantId, CancellationToken cancellationToken = default);

    /// <summary>Daily cap per company and hourly cap per number. Critical alerts (priority 4+) are never capped.</summary>
    Task<SmsCapDecision> CheckCapsAsync(
        int tenantId, string phoneE164, int priority, CancellationToken cancellationToken = default);

    Task RecordAsync(SmsSendLogEntry entry, CancellationToken cancellationToken = default);

    Task<int> CountSentLast24HoursAsync(int tenantId, CancellationToken cancellationToken = default);

    Task<int> CountTestsLastHourAsync(int tenantId, int userId, CancellationToken cancellationToken = default);

    int DailyCapPerCompany { get; }
}
