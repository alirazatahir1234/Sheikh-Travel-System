namespace SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

public sealed record DeviceHealthSnapshotDto(
    long Id,
    int TenantId,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    int? GpsDeviceId,
    bool IsOnline,
    bool GpsSignalValid,
    int? SatelliteCount,
    int? GsmSignal,
    bool? ExternalPowerConnected,
    int? BackupBatteryPercent,
    DateTime RecordedAt);

public sealed record RecordDeviceHealthRequest(
    int VehicleId,
    bool IsOnline,
    bool GpsSignalValid,
    int? SatelliteCount = null,
    int? GsmSignal = null,
    bool? ExternalPowerConnected = null,
    int? BackupBatteryPercent = null,
    DateTime? RecordedAtUtc = null);

public sealed record GpsAnomalyCheckRequest(
    int VehicleId,
    double PreviousLatitude,
    double PreviousLongitude,
    DateTime PreviousTimestampUtc,
    double CurrentLatitude,
    double CurrentLongitude,
    DateTime CurrentTimestampUtc,
    bool IsGpsValid = true);

public sealed record GpsAnomalyAssessmentResult(
    int VehicleId,
    bool IsAnomaly,
    string AnomalyType,
    double DistanceKm,
    double ImpliedSpeedKmh,
    int RiskScore,
    string Summary);

public sealed record ImmobilizationCommandDto(
    long Id,
    int TenantId,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    int? GpsDeviceId,
    string CommandType,
    string Status,
    string RequestedBy,
    string? AuthorizedBy,
    string? Reason,
    bool VerifiedStationary,
    decimal? SpeedAtRequest,
    bool? IgnitionAtRequest,
    string? RejectionReason,
    DateTime RequestedAt,
    DateTime? ExecutedAt,
    DateTime? AcknowledgedAt,
    DateTime? ApprovedAt = null,
    string? DeviceResultText = null);

public sealed record RequestImmobilizationDto(
    int VehicleId,
    string CommandType,
    string Reason);

public sealed record UnknownAlarmLogDto(
    long Id,
    int TenantId,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    int? GpsDeviceId,
    string? DeviceImei,
    string? DeviceModel,
    string RawAlarm,
    string? RawEventType,
    int OccurrenceCount,
    DateTime FirstSeenAt,
    DateTime LastSeenAt);
