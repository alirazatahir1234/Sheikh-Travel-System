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
    /// Clears every authorized SOS and CENTER number on the trackers linked to
    /// <paramref name="vehicleId"/> in <paramref name="oldTenantId"/>, and marks the
    /// vehicle's <c>CustomerAlertContacts</c> rows as not synced. Used on vehicle
    /// tenant/company transfer so the old owner's numbers stop receiving firmware
    /// SMS from the new owner's vehicle. Traccar dispatch failures do not throw —
    /// the audit event records which commands went out and which did not.
    /// </summary>
    Task<TrackerAuthorizedNumbersClearResultDto> ClearDeviceAuthorizedNumbersAsync(
        int oldTenantId, int vehicleId, int? userId, CancellationToken ct = default);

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
}
