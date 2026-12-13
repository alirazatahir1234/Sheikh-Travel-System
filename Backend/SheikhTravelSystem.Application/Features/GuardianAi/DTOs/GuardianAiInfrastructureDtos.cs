namespace SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

// ── Track 5.1: Event Bus (RabbitMQ + In-Process Channel Fallback) ──

public sealed record GuardianBusEnvelope(
    string MessageId,
    int TenantId,
    int VehicleId,
    string Kind, // "GpsAlert" | "Movement" | "TelemetryAnomaly" | "BackupHeartbeat"
    string? EventType,
    double Latitude,
    double Longitude,
    decimal Speed,
    string? Message,
    DateTime OccurredAtUtc,
    int Attempt = 0);

public sealed record GuardianEventBusStatusDto(
    string ConfiguredProvider,
    string ActiveProvider,
    bool AsyncDecouplingEnabled,
    bool RabbitMqConfigured,
    bool RabbitMqHealthy,
    string ExchangeName,
    string QueueName,
    int PendingChannelCount,
    long PublishedCount,
    long ProcessedCount,
    long RetriedCount,
    long DeadLetterCount,
    DateTime? LastPublishedAtUtc,
    DateTime? LastProcessedAtUtc,
    string? LastError);

// ── Track 5.2: Statistical Driving & Parking Behavior Baselines ──

public sealed record VehicleBehaviorBaselineDto(
    long Id,
    int TenantId,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    int SampleCount,
    bool IsMature,
    double[] HourlyActivityShare,
    double? UsualParkLatitude,
    double? UsualParkLongitude,
    int UsualParkRadiusMeters,
    double AvgSpeedKmh,
    double StdDevSpeedKmh,
    double MaxObservedSpeedKmh,
    double AvgDailyDistanceKm,
    double StdDevDailyDistanceKm,
    DateTime LastTrainedAt);

public sealed record BehaviorAnomalyEvaluation(
    int VehicleId,
    bool IsAnomaly,
    string AnomalyCode, // "normal" | "learning" | "behavior_unusual_hour" | "behavior_speed_spike" | "behavior_unusual_parking"
    int AnomalyScore,
    string Summary);

public sealed record VehiclePositionSample(
    double Latitude,
    double Longitude,
    decimal SpeedKmh,
    DateTime LocalTimestamp);

// ── Track 5.3: Dual / Backup Anti-Jamming Tracker Support ──

public sealed record VehicleBackupTrackerDto(
    long Id,
    int TenantId,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    string? PrimaryImei,
    DateTime? PrimaryLastSeenAt,
    string BackupImei,
    string? BackupDeviceModel,
    int? BackupGpsDeviceId,
    bool IsActive,
    int FailoverThresholdMinutes,
    string FailoverState, // "Standby" | "FailoverActive" | "JammingSuspected" | "BackupOffline"
    DateTime? LastHeartbeatAt,
    double? LastLatitude,
    double? LastLongitude,
    int? LastBatteryPercent,
    int? LastGsmSignal,
    DateTime UpdatedAt);

public sealed record UpsertBackupTrackerRequest(
    string BackupImei,
    string? BackupDeviceModel = null,
    int? BackupGpsDeviceId = null,
    bool IsActive = true,
    int FailoverThresholdMinutes = 5);

public sealed record BackupTrackerHeartbeatRequest(
    string? BackupImei,
    double Latitude,
    double Longitude,
    decimal SpeedKmh = 0,
    int? BatteryPercent = null,
    int? GsmSignal = null,
    DateTime? OccurredAtUtc = null);

public sealed record BackupTrackerHeartbeatResult(
    int VehicleId,
    string FailoverState,
    bool JammingSuspected,
    bool FailoverTriggered,
    long? SecurityAlertId,
    string Summary);

public sealed record TrackerFailoverLogDto(
    long Id,
    int TenantId,
    int VehicleId,
    string VehicleName,
    string PlateNumber,
    string? PrimaryImei,
    string BackupImei,
    string EventType,
    string Details,
    double? BackupLatitude,
    double? BackupLongitude,
    DateTime OccurredAt);
