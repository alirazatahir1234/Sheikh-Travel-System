namespace SheikhTravelSystem.Application.Features.GpsTracking.DTOs;

public record PositionDto(
    long Id,
    int VehicleId,
    int? DriverId,
    int? BookingId,
    int? GpsDeviceId,
    double Latitude,
    double Longitude,
    decimal Speed,
    double? Heading,
    double? Altitude,
    bool? Ignition,
    DateTime Timestamp,
    decimal? FuelLevel = null,
    decimal? BatteryLevel = null,
    int? GsmSignal = null,
    decimal? TotalDistanceKm = null,
    string? Address = null,
    string? AlarmType = null,
    string? DriverPhone = null,
    decimal? Temperature = null,
    decimal? FuelConsumptionRateLph = null,
    decimal? ObdFuelUsedLiters = null,
    decimal? ObdOdometerKm = null,
    bool IsGpsValid = true,
    string? GpsQualityCode = null);

public record IngestPositionDto(
    int VehicleId,
    int? DriverId,
    int? BookingId,
    int? GpsDeviceId,
    double Latitude,
    double Longitude,
    decimal Speed,
    double? Heading = null,
    double? Altitude = null,
    bool? Ignition = null,
    decimal? FuelLevel = null,
    decimal? BatteryLevel = null,
    int? GsmSignal = null,
    decimal? TotalDistanceKm = null,
    string? Address = null,
    string? AlarmType = null,
    decimal? Temperature = null,
    decimal? FuelConsumptionRateLph = null,
    decimal? ObdFuelUsedLiters = null,
    decimal? ObdOdometerKm = null);

public record GpsDeviceDto(
    int Id,
    int? VehicleId,
    string? VehicleName,
    string? PlateNumber,
    string? DriverName,
    string UniqueId,
    string Name,
    string? Protocol,
    bool SupportsEngineCutoff,
    bool SupportsRelay,
    bool? LastIgnition,
    DateTime? LastSeenAt,
    bool IsActive,
    bool IsOnline,
    decimal? LastSpeed,
    decimal? LastBatteryLevel,
    int? LastRssi,
    int? TraccarDeviceId = null,
    bool IsTraccarLinked = false,
    bool IsValidImei = false,
    string? Model = null,
    string? SimNumber = null,
    /// <summary>Tracker SIM / Traccar phone used for SMS commands when present.</summary>
    string? Phone = null,
    string? Vendor = null,
    string? SerialNumber = null,
    DateTime? InstallationDate = null,
    string? InstalledBy = null,
    string? InstallationNotes = null,
    string? RelayOutput = null,
    string? TrackerAnnualPlanCode = null,
    string? TrackerAnnualPlanDisplayName = null,
    decimal? TrackerAnnualAmountPkr = null,
    DateTime? TrackerSubscriptionEndUtc = null);

public record CreateGpsDeviceDto(
    int? VehicleId,
    string UniqueId,
    string Name,
    string? Protocol,
    bool SupportsEngineCutoff,
    string? Model = null,
    string? SimNumber = null,
    string? Vendor = null,
    string? SerialNumber = null,
    DateTime? InstallationDate = null,
    string? InstalledBy = null,
    string? InstallationNotes = null,
    string? RelayOutput = null);

public record UpdateGpsDeviceDto(
    int? VehicleId,
    string Name,
    string? Protocol,
    bool SupportsEngineCutoff,
    bool IsActive,
    string? SimNumber = null,
    string? SerialNumber = null,
    DateTime? InstallationDate = null,
    string? InstalledBy = null,
    string? InstallationNotes = null,
    string? RelayOutput = null);

public record GeofenceDto(
    int Id,
    string Name,
    string AreaType,
    double CenterLat,
    double CenterLng,
    double RadiusMeters,
    string? GeoJson,
    bool IsActive,
    string? Color = null,
    string? Category = null,
    string? Description = null,
    int AssignedVehicleCount = 0,
    bool AlertOnEnter = false,
    bool AlertOnExit = false,
    // Coverage the mobile app could not see before (zones set up in the web workspace).
    bool AppliesToAll = false,
    int BranchCount = 0,
    int DepartmentCount = 0,
    int DriverCount = 0,
    int? CorridorWidthMeters = null);

public record CreateGeofenceDto(
    string Name,
    string AreaType = "circle",
    double CenterLat = 0,
    double CenterLng = 0,
    double RadiusMeters = 0,
    string? GeoJson = null,
    string? Color = "#0f766e",
    string? Category = null,
    string? Description = null,
    bool IsActive = true,
    bool? AlertOnEnter = null,
    bool? AlertOnExit = null,
    int[]? VehicleIds = null);

