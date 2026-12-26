namespace SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

public sealed record SimAlertDeliveryDashboardDto(
    int TotalSmsSent,
    int TrackerSimSmsCount,
    int ServerSmsCount,
    int SmsDelivered,
    int SmsFailed,
    int SmsPending,
    int TotalCalls,
    int CallsAnswered,
    int CallsUnanswered,
    int CallsFailed,
    int TotalFleetDevices,
    int OnlineDeviceSims,
    int OfflineDeviceSims,
    int SyncedSimDevices,
    int PendingFirmwareVerificationDevices,
    IReadOnlyList<DeviceSimStatusItemDto> DeviceSimStatuses,
    // GPRS commands Sync via GPRS sent to trackers (SOS,A / ACCALM / …) and the ones Traccar refused.
    int TrackerCommandsSent,
    int TrackerCommandsFailed);

public sealed record DeviceSimStatusItemDto(
    int GpsDeviceId,
    int? VehicleId,
    string? VehicleName,
    string? PlateNumber,
    string DeviceName,
    string UniqueId,
    string? CatalogKey,
    string BrandName,
    string ModelName,
    string? SimNumber,
    string? SimOperator,
    bool IsOnline,
    bool IsTraccarLinked,
    DateTime? LastSeenAt,
    bool SupportsDirectTrackerSms,
    bool SupportsDirectTrackerVoiceCall,
    string FirmwareVerificationStatus,
    int SyncedContactsCount,
    // False when no capability row matches the tracker's model: Sync via GPRS then compiles nothing.
    bool HasCapabilityProfile);

public sealed record DeviceAlertCapabilityDto(
    int Id,
    int? TenantId,
    int? GpsDeviceId,
    string CatalogKey,
    string BrandName,
    string ModelName,
    string CommandProtocolFamily,
    bool SupportsDirectTrackerSms,
    bool SupportsDirectTrackerVoiceCall,
    bool SupportsPerEventSmsToggle,
    bool SupportsDeviceSideGeofence,
    int MaxAuthorizedNumbers,
    string FirmwareVerificationStatus,
    IReadOnlyList<string> SupportedEvents,
    string? Notes,
    DateTime UpdatedAt);

public sealed record UpdateDeviceAlertCapabilityRequest(
    string CatalogKey,
    int? GpsDeviceId,
    bool SupportsDirectTrackerSms,
    bool SupportsDirectTrackerVoiceCall,
    bool SupportsPerEventSmsToggle,
    bool SupportsDeviceSideGeofence,
    int MaxAuthorizedNumbers,
    string FirmwareVerificationStatus,
    string? Notes);

public sealed record CustomerAlertContactDto(
    int Id,
    int? VehicleId,
    string? VehicleName,
    string? PlateNumber,
    int? GpsDeviceId,
    string ContactName,
    string PhoneNumber,
    string MobileOperator,
    int SlotIndex,
    string PreferredLanguage,
    bool ReceiveDirectTrackerSms,
    bool ReceiveServerSmsFallback,
    bool ReceiveAutoVoiceCall,
    bool ReceivePush,
    IReadOnlyList<string>? SubscribedEvents,
    bool IsActive,
    bool IsSyncedToTracker,
    DateTime? LastSyncedAt,
    // Trackers this contact was pushed to (SOS,A sent) out of the trackers its scope covers.
    int SyncedTrackerCount,
    int TargetTrackerCount);

public sealed record UpsertCustomerAlertContactRequest(
    int? Id,
    int? VehicleId,
    int? GpsDeviceId,
    string ContactName,
    string PhoneNumber,
    string? MobileOperator,
    int SlotIndex,
    string PreferredLanguage,
    bool ReceiveDirectTrackerSms,
    bool ReceiveServerSmsFallback,
    bool ReceiveAutoVoiceCall,
    bool ReceivePush,
    IReadOnlyList<string>? SubscribedEvents,
    bool IsActive);

public sealed record SimNotificationRuleDto(
    int Id,
    int? VehicleId,
    string EventType,
    string EventLabel,
    string EventSummary,
    string Priority,
    bool IsEnabled,
    bool TrackerSimSmsEnabled,
    bool ServerSmsFallbackEnabled,
    string AutoCallMode,
    bool PushEnabled,
    string GeofenceEvaluationMode,
    int CooldownSeconds,
    int? SpeedThresholdKmh,
    string Language,
    bool SupportsAutoCall);

public sealed record SaveSimNotificationRulesRequest(
    int? VehicleId,
    IReadOnlyList<SaveSimNotificationRuleItem> Rules);

public sealed record SaveSimNotificationRuleItem(
    string EventType,
    string Priority,
    bool IsEnabled,
    bool TrackerSimSmsEnabled,
    bool ServerSmsFallbackEnabled,
    string AutoCallMode,
    bool PushEnabled,
    string GeofenceEvaluationMode,
    int CooldownSeconds,
    int? SpeedThresholdKmh,
    string Language);

