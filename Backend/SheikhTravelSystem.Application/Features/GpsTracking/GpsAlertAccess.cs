using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking;

internal static class GpsAlertAccess
{
    private static readonly IReadOnlyDictionary<string, HashSet<string>> RoleEventTypes =
        new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["DRIVER"] =
            [
                "trip_assigned", "trip_started", "trip_completed", "trip_cancelled",
                "driver_assigned", "speed_exceeded", "overspeed", "road_speed_exceeded", "harsh_braking",
                "seatbelt", "rest_time", "license_expiry", "document_expiry", "inspection_required"
            ],
            ["DISPATCHER"] =
            [
                "trip_started", "trip_completed", "trip_cancelled", "driver_assigned",
                "driver_late", "route_deviation", "geofence_enter", "geofence_exit", "speed_exceeded",
                "overspeed", "road_speed_exceeded", "idle_vehicle",
                "offline", "gps_offline", "vehicle_offline", "device_offline", "booking_cancellation",
                "eta_delay", "vehicle_arrived", "vehicle_departed"
            ],
            ["GPS_OPERATOR"] =
            [
                "speed_exceeded", "overspeed", "road_speed_exceeded", "harsh_braking", "harsh_acceleration",
                "ignition_on", "ignition_off", "power_cut", "low_battery",
                "offline", "gps_offline", "vehicle_offline", "device_offline",
                "online", "gps_online", "device_online", "tow",
                "geofence_enter", "geofence_exit",
                "sos", "idle_vehicle", "fuel_theft", "engine_fault"
            ],
            ["OWNER"] =
            [
                "speed_exceeded", "overspeed", "road_speed_exceeded", "harsh_braking", "harsh_acceleration",
                "ignition_on", "ignition_off", "power_cut", "low_battery",
                "offline", "gps_offline", "vehicle_offline", "device_offline",
                "online", "gps_online", "device_online", "tow",
                "geofence_enter", "geofence_exit",
                "sos", "idle_vehicle", "fuel_theft", "engine_fault"
            ],
            ["FLEET_MANAGER"] =
            [
                "speed_exceeded", "overspeed", "road_speed_exceeded", "harsh_braking", "harsh_acceleration",
                "engine_fault", "fuel_theft", "low_battery", "power_cut",
                "offline", "gps_offline", "vehicle_offline", "device_offline",
                "online", "gps_online", "device_online",
                "maintenance_due", "geofence_enter", "geofence_exit", "idle_vehicle",
                "ignition_on", "ignition_off", "driver_assigned", "inspection_failed",
                "sos"
            ],
            ["DRIVER_MANAGER"] =
            [
                "driver_late", "driver_absent", "training_due", "license_expiry",
                "document_expiry", "inspection_required", "trip_assigned"
            ],
            ["TENANT_ADMIN"] = [],
            ["SUPER_ADMIN"] = []
        };

    public static bool CanView(ICurrentUserService currentUser) =>
        currentUser.HasPermission(GpsPermissions.AlertView)
        || currentUser.HasPermission("GPS.View");

    public static bool CanAcknowledge(ICurrentUserService currentUser) =>
        currentUser.HasPermission(GpsPermissions.AlertAcknowledge);

    /// <summary>Assign reuses acknowledge permission — operators who can ack can route work.</summary>
    public static bool CanAssign(ICurrentUserService currentUser) =>
        currentUser.HasPermission(GpsPermissions.AlertAcknowledge);

    public static bool CanResolve(ICurrentUserService currentUser) =>
        currentUser.HasPermission(GpsPermissions.AlertResolve);

    public static bool CanArchive(ICurrentUserService currentUser) =>
        currentUser.HasPermission(GpsPermissions.AlertArchive);

    public static bool CanDelete(ICurrentUserService currentUser) =>
        currentUser.HasPermission(GpsPermissions.AlertDelete);

    public static string? NormalizeEventType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return raw.Trim().ToLowerInvariant() switch
        {
            "vehicle_offline" => "gps_offline",
            "device_offline" => "gps_offline",
            "vehicle_online" => "gps_online",
            "speed_exceeded" => "overspeed",
            _ => raw.Trim().ToLowerInvariant()
        };
    }

    public static IReadOnlyCollection<string>? AllowedEventTypes(string? role)
    {
        if (string.IsNullOrWhiteSpace(role)) return null;
        return RoleEventTypes.TryGetValue(role.Trim(), out var set) && set.Count > 0
            ? set
            : null;
    }

    /// <summary>Merges allowed event types across all role claims (multi-role users).</summary>
    public static IReadOnlyCollection<string>? AllowedEventTypesForRoles(IEnumerable<string?> roles)
    {
        var merged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in roles)
        {
            if (string.IsNullOrWhiteSpace(role)) continue;
            if (!RoleEventTypes.TryGetValue(role.Trim(), out var set) || set.Count == 0)
            {
                // Tenant/super admin — no event-type filter.
                if (role.Equals("TENANT_ADMIN", StringComparison.OrdinalIgnoreCase)
                    || role.Equals("SUPER_ADMIN", StringComparison.OrdinalIgnoreCase))
                    return null;
                continue;
            }
            foreach (var t in set) merged.Add(t);
        }
        return merged.Count > 0 ? merged : null;
    }
}
