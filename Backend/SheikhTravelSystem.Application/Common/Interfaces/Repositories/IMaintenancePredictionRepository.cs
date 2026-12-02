using SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>
/// Facts for the rule-based predictions and the vehicle health screen. Every method is scoped to
/// <paramref name="tenantId"/> and returns nothing for another company's vehicle.
/// </summary>
public interface IMaintenancePredictionRepository
{
    /// <summary>All fleet vehicles (or one), with 30 days of signals and driving, service history and due tasks.</summary>
    Task<PredictionFactsBundle> LoadFactsAsync(int tenantId, int? vehicleId, DateTime nowUtc, CancellationToken ct = default);

    /// <summary>Null when the vehicle is not this company's.</summary>
    Task<VehicleHealthData?> LoadVehicleHealthAsync(int tenantId, int vehicleId, DateTime nowUtc, CancellationToken ct = default);

    /// <summary>False when the vehicle is not this company's.</summary>
    Task<bool> SaveFeedbackAsync(int tenantId, PredictionFeedbackDto feedback, int? userId, CancellationToken ct = default);

    /// <summary>False when the vehicle is not this company's.</summary>
    Task<bool> SaveProfileAsync(int tenantId, int vehicleId, VehicleProfileDto profile, int? userId, CancellationToken ct = default);
}

public sealed record PredictionFactsBundle(
    string CurrencyCode,
    IReadOnlyList<VehiclePredictionFacts> Vehicles,
    CompanyCostFacts Costs,
    IReadOnlyList<SignalCoverageDto> Coverage);
