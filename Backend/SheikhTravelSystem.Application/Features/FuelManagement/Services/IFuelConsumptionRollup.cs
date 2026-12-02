namespace SheikhTravelSystem.Application.Features.FuelManagement.Services;

/// <summary>
/// Aggregates daily fuel consumption from sensor readings and trip data.
/// Called nightly by the hosted background service.
/// </summary>
public interface IFuelConsumptionRollup
{
    /// <summary>
    /// Compute daily consumption records for the given date (or yesterday if null).
    /// Returns the number of records created.
    /// </summary>
    Task<int> RollupDailyConsumptionAsync(DateTime? targetDate = null, CancellationToken cancellationToken = default);
}
