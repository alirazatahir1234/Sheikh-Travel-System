using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

/// <summary>
/// See <see cref="INotificationRouter"/>. Single source of truth for "would Guardian also
/// have alerted on this GPS event?"
///
/// Reads one row from VehicleSecurityProfiles with the caller's open connection. If the
/// table or the profile row doesn't exist yet (early-migration tenants, vehicles never
/// opted into Guardian), the vehicle is treated as unmanaged and Guardian will not alert,
/// so the ERP pipeline is left alone.
///
/// The event-name taxonomy here is the ERP spelling (ignition_on, vehicle_offline,
/// geofence_exit, …) because ERP dispatchers call this just before they build their
/// NotificationDecisionRequest. Internally it compares against Guardian's accepted
/// spellings so an upstream rename on either side is caught by the tests.
/// </summary>
public sealed class NotificationRouter : INotificationRouter
{
    public async Task<bool> ShouldSuppressErpAsync(
        IDbConnection connection,
        int tenantId,
        int vehicleId,
        string eventType,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(eventType) || tenantId <= 0 || vehicleId <= 0)
            return false;

        var norm = eventType.Trim().ToLowerInvariant();

        // Fast reject: anything Guardian never touches is not a candidate for suppression.
        if (!CouldGuardianHandle(norm))
            return false;

        // Ignition OFF is only ever used by Guardian to schedule the auto-arm countdown.
        // It never raises a user-visible alert on its own, so the ERP ignition-off
        // notification must continue to fire regardless of the vehicle's arm state.
        if (norm is "ignition_off" or "ignitionoff")
            return false;

        var profile = await LoadProfileAsync(connection, tenantId, vehicleId, cancellationToken);
        if (profile is null)
            return false;

        return EvaluateRule(
            norm,
            profile.IsArmed,
            profile.AlertOnUnauthorizedIgnition,
            profile.AlertOnGeofenceExit,
            profile.AlertOnOffline);
    }

    /// <summary>
    /// Pure routing decision — no DB. Exposed for tests and for callers that have already
    /// loaded the profile themselves. <paramref name="eventType"/> must be lowercase/trimmed.
    /// Guardian fires on ignition-ON only when the vehicle is armed (unauthorized ignition)
    /// or outside the authorized hours window. The after-hours fan-out is rare and ERP's
    /// standard ignition notification is still useful then, so this suppresses only on the
    /// clear duplicate case: armed vehicle + the Guardian toggle is on.
    /// </summary>
    public static bool EvaluateRule(
        string normalizedEventType,
        bool isArmed,
        bool alertOnUnauthorizedIgnition,
        bool alertOnGeofenceExit,
        bool alertOnOffline) => normalizedEventType switch
        {
            "ignition_on" or "ignitionon" or "unauthorized_ignition"
                => isArmed && alertOnUnauthorizedIgnition,

            "geofence_exit" or "geofenceexit" or "parking_geofence_exit"
                => isArmed && alertOnGeofenceExit,

            "vehicle_offline" or "device_offline" or "gps_offline" or "deviceoffline" or "offline"
                => isArmed && alertOnOffline,

            _ => false
        };

    /// <summary>Events Guardian's bridge knows about. Everything else is ERP-only and short-circuits.</summary>
    public static bool CouldGuardianHandle(string norm) => norm is
        "ignition_on" or "ignitionon" or "unauthorized_ignition"
        or "ignition_off" or "ignitionoff"
        or "geofence_exit" or "geofenceexit" or "parking_geofence_exit"
        or "vehicle_offline" or "device_offline" or "gps_offline" or "deviceoffline" or "offline";

    private static async Task<ProfileRow?> LoadProfileAsync(
        IDbConnection connection, int tenantId, int vehicleId, CancellationToken ct)
    {
        var hasTable = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: ct)) == 1;
        if (!hasTable)
            return null;

        return await connection.QueryFirstOrDefaultAsync<ProfileRow>(new CommandDefinition("""
            SELECT TOP(1)
                IsArmed,
                AlertOnUnauthorizedIgnition,
                AlertOnGeofenceExit,
                AlertOnOffline
            FROM dbo.VehicleSecurityProfiles
            WHERE VehicleId = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0;
            """,
            new { VehicleId = vehicleId, TenantId = tenantId },
            cancellationToken: ct));
    }

    private sealed record ProfileRow(
        bool IsArmed,
        bool AlertOnUnauthorizedIgnition,
        bool AlertOnGeofenceExit,
        bool AlertOnOffline);
}
