using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

// ── Requests ────────────────────────────────────────────────────────────────

public record RegisterFuelSensorRequest(
    int VehicleId,
    FuelSensorType SensorType,
    string? SensorModel,
    decimal TankCapacityLiters,
    string? CalibrationJson,
    decimal? MinVoltage,
    decimal? MaxVoltage,
    DateTime? InstalledAt);

public record UpdateFuelSensorRequest(
    FuelSensorType? SensorType,
    string? SensorModel,
    decimal? TankCapacityLiters,
    string? CalibrationJson,
    decimal? MinVoltage,
    decimal? MaxVoltage,
    bool? IsActive,
    DateTime? InstalledAt);

// ── Responses ───────────────────────────────────────────────────────────────

public record FuelSensorDto(
    int Id,
    int TenantId,
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    string SensorType,
    string? SensorModel,
    decimal TankCapacityLiters,
    string? CalibrationJson,
    decimal? MinVoltage,
    decimal? MaxVoltage,
    bool IsActive,
    DateTime? InstalledAt,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    decimal? LatestFuelLiters,
    decimal? LatestFuelPercentage,
    DateTime? LatestReadingAt);

// ── DB row mapping ──────────────────────────────────────────────────────────

public record FuelSensorRow(
    int Id,
    int TenantId,
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    string SensorType,
    string? SensorModel,
    decimal TankCapacityLiters,
    string? CalibrationJson,
    decimal? MinVoltage,
    decimal? MaxVoltage,
    bool IsActive,
    DateTime? InstalledAt,
    DateTime CreatedAt,
    DateTime? UpdatedAt);
