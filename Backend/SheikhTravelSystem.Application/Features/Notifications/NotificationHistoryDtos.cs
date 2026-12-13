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
    /// <summary>Normalised one of: Pending, Processing, Sent, Delivered, Failed, RetryScheduled, Acknowledged, Suppressed.</summary>
    string Status,
    string? Recipient,
    int? AttemptCount,
    string? ProviderReference,
    /// <summary>Gateway response for SMS / provider; the "why it failed" text.</summary>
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
    int PageSize);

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
