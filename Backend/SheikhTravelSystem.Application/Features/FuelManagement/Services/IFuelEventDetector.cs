namespace SheikhTravelSystem.Application.Features.FuelManagement.Services;

/// <summary>
/// Scans FuelReadings for refueling events and theft/anomaly drops.
/// Called by the hosted background service on each cycle.
/// </summary>
public interface IFuelEventDetector
{
    /// <summary>
    /// Scan unprocessed FuelReadings, detect refill jumps and theft drops,
    /// and write events to FuelRefillEvents / FuelTheftAlerts.
    /// Returns (refillsDetected, theftAlertsRaised).
    /// </summary>
    Task<(int Refills, int TheftAlerts)> DetectEventsAsync(CancellationToken cancellationToken = default);
}
