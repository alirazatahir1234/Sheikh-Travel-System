namespace SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

public sealed record GuardianOverviewDto(
    int TotalProtectedVehicles,
    int ArmedVehicles,
    int OnlineDevices,
    int OfflineDevices,
    int ActiveSecurityAlerts,
    int CriticalAlerts,
    int TamperEvents24h,
    IReadOnlyList<GuardianVehicleSummaryDto> Vehicles,
    int OpenTheftIncidents = 0);

public sealed record GuardianVehicleSummaryDto(
    int VehicleId,
    int TenantId,
    string VehicleName,
    string PlateNumber,
    string? TrackerImei,
    string? TrackerModel,
    bool IsOnline,
    DateTime? LastSeenAt,
    bool? Ignition,
    decimal? Speed,
    double? Latitude,
    double? Longitude,
    bool IsArmed,
    string ArmMode,
    string ArmingMode,
    int AutoArmDelayMinutes,
    DateTime? AutoArmAt,
    string SecurityStatus,
    int LastRiskScore,
    DateTime? LastEvaluatedAt,
    int ActiveAlertCount,
    string? CompanyName = null);

public sealed record VehicleSecurityProfileDto(
    int Id,
    int TenantId,
    int VehicleId,
    bool IsArmed,
    string ArmMode,
    int? AuthorizedStartHour,
    int? AuthorizedEndHour,
    bool AlertOnUnauthorizedIgnition,
    bool AlertOnUnauthorizedMovement,
    bool AlertOnPowerCut,
    bool AlertOnGeofenceExit,
    bool AlertOnOffline,
    bool AlertOnTamper,
    string CurrentSecurityStatus,
    int LastRiskScore,
    DateTime? LastEvaluatedAt,
    bool ParkingGeofenceEnabled = true,
    int ParkingRadiusMeters = 100,
    double? ArmedLatitude = null,
    double? ArmedLongitude = null,
    DateTime? ArmedAt = null,
    // Automatic arming: picks the parking security behaviour for this vehicle.
    // One of 'Automatic' | 'ManualArmed' | 'ManualDisarmed'.
    string ArmingMode = "ManualDisarmed",
    int AutoArmDelayMinutes = 10,
    DateTime? AutoArmAt = null,
    int? LastAuthorizedDriverId = null,
    DateTime? LastAuthorizedAt = null);

public sealed record UpsertVehicleSecurityProfileDto(
    bool IsArmed,
    string ArmMode,
    int? AuthorizedStartHour,
    int? AuthorizedEndHour,
    bool AlertOnUnauthorizedIgnition,
    bool AlertOnUnauthorizedMovement,
    bool AlertOnPowerCut,
    bool AlertOnGeofenceExit,
    bool AlertOnOffline,
    bool AlertOnTamper,
    bool ParkingGeofenceEnabled = true,
    int ParkingRadiusMeters = 100,
    string ArmingMode = "ManualDisarmed",
    int AutoArmDelayMinutes = 10);

/// <summary>Tenant-wide Guardian AI settings. One row per tenant.</summary>
public sealed record GuardianAiSettingsDto(
    int TenantId,
    bool AutoArmEnabled,
    int DefaultAutoArmDelayMinutes,
    DateTime UpdatedAt,
    string? UpdatedBy);

public sealed record UpsertGuardianAiSettingsRequest(
    bool AutoArmEnabled,
    int DefaultAutoArmDelayMinutes);

/// <summary>Allowed values for VehicleSecurityProfiles.ArmingMode.</summary>
public static class GuardianArmingModes
{
    public const string Automatic = "Automatic";
    public const string ManualArmed = "ManualArmed";
    public const string ManualDisarmed = "ManualDisarmed";

    public static bool IsValid(string? value) =>
        value is Automatic or ManualArmed or ManualDisarmed;

    public static string Normalize(string? value, string fallback = ManualDisarmed)
        => IsValid(value) ? value! : fallback;
}

/// <summary>Who Guardian alerts first for this vehicle. Null OwnerUserId → the tenant's OWNER users.</summary>
public sealed record VehicleSecurityOwnerDto(
    int VehicleId,
    int? OwnerUserId,
    string? OwnerName,
    string? OwnerPhone);

public sealed record SetVehicleSecurityOwnerRequest(
    int? OwnerUserId,
    string? OwnerPhone);

public sealed record GuardianNotificationPreferenceDto(
    int Id,
    int TenantId,
    int? UserId,
    int? VehicleId,
    bool AllowPush,
    bool AllowSms,
    bool AllowWhatsApp,
    bool AllowVoiceCall,
    int? QuietHoursStartHour,
    int? QuietHoursEndHour,
    bool BypassQuietHoursForCritical,
    string PreferredLanguage,
    bool VoiceCallConsentGranted,
    DateTime? VoiceCallConsentAt,
    string? VoiceCallConsentSource);

public sealed record UpsertGuardianNotificationPreferenceRequest(
    int? VehicleId = null,
    bool AllowPush = true,
    bool AllowSms = true,
    bool AllowWhatsApp = true,
    bool AllowVoiceCall = true,
    int? QuietHoursStartHour = null,
    int? QuietHoursEndHour = null,
    bool BypassQuietHoursForCritical = true,
    string PreferredLanguage = "en",
    bool VoiceCallConsentGranted = false,
    string? VoiceCallConsentSource = null);

public sealed record SecurityRuleDto(
    int Id,
    int? TenantId,
    int? VehicleId,
    string RuleKey,
    string Name,
    string EventType,
    string Severity,
    int RiskPoints,
    int CooldownMinutes,
    bool IsEnabled,
    string? ConfigJson = null);

public sealed record UpdateSecurityRuleRequest(
    int RiskPoints,
    int CooldownMinutes,
    bool IsEnabled,
    string? ConfigJson = null);

public sealed record SecurityAlertDto(
    long Id,
    int TenantId,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    long? SecurityEventId,
    int RiskScore,
    string RiskLevel,
    string Title,
    string Message,
    string Status,
    DateTime CreatedAt,
    DateTime? AcknowledgedAt,
    string? AcknowledgedBy,
    DateTime? ResolvedAt,
    string? ResolvedBy,
    int EventCount = 1,
    DateTime? LastEventAt = null,
    string? CompanyName = null);

public sealed record DeviceTamperEventDto(
    long Id,
    int TenantId,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    int? GpsDeviceId,
    string TamperType,
    string Severity,
    string? Details,
    double? Latitude,
    double? Longitude,
    DateTime OccurredAt,
    DateTime? ResolvedAt);

public sealed record EvaluateSecurityEventRequest(
    int VehicleId,
    string EventType,
    double? Latitude = null,
    double? Longitude = null,
    decimal? Speed = null,
    string? Message = null,
    string? MetadataJson = null,
    DateTime? OccurredAtUtc = null);

public sealed record GuardianRiskEvaluationResult(
    long SecurityEventId,
    long? SecurityAlertId,
    int VehicleId,
    string EventType,
    int RiskScore,
    string RiskLevel,
    string SecurityStatus,
    bool AlertCreated,
    string RecommendedAction,
    bool AlertUpdated = false,
    int PreviousRiskScore = 0);

public sealed record GuardianKpisDto(
    int ActiveProtectedVehicles,
    int ArmedVehicles,
    decimal DeviceAvailabilityPercent,
    decimal NotificationSuccessRatePercent,
    decimal AverageAcknowledgeMinutes,
    int TotalAlerts30d,
    int TotalIncidents30d,
    int RecoveredIncidents30d);
