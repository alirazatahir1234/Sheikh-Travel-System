namespace SheikhTravelSystem.Application.Features.GpsTracking.Services;

/// <summary>
/// Resolves SheikhGo GpsDevices → Traccar device id without crashing when duplicates exist.
/// Match key is TraccarDeviceId (assigned via IMEI/UniqueId sync) — never phone.
/// </summary>
public static class TraccarDeviceLinkResolver
{
    public readonly record struct DeviceLink(
        int TraccarDeviceId,
        int GpsDeviceId,
        int? VehicleId,
        DateTime? LastSeenAt);

    /// <summary>
    /// One canonical GpsDevice per TraccarDeviceId.
    /// Preference: vehicle-linked → freshest LastSeenAt → lowest GpsDeviceId.
    /// </summary>
    public static Dictionary<int, DeviceLink> PreferCanonical(IEnumerable<DeviceLink> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return rows
            .GroupBy(r => r.TraccarDeviceId)
            .ToDictionary(
                g => g.Key,
                g => g
                    .OrderBy(r => r.VehicleId.HasValue ? 0 : 1)
                    .ThenByDescending(r => r.LastSeenAt ?? DateTime.MinValue)
                    .ThenBy(r => r.GpsDeviceId)
                    .First());
    }

    /// <summary>An active GpsDevices row that carries the IMEI a Traccar device reports.</summary>
    public readonly record struct ImeiRow(
        int GpsDeviceId,
        int? TraccarDeviceId,
        int? VehicleId,
        DateTime? LastSeenAt);

    /// <summary>
    /// One canonical GpsDevice for an IMEI when more than one active row carries it (the same
    /// tracker re-registered under another company, or a company-less sync row next to a company
    /// row). Device sync used to read a single row and threw on the second, which aborted the
    /// whole run. Preference: already linked to this Traccar id → vehicle-linked → freshest
    /// LastSeenAt → lowest GpsDeviceId. Null when there is no row.
    /// </summary>
    public static ImeiRow? PreferForImei(int traccarDeviceId, IEnumerable<ImeiRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var list = rows.ToList();
        if (list.Count == 0)
            return null;

        return list
            .OrderBy(r => r.TraccarDeviceId == traccarDeviceId ? 0 : 1)
            .ThenBy(r => r.VehicleId.HasValue ? 0 : 1)
            .ThenByDescending(r => r.LastSeenAt ?? DateTime.MinValue)
            .ThenBy(r => r.GpsDeviceId)
            .First();
    }
}