public record UpdateGeofenceDto(
    string Name,
    string AreaType,
    double CenterLat,
    double CenterLng,
    double RadiusMeters,
    string? GeoJson,
    bool IsActive,
    string? Color = "#0f766e",
    string? Category = null,
    string? Description = null,
    bool? AlertOnEnter = null,
    bool? AlertOnExit = null,
    int[]? VehicleIds = null);

public record GeofenceAssignmentDto(
    int Id,
    int GeofenceId,
    int? VehicleId,
    string? VehicleName,
    string? RegistrationNumber,
    int? BranchId,
    string? BranchName,
    int? DepartmentId,
    string? DepartmentName);

/// <summary>Server-evaluated inside/outside state (all zone shapes) with position freshness.</summary>
public record GeofenceVehicleStateDto(
    int GeofenceId,
    int VehicleId,
    string? VehicleName,
    string? RegistrationNumber,
    bool IsInside,
    DateTime SinceUtc,
    DateTime LastEvaluatedUtc,
    DateTime? LastPositionUtc);

public record UpsertGeofenceAssignmentsDto(
    int[]? VehicleIds = null,
    int? BranchId = null,
    int? DepartmentId = null,
    bool ReplaceVehicles = false);

public record GeofenceStatsDto(
    int Total,
    int Active,
    int VehiclesInside,
    int TodayEntries,
    int TodayExits,
    int UnackedBreaches);

public record GpsAlertRuleDto(
    int Id,
    int? VehicleId,
    string? VehicleName,
    decimal? SpeedLimitKmh,
    int? GeofenceId,
    string? GeofenceName,
    bool AlertOnEnter,
    bool AlertOnExit,
    bool IsActive);

public record CreateGpsAlertRuleDto(
    int? VehicleId,
    decimal? SpeedLimitKmh,
    int? GeofenceId,
    bool AlertOnEnter,
    bool AlertOnExit);

