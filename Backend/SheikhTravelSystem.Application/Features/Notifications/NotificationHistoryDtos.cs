namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>
/// A single delivery-attempt row surfaced to the ERP history page. Unifies rows coming out
/// of either pipeline so admins see one timeline regardless of whether the alert came
/// from Guardian (NotificationDeliveries) or the ERP NotificationCenter (Notifications).
/// Every field is plain data from the existing tables — Branch 4 is pure read, no new storage.
/// </summary>
public sealed record NotificationHistoryRow(
    /// <summary>"Guardian" for NotificationDeliveries rows, "Erp" for Notifications rows.</summary>
    string Pipeline,
    long Id,
    int TenantId,
    string? EventType,
    string? Title,
    string Channel,
    /// <summary>Normalised one of: Pending, Processing, Sent, Delivered, Failed, RetryScheduled, Acknowledged, Skipped, Unconfigured.</summary>
    string Status,
    string? Recipient,
    int? AttemptCount,
    string? ProviderReference,
    /// <summary>What the last attempt answered, for rows that have not arrived.</summary>
    string? FailureReason,
    DateTime CreatedAt,
    DateTime? LastAttemptAt,
    DateTime? NextRetryAt);

/// <summary>Row returned by the suppression audit — why an event was NOT fanned out.</summary>
public sealed record NotificationSuppressionRow(
    long Id,
    int? TenantId,
    string EventType,
    string? ReferenceType,
    int? ReferenceId,
    /// <summary>Decision: Suppress, Correlate, Skip, Notify (we usually filter out Notify rows in the UI).</summary>
    string Decision,
    string? Reason,
    int Priority,
    string? ChannelsJson,
    string? CooldownKey,
    DateTime CreatedAt);

public sealed record NotificationHistoryQuery(
    int TenantId,
    DateTime? FromDate,
    DateTime? ToDate,
    string? Channel,
    string? Status,
    string? Search,
    int Page,
    int PageSize,
    /// <summary>A <see cref="DeliveryFailureReasons"/> code: only rows that did not arrive for that cause.</summary>
    string? Reason = null);

public sealed record NotificationHistoryPage(
    IReadOnlyList<NotificationHistoryRow> Items,
    int Page,
    int PageSize,
    int Total);

public sealed record NotificationSuppressionPage(
    IReadOnlyList<NotificationSuppressionRow> Items,
    int Page,
    int PageSize,
    int Total);

/// <summary>
/// One channel over the chosen window. A notification counts once however often it was retried.
/// </summary>
public sealed record NotificationChannelSummary(string Channel, int Sent, int Failed, int NotSent, int Waiting)
{
    /// <summary>Percent of finished attempts that went out; null when nothing finished. NotSent is no attempt.</summary>
    public double? SuccessRate => Sent + Failed == 0 ? null : Math.Round(100d * Sent / (Sent + Failed), 1);
}

/// <summary>A cause and how many failed or not-sent notifications it explains.</summary>
public sealed record NotificationReasonSummary(string Code, string Label, int Failed, int NotSent);

public sealed record NotificationDeliverySummary(
    IReadOnlyList<NotificationChannelSummary> Channels,
    IReadOnlyList<NotificationReasonSummary> Reasons);
