namespace SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

// ── Refill Events ───────────────────────────────────────────────────────────

public record FuelRefillEventDto(
    int Id,
    int TenantId,
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    int? DriverId,
    string? DriverName,
    decimal PreviousLevelLiters,
    decimal NewLevelLiters,
    decimal FuelAddedLiters,
    double? Latitude,
    double? Longitude,
    string? LocationAddress,
    string DetectionMethod,
    long? SensorReadingId,
    int? FuelTransactionId,
    string VerificationStatus,
    DateTime EventTime,
    DateTime CreatedAt);

// ── Theft Alerts ────────────────────────────────────────────────────────────

public record FuelTheftAlertDto(
    int Id,
    int TenantId,
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    decimal PreviousLevelLiters,
    decimal CurrentLevelLiters,
    decimal FuelLostLiters,
    double? Latitude,
    double? Longitude,
    bool? IgnitionAtEvent,
    bool? VehicleMoving,
    string Severity,
    string AlertStatus,
    int? GpsAlertEventId,
    DateTime EventTime,
    DateTime? ResolvedAt,
    string? ResolvedBy,
    string? Notes,
    DateTime CreatedAt);

public record ResolveFuelTheftAlertRequest(
    string AlertStatus,  // Resolved or FalsePositive
    string? Notes);

// ── Consumption Records ─────────────────────────────────────────────────────

public record FuelConsumptionRecordDto(
    int Id,
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    int? DriverId,
    string? DriverName,
    int? TripId,
    string PeriodType,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    decimal? StartLevelLiters,
    decimal? EndLevelLiters,
    decimal? FuelConsumedLiters,
    decimal? DistanceKm,
    decimal? KmPerLiter,
    decimal? LitersPer100Km,
    decimal FuelAddedDuringPeriod,
    string CalculationMethod);