public class GpsAlertEventDto
{
    public int Id { get; set; }
    /// <summary>Set on platform cross-tenant alert listings (Super Admin).</summary>
    public int? TenantId { get; set; }
    public string? TenantName { get; set; }
    public int? RuleId { get; set; }
    public int VehicleId { get; set; }
    public string? VehicleName { get; set; }
    public string? RegistrationNumber { get; set; }
    public string EventType { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public decimal Speed { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public bool IsAcknowledged { get; set; }
    public string Severity { get; set; } = "medium";
    public string Status { get; set; } = "active";
    public int? GeofenceId { get; set; }
    public string? GeofenceName { get; set; }
    public int? DriverId { get; set; }
    public string? DriverName { get; set; }
    public DateTime? ReadAt { get; set; }
    public string? ReadBy { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
    public string? AcknowledgedBy { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedBy { get; set; }
    public string? ResolutionNotes { get; set; }
    public DateTime? ArchivedAt { get; set; }
    public string? ArchivedBy { get; set; }
    public int? AssignedToUserId { get; set; }
    public string? AssignedToName { get; set; }
    public DateTime? AssignedAt { get; set; }
    public string? AssignedBy { get; set; }
    public bool CanAcknowledge { get; set; }
    public bool CanResolve { get; set; }
    public bool CanArchive { get; set; }
    public bool CanDelete { get; set; }
    public bool CanAssign { get; set; }
}

public record GpsAlertStatsDto(
    int Total,
    int Today,
    int Unread,
    int Active,
    int Resolved,
    int Critical,
    int Archived,
    int Warning = 0,
    int Info = 0,
    int Unacknowledged = 0);

public record ResolveGpsAlertDto(string? ResolutionNotes);
public record ArchiveGpsAlertDto(string? ArchiveReason);
public record AssignGpsAlertDto(int? AssignedToUserId, string? AssignedToName);
public record BulkGpsAlertIdsDto(IReadOnlyList<int> Ids);
public record BulkAssignGpsAlertsDto(IReadOnlyList<int> Ids, int? AssignedToUserId, string? AssignedToName);

public record AlertSettingDto(
    string AlertType,
    bool InAppEnabled,
    bool EmailEnabled,
    bool PushEnabled,
    bool SmsEnabled);

public record UpdateAlertSettingsDto(List<AlertSettingDto> Settings);

/// <summary>Known GPS alert types shown in the notification settings matrix.</summary>
public static class AlertTypeCatalog
{
    public static readonly IReadOnlyList<string> Types =
    [
        "sos", "power_cut", "overspeed", "road_speed_exceeded", "harsh_braking", "geofence_enter", "geofence_exit",
        "offline", "online", "ignition_on", "ignition_off", "low_battery",
        "gps_lost", "gps_unreliable", "low_fuel", "fuel_station_stop", "fuel_fraud",
        "geofence_dwell", "geofence_overspeed", "geofence_idle", "geofence_not_arrived", "geofence_after_hours_exit"
    ];
}

public record GpsTripDto(
    int VehicleId,
    string? VehicleName,
    int? GpsDeviceId,
    DateTime StartTime,
    DateTime EndTime,
    double DistanceKm,
    decimal AvgSpeedKmh,
    decimal MaxSpeedKmh,
    int DurationMinutes,
    string? DeviceName = null,
    string? StartAddress = null,
    string? EndAddress = null,
    string? DriverName = null,
    decimal? FuelLiters = null,
    string? PlateNumber = null,
    string? TripKey = null,
    string? Status = null,
    double? StartLatitude = null,
    double? StartLongitude = null,
    double? EndLatitude = null,
    double? EndLongitude = null);

public record GpsDeviceCommandDto(
    int Id,
    int GpsDeviceId,
    string? DeviceName,
    string CommandType,
    string Status,
    string? RequestedBy,
    DateTime RequestedAt,
    DateTime? CompletedAt,
    int RetryCount = 0,
    int MaxRetries = 3,
    string? ErrorMessage = null,
    DateTime? NextRetryAt = null,
    string? Reason = null);

public record GpsCommandResponseDto(
    int Id,
    string Source,
    string? ResponseCode,
    string? ResponseText,
    DateTime ReceivedAt);

public record GpsDeviceCommandDetailDto(
    GpsDeviceCommandDto Command,
    string? AttributesJson,
    List<GpsCommandResponseDto> Responses);

public record SupportedCommandDto(
    string Type,
    string Label,
    bool Available,
    string? Reason);

public record CompleteDeviceCommandDto(
    string UniqueId,
    string Status,
    string? ResponseText = null,
    string? ErrorMessage = null);

public record ApproveDeviceCommandDto(bool Approve, string? Note = null);

public record SendDeviceCommandDto(
    int GpsDeviceId,
    string CommandType,
    string? Reason = null,
    Dictionary<string, object>? Attributes = null,
    string? Note = null,
    // Source: console · bulk · vehicle · alert · automation (Command Center).
    string? Source = null,
    Guid? BatchId = null);

public record GpsEtaDto(
    int BookingId,
    int VehicleId,
    string? VehicleName,
    double DistanceKm,
    int? EtaMinutes,
    double DriverLatitude,
    double DriverLongitude,
    double PickupLatitude,
    double PickupLongitude,
    double? TargetLatitude = null,
    double? TargetLongitude = null,
    string? EtaSource = null,
    int? StaticDurationSeconds = null,
    int? TrafficDelayMinutes = null,
    string? TrafficLevel = null,
    string? RegionCode = null);

/// <summary>
/// Live-map fleet roster under GPS.View — avoids depending on Vehicle.View / VehiclesController.
/// Includes never-seen and offline vehicles so the grid matches fleet-status KPI totals.
/// </summary>
public record GpsLiveFleetVehicleDto(
    int VehicleId,
    string VehicleName,
    string RegistrationNumber,
    string? VehicleType,
    int VehicleStatus,
    int? DriverId,
    string? DriverName,
    string? DriverPhone,
    bool HasGpsDevice,
    double? Latitude,
    double? Longitude,
    DateTime? LastUpdated,
    decimal Speed,
    bool? Ignition,
    double? Heading,
    decimal? FuelLevel,
    decimal? BatteryLevel,
    int? GsmSignal,
    decimal? TotalDistanceKm,
    string? Address,
    string? AlarmType,
    decimal? Temperature,
    decimal? FuelConsumptionRateLph,
    decimal? ObdFuelUsedLiters,
    decimal? ObdOdometerKm,
    int? BookingId,
    string? Imei,
    string? TrackerName,
    string? RelayOutput,
    bool IsGpsValid = true,
    string? GpsQualityCode = null,
    /// <summary>Primary VehicleImage document FileUrl (resolved to a read URL by the query handler).</summary>
    string? ImageUrl = null);
