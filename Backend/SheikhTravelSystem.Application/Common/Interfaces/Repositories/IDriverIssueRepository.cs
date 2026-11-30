using SheikhTravelSystem.Application.Features.MaintenanceModule.Triage;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>Driver-side maintenance reports. The driver and company come from the session, never from the request.</summary>
public interface IDriverIssueRepository
{
    /// <summary>
    /// The driver's vehicle with its live tracker facts: <paramref name="vehicleId"/> when it is one of the driver's
    /// vehicles in this company, else their current one; null when they have none.
    /// </summary>
    Task<DriverVehicleLive?> FindDriverVehicleAsync(int tenantId, int driverId, int? vehicleId, DateTime nowUtc, CancellationToken ct = default);
}
