using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Features.Vehicles.DTOs;

public record VehicleListItemDto(
    int Id, string Name, string RegistrationNumber, string? VehicleCode, string? VIN,
    string? Make, string? Model, int? Year, string? VehicleType,
    int SeatingCapacity, decimal FuelAverage, FuelType FuelType,
    decimal CurrentMileage, DateTime? InsuranceExpiryDate,
    VehicleStatus Status, int? BranchId, DateTime CreatedAt,
    string? DriverName, int? DriverId, string? GpsImei, string? GpsSim, bool? EngineIgnition,
    DateTime? GpsLastSeenAt, bool GpsOnline, bool HasGpsDevice,
    double? LocationLatitude, double? LocationLongitude, DateTime? LocationLastUpdate,
    DateTime? NextServiceDue, decimal? NextDueMileage, string? ServiceAlert,
    string? ImageUrl, int? DepartmentId = null);

/// <summary>Platform Super Admin vehicle row including owning company.</summary>
public record AdminCrossTenantVehicleDto(
    int Id,
    int CompanyId,
    string CompanyName,
    string Name,
    string RegistrationNumber,
    string? Make,
    string? Model,
    string? VehicleType,
    VehicleStatus Status,
    string? DriverName,
    int? DriverId,
    bool GpsOnline,
    bool HasGpsDevice,
    DateTime? GpsLastSeenAt,
    double? LocationLatitude,
    double? LocationLongitude,
    DateTime CreatedAt,
    DateTime? LocationLastUpdate = null,
    decimal? LocationSpeed = null,
    bool? EngineIgnition = null,
    double? Heading = null,
    decimal? BatteryLevel = null,
    int? GsmSignal = null,
    string? Address = null,
    string? AlarmType = null,
    bool IsGpsValid = true,
    string? GpsQualityCode = null);

public record VehicleDto(
    int Id, string Name, string RegistrationNumber, string? VehicleCode, string? VIN,
    string? Make, string? Model, int? Year, string? Color, string? VehicleType,
    int SeatingCapacity, decimal FuelAverage, FuelType FuelType,
    string? EngineNo, string? ChassisNo,
    decimal CurrentMileage, DateTime? InsuranceExpiryDate, int? GpsDeviceId,
    DateTime? PurchaseDate, decimal? PurchasePrice, string? PurchaseCurrencyCode, int? BranchId, int? DepartmentId,
    VehicleStatus Status, bool IsActive, DateTime CreatedAt, DateTime? UpdatedAt,
    // Profile enrichment (joined from driver / GPS / documents)
    string? DriverName = null, int? DriverId = null, string? DriverPhone = null, string? DriverLicenseNumber = null,
    string? GpsImei = null, string? GpsSim = null, bool? EngineIgnition = null,
    DateTime? GpsLastSeenAt = null, bool GpsOnline = false, bool HasGpsDevice = false,
    double? LocationLatitude = null, double? LocationLongitude = null, DateTime? LocationLastUpdate = null,
    decimal? LocationSpeed = null, decimal? TotalDistanceKm = null,
    decimal? BatteryLevel = null, int? GsmSignal = null, string? Address = null,
    string? ImageUrl = null, string? TrackerName = null, string? TrackerModel = null,
    string? TrackerBrand = null, DateTime? TrackerInstallationDate = null,
    DateTime? NextServiceDue = null, decimal? NextDueMileage = null, string? ServiceAlert = null,
    int? CompanyId = null, string? CompanyName = null, decimal? PayloadKg = null);

public record CreateVehicleDto(
    string Name, string RegistrationNumber, string? Model, int? Year,
    int SeatingCapacity, decimal FuelAverage, FuelType FuelType,
    decimal CurrentMileage, DateTime? InsuranceExpiryDate,
    string? VehicleCode = null, string? VIN = null, string? Make = null,
    string? Color = null, string? VehicleType = null,
    string? EngineNo = null, string? ChassisNo = null,
    DateTime? PurchaseDate = null, decimal? PurchasePrice = null, string? PurchaseCurrencyCode = null,
    int? BranchId = null, int? DepartmentId = null, decimal? PayloadKg = null);

public record UpdateVehicleDto(
    string Name, string RegistrationNumber, string? Model, int? Year,
    int SeatingCapacity, decimal FuelAverage, FuelType FuelType,
    decimal CurrentMileage, DateTime? InsuranceExpiryDate, VehicleStatus Status,
    string? VehicleCode = null, string? VIN = null, string? Make = null,
    string? Color = null, string? VehicleType = null,
    string? EngineNo = null, string? ChassisNo = null,
    DateTime? PurchaseDate = null, decimal? PurchasePrice = null, string? PurchaseCurrencyCode = null,
    int? BranchId = null, int? DepartmentId = null,
    /// <summary>Super Admin may move the vehicle to another company (TenantId).</summary>
    int? CompanyId = null,
    /// <summary>How many kg the vehicle can carry. Empty leaves the stored value as it is.</summary>
    decimal? PayloadKg = null);

public record VehicleMaintenanceDto(
    int Id, int VehicleId, string Description, decimal Cost,
    DateTime MaintenanceDate, DateTime? NextDueDate,
    MaintenanceStatus Status, string? ServiceProvider, DateTime CreatedAt);

public record VehicleFuelDto(
    int Id, int VehicleId, int? DriverId, decimal Liters, decimal PricePerLiter,
    decimal TotalCost, decimal OdometerReading, FuelType FuelType,
    DateTime FuelDate, string? Station, DateTime CreatedAt);

public record VehicleFuelSummaryDto(
    IReadOnlyList<VehicleFuelDto> Items, decimal TotalLiters, decimal TotalCost, int TotalCount);

public record VehicleGpsDto(
    int? GpsDeviceId, string? DeviceName, string? UniqueId, bool? IsActive,
    DateTime? LastSeenAt, bool? LastIgnition,
    double? Latitude, double? Longitude, decimal? Speed, DateTime? LastUpdate,
    string? SimNumber = null, string? ModelName = null, string? BrandName = null,
    DateTime? InstallationDate = null, decimal? TotalDistanceKm = null,
    decimal? BatteryLevel = null, int? GsmSignal = null, string? Address = null,
    bool GpsOnline = false, decimal? Heading = null, decimal? FuelLevel = null);

public record ChangeVehicleStatusRequest(VehicleStatus Status, string? Reason);

public record AssignVehicleDriverRequest(int DriverId, int? BookingId, string? AssignmentType);

public record AssignVehicleGpsRequest(int GpsDeviceId);
