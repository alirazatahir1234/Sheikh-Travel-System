namespace SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

public interface IGpsSimAlertService
{
    Task<SimAlertDeliveryDashboardDto> GetDashboardAsync(int tenantId, DateTime? fromUtc, DateTime? toUtc, CancellationToken ct = default);

    Task<IReadOnlyList<DeviceAlertCapabilityDto>> GetCapabilitiesAsync(int tenantId, CancellationToken ct = default);
    Task<DeviceAlertCapabilityDto> UpsertCapabilityAsync(int tenantId, int? userId, UpdateDeviceAlertCapabilityRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<CustomerAlertContactDto>> GetContactsAsync(int tenantId, int? vehicleId, CancellationToken ct = default);
    Task<int> UpsertContactAsync(int tenantId, UpsertCustomerAlertContactRequest request, CancellationToken ct = default);
    Task<bool> DeleteContactAsync(int tenantId, int contactId, CancellationToken ct = default);

    Task<IReadOnlyList<SimNotificationRuleDto>> GetRulesAsync(int tenantId, int? vehicleId, CancellationToken ct = default);
    Task SaveRulesAsync(int tenantId, int? userId, SaveSimNotificationRulesRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<SimNotificationTemplateDto>> GetTemplatesAsync(int tenantId, string? language, CancellationToken ct = default);
    Task<int> UpsertTemplateAsync(int tenantId, UpsertSimNotificationTemplateRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<SimNotificationLogItemDto>> GetLogsAsync(
        int tenantId, int? vehicleId, string? channel, string? status, int limit = 100, CancellationToken ct = default);

    Task<int> RetryFailedQueueItemsAsync(int tenantId, CancellationToken ct = default);

    Task<TrackerProvisioningResultDto> ProvisionDeviceSimRulesAsync(
        int tenantId, int? userId, int gpsDeviceId, bool sendViaGprs, CancellationToken ct = default);

    /// <summary>Sync via GPRS for every Traccar-linked tracker of the company.</summary>
    Task<TrackerProvisionAllResultDto> ProvisionAllDevicesAsync(int tenantId, int? userId, CancellationToken ct = default);

    /// <summary>
    /// The tracker's text replies to GPRS commands (newest 50, returned oldest first),
    /// optionally only those received at or after <paramref name="sinceUtc"/>.
    /// Throws NotFound when the device is not in <paramref name="tenantId"/>.
    /// </summary>
    Task<IReadOnlyList<TrackerCommandReplyDto>> GetTrackerCommandRepliesAsync(
        int tenantId, int gpsDeviceId, DateTime? sinceUtc, CancellationToken ct = default);

    Task<TestSimAlertResultDto> SendTestSmsAsync(int tenantId, int? userId, TestSimAlertRequest request, CancellationToken ct = default);
    Task<TestSimAlertResultDto> SendTestCallAsync(int tenantId, int? userId, TestSimAlertRequest request, CancellationToken ct = default);

    /// <summary>
    /// Evaluates an inbound GPS event (from <c>GpsAlertWriter</c> or Traccar webhook),
    /// logs to <c>GpsAlerts.DeviceEventLogs</c>, applies per-customer rules &amp; deduplication,
    /// records direct Tracker-SIM autonomous dispatches, and enqueues server SMS / Auto-Call / Push deliveries.
    /// </summary>
    Task<int> ProcessInboundEventAsync(InboundGpsAlertTrigger trigger, CancellationToken ct = default);

    /// <summary>Processes due items in <c>GpsAlerts.NotificationQueue</c> with exponential backoff retry.</summary>
    Task<int> ProcessPendingQueueBatchAsync(int batchSize = 25, CancellationToken ct = default);

    /// <summary>
    /// Phase 2 guardrail: for every Critical event older than <paramref name="escalationAfter"/>
    /// that has no Delivered channel and has not yet been escalated, enqueues a server-voice call
    /// to every subscribed contact (even when the rule's AutoCallMode is Off), stamps
    /// <c>EscalatedAtUtc</c>, and writes an audit entry. Returns the number of events escalated.
    /// </summary>
    Task<int> SweepCriticalEscalationsAsync(
        TimeSpan? escalationAfter = null,
        int batchSize = 50,
        CancellationToken ct = default);
}