public sealed record SimNotificationTemplateDto(
    int Id,
    int? TenantId,
    string EventType,
    string EventLabel,
    string Language,
    string Channel,
    string TitleTemplate,
    string BodyTemplate,
    bool IsCustomTenantOverride,
    DateTime UpdatedAt);

public sealed record UpsertSimNotificationTemplateRequest(
    string EventType,
    string Language,
    string Channel,
    string TitleTemplate,
    string BodyTemplate);

public sealed record SimNotificationLogItemDto(
    long Id,
    int? VehicleId,
    string? VehicleName,
    string? PlateNumber,
    string? RecipientName,
    string RecipientPhone,
    string EventType,
    string DeliveryChannel,
    string SenderSource,
    string? TrackerSimNumber,
    string Status,
    int AttemptNumber,
    string? ProviderName,
    string? ProviderReference,
    string? FailureReason,
    string? RenderedMessage,
    bool IsTest,
    DateTime SentAtUtc,
    DateTime? ConfirmedAtUtc);

public sealed record TrackerProvisioningResultDto(
    int GpsDeviceId,
    string DeviceName,
    string? SimNumber,
    string FirmwareVerificationStatus,
    bool TraccarConnected,
    int CommandsCompiled,
    int CommandsSentViaGprs,
    IReadOnlyList<TrackerProvisionCommandOutcomeDto> Commands,
    string JimiTechnicalInquiryEmail,
    // UTC instant just before the first command left the server. The ERP asks for
    // device replies received since then (GET devices/{id}/command-replies?sinceUtc=).
    DateTime DispatchedAtUtc,
    // Why fewer commands went out than expected, which contacts moved/dropped, call not supported, …
    IReadOnlyList<string> Warnings);

public sealed record TrackerProvisionAllResultDto(
    int DevicesAttempted,
    int DevicesSynced,
    int CommandsSentViaGprs,
    IReadOnlyList<TrackerProvisioningResultDto> Results,
    // Trackers not sent to (not linked to Traccar), with the reason.
    IReadOnlyList<string> Skipped);

public sealed record TrackerAuthorizedNumbersClearResultDto(
    int VehicleId,
    int DevicesAttempted,
    int DevicesClearedViaGprs,
    int ContactsMarkedUnsynced,
    IReadOnlyList<TrackerAuthorizedNumbersClearOutcomeDto> Devices);

public sealed record TrackerAuthorizedNumbersClearOutcomeDto(
    int GpsDeviceId,
    string DeviceName,
    bool TraccarConnected,
    bool SosClearSent,
    bool CenterClearSent,
    string? Error);

public sealed record TrackerProvisionCommandOutcomeDto(
    string Purpose,
    string EventType,
    string Payload,
    string Description,
    bool SentViaGprs,
    string StatusNote);

/// <summary>
/// One text reply the tracker sent back for a GPRS command ("OK!", "invalid command!",
/// "OK! SOS1:… SOS2:…"). Traccar reports it as a <c>commandResult</c> event; the sync
/// stores it in <c>dbo.GpsAlertEvents</c> as EventType <c>command_result</c>.
/// Outcome is <see cref="TrackerCommandReplyClassifier"/>'s reading of the text:
/// Accepted | Rejected | Info.
/// </summary>
public sealed record TrackerCommandReplyDto(
    int Id,
    string ReplyText,
    string Outcome,
    DateTime ReceivedAtUtc);

public sealed record TestSimAlertRequest(
    int? VehicleId,
    int? GpsDeviceId,
    string PhoneNumber,
    string EventType,
    string Language,
    string Mode); // TrackerSim | ServerSms | ServerVoiceCall

public sealed record TestSimAlertResultDto(
    bool Success,
    string Mode,
    string Status,
    string RenderedMessage,
    string? TrackerCommandPayload,
    string? ProviderDetails);

public sealed record TraccarWebhookPayloadDto(
    TraccarWebhookEventNode? Event,
    TraccarWebhookDeviceNode? Device,
    TraccarWebhookPositionNode? Position);

public sealed record TraccarWebhookEventNode(
    long? Id,
    string? Type,
    DateTime? EventTime,
    int? DeviceId,
    int? GeofenceId,
    Dictionary<string, object?>? Attributes);

public sealed record TraccarWebhookDeviceNode(
    int? Id,
    string? Name,
    string? UniqueId,
    string? Phone,
    string? Model,
    string? Status);

public sealed record TraccarWebhookPositionNode(
    double? Latitude,
    double? Longitude,
    double? Speed,
    string? Address,
    DateTime? FixTime);

public sealed record InboundGpsAlertTrigger(
    int TenantId,
    int VehicleId,
    int? GpsDeviceId,
    int? AlertEventId,
    string RawEventType,
    string? RawAlarmAttribute,
    double Latitude,
    double Longitude,
    decimal SpeedKmh,
    string? LocationText,
    string? GeofenceName,
    DateTime TimestampUtc,
    string SourceType);
