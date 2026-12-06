namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Maps GpsAlertEvents.EventType (as written by TraccarAlertEventMapper / GpsAlertWriter)
/// to Guardian security event types, and applies the vehicle's per-event alert switches.
/// </summary>
public static class GuardianEventBridge
{
    public const string UnauthorizedIgnition = "unauthorized_ignition";
    public const string UnauthorizedMovement = "unauthorized_movement";
    public const string NightMovement = "night_movement";
    public const string PowerDisconnection = "power_disconnection";
    public const string DeviceTamper = "device_tamper";
    public const string Towing = "towing";
    public const string GeofenceExit = "geofence_exit";
    public const string DeviceOffline = "device_offline";
    public const string GpsSignalLoss = "gps_signal_loss";
    public const string LowBackupBattery = "low_backup_battery";

    public static string? MapGpsAlertToGuardianEventType(string? gpsEventType)
    {
        if (string.IsNullOrWhiteSpace(gpsEventType))
            return null;

        return gpsEventType.Trim().ToLowerInvariant() switch
        {
            "ignition_on" or "ignitionon" => UnauthorizedIgnition,
            "power_cut" or "powercut" or "power_disconnection" or "powerdisconnection" => PowerDisconnection,
            "tamper" or "tampering" or "device_tamper" => DeviceTamper,
            "tow" or "towing" => Towing,
            "geofence_exit" or "geofenceexit" => GeofenceExit,
            // TraccarAlertEventMapper stores Traccar deviceOffline as "vehicle_offline".
            "vehicle_offline" or "device_offline" or "deviceoffline" or "offline" or "gps_offline" => DeviceOffline,
            "gps_lost" or "gpslost" or "gps_signal_loss" => GpsSignalLoss,
            "low_battery" or "lowbattery" or "low_backup_battery" => LowBackupBattery,
            "movement" or "device_moving" or "unauthorized_movement" => UnauthorizedMovement,
            _ => null
        };
    }

    /// <summary>
    /// False when the vehicle's security profile has switched this kind of alert off.
    /// Types without a switch (towing, GPS loss, low battery) are always on.
    /// </summary>
    public static bool IsEnabledForProfile(string guardianEventType, GuardianProfileSwitches profile)
        => guardianEventType switch
        {
            UnauthorizedIgnition => profile.AlertOnUnauthorizedIgnition,
            UnauthorizedMovement or NightMovement => profile.AlertOnUnauthorizedMovement,
            PowerDisconnection => profile.AlertOnPowerCut,
            GeofenceExit => profile.AlertOnGeofenceExit,
            DeviceOffline => profile.AlertOnOffline,
            DeviceTamper => profile.AlertOnTamper,
            _ => true
        };
}

public sealed record GuardianProfileSwitches(
    bool AlertOnUnauthorizedIgnition,
    bool AlertOnUnauthorizedMovement,
    bool AlertOnPowerCut,
    bool AlertOnGeofenceExit,
    bool AlertOnOffline,
    bool AlertOnTamper);
