namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>
/// Reads and writes per-tenant notification preferences. Driven by the ERP settings grid,
/// read by the dispatch engine on every outbound notification.
///
/// Unknown event codes resolve to <see cref="ResolvedNotificationPreference.SystemDefault"/>
/// so a brand-new event type the admin never configured keeps firing on all channels.
/// </summary>
public interface INotificationPreferencesRepository
{
    /// <summary>
    /// All preference rows this tenant has customised. May be empty for untouched tenants —
    /// the ERP grid then shows defaults everywhere. Tenant-scoped.
    /// </summary>
    Task<IReadOnlyList<NotificationPreferenceDto>> ListAsync(
        int tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves the effective preference for one event. Falls back to the system default
    /// when the row is missing. Used by the dispatch engine — never returns null.
    /// </summary>
    Task<ResolvedNotificationPreference> ResolveAsync(
        int tenantId, string eventCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Insert or update one row. Validates quiet-hour range (0-23) and that the ranges are
    /// both set or both null. Writes an UpdatedAt/UpdatedBy stamp for audit.
    /// </summary>
    Task<NotificationPreferenceDto> UpsertAsync(
        int tenantId,
        string eventCode,
        UpsertNotificationPreferenceRequest request,
        string actor,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a preference row, reverting the event to system default. Idempotent.
    /// </summary>
    Task DeleteAsync(
        int tenantId,
        string eventCode,
        string actor,
        CancellationToken cancellationToken = default);
}
