namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>
/// Read-only history over existing audit tables — Branch 4 adds no storage. See
/// <see cref="NotificationHistoryRow"/> for the unified shape. Two separate endpoints
/// because the data sources, filters and intended audience differ:
///  * Delivery history = "what did we actually send and how did the gateway respond?"
///    (operations, customer-support).
///  * Suppression audit = "what did the decision engine decide NOT to send and why?"
///    (notification-config debugging, cooldown tuning).
/// </summary>
public interface INotificationHistoryRepository
{
    Task<NotificationHistoryPage> GetDeliveriesAsync(
        NotificationHistoryQuery query, CancellationToken cancellationToken = default);

    Task<NotificationSuppressionPage> GetSuppressionsAsync(
        NotificationHistoryQuery query, CancellationToken cancellationToken = default);

    /// <summary>Per-channel outcomes and the causes behind the ones that did not arrive, from &lt;= CreatedAt &lt; to (UTC).</summary>
    Task<NotificationDeliverySummary> GetSummaryAsync(
        int tenantId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);
}
