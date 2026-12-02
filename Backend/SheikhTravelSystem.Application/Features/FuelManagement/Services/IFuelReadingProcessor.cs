namespace SheikhTravelSystem.Application.Features.FuelManagement.Services;

/// <summary>
/// Processes raw fuel telemetry from GpsPositions into calibrated FuelReadings.
/// Called by the hosted background service on each cycle.
/// </summary>
public interface IFuelReadingProcessor
{
    /// <summary>
    /// Scan recent GpsPositions with unprocessed fuel data, calibrate, and write to FuelReadings.
    /// Returns the number of readings processed.
    /// </summary>
    Task<int> ProcessPendingFuelReadingsAsync(CancellationToken cancellationToken = default);
}
