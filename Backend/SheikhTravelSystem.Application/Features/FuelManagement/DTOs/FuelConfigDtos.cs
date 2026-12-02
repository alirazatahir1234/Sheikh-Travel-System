namespace SheikhTravelSystem.Application.Features.FuelManagement.DTOs;

public record FuelConfigDto(
    int Id,
    int TenantId,
    decimal RefillThresholdLiters,
    int RefillStabilitySeconds,
    decimal TheftDropThresholdLiters,
    bool TheftIgnitionOffOnly,
    decimal SensorNoiseToleranceLiters,
    int ReadingRetentionDays,
    int SmoothingWindowSize,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public record UpdateFuelConfigRequest(
    decimal? RefillThresholdLiters,
    int? RefillStabilitySeconds,
    decimal? TheftDropThresholdLiters,
    bool? TheftIgnitionOffOnly,
    decimal? SensorNoiseToleranceLiters,
    int? ReadingRetentionDays,
    int? SmoothingWindowSize);
