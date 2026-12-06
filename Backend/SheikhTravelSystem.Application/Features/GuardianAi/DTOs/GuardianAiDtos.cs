namespace SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

public sealed record GuardianOverviewDto(
    int TotalProtectedVehicles,
    int ArmedVehicles,
    int OnlineDevices,
    int OfflineDevices,
    int ActiveSecurityAlerts,
    int CriticalAlerts,
    int TamperEvents24h,
    IReadOnlyList<GuardianVehicleSummaryDto> Vehicles);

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
    string SecurityStatus,
    int LastRiskScore,
    DateTime? LastEvaluatedAt,
    int ActiveAlertCount);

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
    DateTime? LastEvaluatedAt);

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
    bool AlertOnTamper);

/// <summary>Who Guardian alerts first for this vehicle. Null OwnerUserId → the tenant's OWNER users.</summary>
public sealed record VehicleSecurityOwnerDto(
    int VehicleId,
    int? OwnerUserId,
    string? OwnerName,
    string? OwnerPhone);

public sealed record SetVehicleSecurityOwnerRequest(
    int? OwnerUserId,
    string? OwnerPhone);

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
    bool IsEnabled);

public sealed record UpdateSecurityRuleRequest(
    int RiskPoints,
    int CooldownMinutes,
    bool IsEnabled);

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
    string? ResolvedBy);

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
    string RecommendedAction);

public sealed record GuardianKpisDto(
    int ActiveProtectedVehicles,
    int ArmedVehicles,
    decimal DeviceAvailabilityPercent,
    decimal NotificationSuccessRatePercent,
    decimal AverageAcknowledgeMinutes,
    int TotalAlerts30d,
    int TotalIncidents30d,
    int RecoveredIncidents30d);
