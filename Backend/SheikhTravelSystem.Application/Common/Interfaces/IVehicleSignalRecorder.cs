using SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>
/// Keeps the maintenance signals of tracker positions as one row per vehicle, day and signal (min / max / last value,
/// fault codes seen). The company comes from the vehicle row, never from the caller.
/// </summary>
public interface IVehicleSignalRecorder
{
    Task RecordAsync(int vehicleId, IReadOnlyList<SignalReading> readings, DateTime atUtc, CancellationToken ct = default);
}
