namespace SheikhTravelSystem.Application.Features.GpsTracking.Traccar;

public interface ITraccarClient
{
    Task<TraccarServer?> GetServerAsync(CancellationToken ct = default);

    Task<IReadOnlyList<TraccarDevice>> GetDevicesAsync(CancellationToken ct = default);
    Task<TraccarDevice?> GetDeviceByIdAsync(int deviceId, CancellationToken ct = default);
    Task<TraccarDevice?> GetDeviceByUniqueIdAsync(string uniqueId, CancellationToken ct = default);

    Task<TraccarClientResult<TraccarDevice>> CreateDeviceAsync(TraccarDevicePayload payload, CancellationToken ct = default);
    Task<TraccarClientResult<TraccarDevice>> UpdateDeviceAsync(TraccarUpdateDevicePayload payload, CancellationToken ct = default);
    Task<bool> DeleteDeviceAsync(int deviceId, CancellationToken ct = default);

    /// <summary>Legacy narrow create — prefer <see cref="CreateDeviceAsync"/> with full payload.</summary>
    Task<TraccarDevice?> CreateDeviceAsync(string name, string uniqueId, string? category = null, CancellationToken ct = default);

    /// <summary>Legacy narrow update — prefer <see cref="UpdateDeviceAsync"/> with full payload.</summary>
    Task<bool> UpdateDeviceAsync(int deviceId, string name, string uniqueId, bool disabled, CancellationToken ct = default);

    Task<IReadOnlyList<TraccarPosition>> GetLivePositionsAsync(CancellationToken ct = default);
    /// <summary>Latest position(s) for one device — prefer this over <see cref="GetLivePositionsAsync"/> on hot paths.</summary>
    Task<TraccarPosition?> GetLatestPositionByDeviceAsync(int deviceId, CancellationToken ct = default);
    Task<IReadOnlyList<TraccarPosition>> GetPositionsByDeviceAsync(int deviceId, DateTime from, DateTime to, CancellationToken ct = default);

    Task<IReadOnlyList<TraccarGeofence>> GetGeofencesAsync(CancellationToken ct = default);
    Task<TraccarGeofence?> CreateGeofenceAsync(string name, string area, string? description = null, CancellationToken ct = default);
    Task<bool> UpdateGeofenceAsync(int geofenceId, string name, string area, CancellationToken ct = default);
    Task<bool> DeleteGeofenceAsync(int geofenceId, CancellationToken ct = default);

    Task<IReadOnlyList<TraccarTrip>> GetTripsAsync(int deviceId, DateTime from, DateTime to, CancellationToken ct = default);
    /// <summary>Historical route positions for map polyline and playback (Traccar /api/reports/route).</summary>
    Task<IReadOnlyList<TraccarPosition>> GetRouteAsync(int deviceId, DateTime from, DateTime to, CancellationToken ct = default);
    Task<IReadOnlyList<TraccarStop>> GetStopsAsync(int deviceId, DateTime from, DateTime to, CancellationToken ct = default);
    Task<IReadOnlyList<TraccarEvent>> GetEventsAsync(int deviceId, DateTime from, DateTime to, string? type = null, CancellationToken ct = default);
    Task<IReadOnlyList<TraccarSummary>> GetSummaryAsync(int deviceId, DateTime from, DateTime to, CancellationToken ct = default);

    Task<bool> SendCommandAsync(int deviceId, string type, IDictionary<string, object>? attributes = null, CancellationToken ct = default);

    /// <summary>
    /// Same POST as <see cref="SendCommandAsync"/> but keeps the HTTP status (200 = sent to the device now,
    /// 202 = device offline, Traccar queued it) and the Traccar command id, so callers can track device acknowledgement.
    /// Never throws; a transport failure comes back as Accepted = false with an Error.
    /// </summary>
    Task<TraccarCommandSendResult> SendCommandDetailedAsync(int deviceId, string type, IDictionary<string, object>? attributes = null, CancellationToken ct = default);

    /// <summary>Best-effort — returns an empty list (not a throw) if Traccar is unreachable; callers should fall back to the local capability catalog.</summary>
    Task<IReadOnlyList<string>> GetSupportedCommandTypesAsync(int deviceId, CancellationToken ct = default);
}

/// <summary>Outcome of a Traccar command send. StatusCode is the raw HTTP status when a response was received.</summary>
public sealed record TraccarCommandSendResult(bool Accepted, int? StatusCode, int? CommandId, string? Error);
