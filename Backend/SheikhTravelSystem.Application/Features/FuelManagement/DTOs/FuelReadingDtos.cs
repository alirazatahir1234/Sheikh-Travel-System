namespace SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

/// <summary>Fuel reading as returned by queries (dashboard, history).</summary>
public record FuelReadingDto(
    long Id,
    int VehicleId,
    string? VehicleName,
    decimal RawValue,
    decimal? CalibratedLiters,
    decimal? FuelPercentage,
    double? Latitude,
    double? Longitude,
    bool? IgnitionStatus,
    string ReadingSource,
    DateTime DeviceTimestamp);

/// <summary>Live fuel status per vehicle for the dashboard.</summary>
public record VehicleFuelStatusDto(
    int VehicleId,
    string VehicleName,
    string? VehicleRegistration,
    int? DriverId,
    string? DriverName,
    decimal? CurrentFuelLiters,
    decimal? FuelPercentage,
    decimal TankCapacityLiters,
    decimal? EstimatedRangeKm,
    DateTime? LastFuelUpdate,
    double? Latitude,
    double? Longitude,
    bool? IgnitionStatus,
    string Status);  // Normal, LowFuel, Alert, NoSensor

/// <summary>Dashboard summary cards.</summary>
public record FuelDashboardDto(
    decimal TotalFuelAvailableLiters,
    decimal TodayConsumptionLiters,
    decimal TodayFuelExpensesPkr,
    int RefuelingEventsThisWeek,
    int OpenTheftAlerts,
    decimal? AverageKmPerLiter,
    int VehiclesWithSensors,
    int TotalVehicles);

/// <summary>Calibration point for voltage-to-liters mapping.</summary>
public record CalibrationPoint(decimal Voltage, decimal Liters);
