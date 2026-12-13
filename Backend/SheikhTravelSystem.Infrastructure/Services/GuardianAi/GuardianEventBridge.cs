namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Pure mapping between existing GpsAlertEvents (written by TraccarSyncService / GpsTrackingRepository)
/// and Guardian AI security event types, plus profile switch gating.
/// </summary>
public static class GuardianEventBridge
{
    public const string UnauthorizedMovement = "unauthorized_movement";
    public const string NightMovement = "night_movement";
    public const string UnauthorizedIgnition = "unauthorized_ignition";
    public const string IgnitionOff = "ignition_off";
    public const string PowerDisconnection = "power_disconnection";
    public const string GeofenceExit = "geofence_exit";
    public const string ParkingGeofenceExit = "parking_geofence_exit";
    public const string DeviceOffline = "device_offline";
    public const string DeviceTamper = "device_tamper";
    public const string GpsSignalLoss = "gps_signal_loss";
    public const string LowBackupBattery = "low_backup_battery";
    public const string Towing = "towing";
    public const string BehaviorAnomaly = "behavior_anomaly";
    public const string JammingSuspected = "jamming_suspected";

    /// <summary>
    /// Maps a GpsAlertEvents.EventType string (Traccar camelCase or SheikhGo snake_case)
    /// to a Guardian SecurityRules.EventType, or null if not a security event.
    /// </summary>
    public static string? MapGpsAlertToGuardianEventType(string? gpsEventType)
    {
        if (string.IsNullOrWhiteSpace(gpsEventType))
            return null;

        return gpsEventType.Trim().ToLowerInvariant() switch
        {
            "ignitionon" or "ignition_on" or "unauthorized_ignition" => UnauthorizedIgnition,
            "ignitionoff" or "ignition_off" => IgnitionOff,
            "powercut" or "power_cut" or "poweroff" or "power_off" or "power_disconnection" => PowerDisconnection,
            "geofenceexit" or "geofence_exit" => GeofenceExit,
            "parking_geofence_exit" => ParkingGeofenceExit,
            "deviceoffline" or "device_offline" or "vehicle_offline" or "gps_offline" or "offline" => DeviceOffline,
            "tampering" or "tamper" or "device_tamper" => DeviceTamper,
            "gpsantennacut" or "gpslost" or "gps_lost" or "gps_signal_loss" or "gpsjamming" => GpsSignalLoss,
            "lowbattery" or "low_battery" or "low_backup_battery" => LowBackupBattery,
            "tow" or "towing" => Towing,
            _ => null
        };
    }

    /// <summary>Checks whether the vehicle's security profile has this Guardian event enabled.</summary>
    public static bool IsEnabledForProfile(string guardianEventType, GuardianProfileSwitches profile)
        => guardianEventType switch
        {
            UnauthorizedIgnition => profile.AlertOnUnauthorizedIgnition,
            UnauthorizedMovement or NightMovement or Towing => profile.AlertOnUnauthorizedMovement,
            PowerDisconnection or LowBackupBattery => profile.AlertOnPowerCut,
            GeofenceExit or ParkingGeofenceExit => profile.AlertOnGeofenceExit,
            DeviceOffline or GpsSignalLoss => profile.AlertOnOffline,
            DeviceTamper => profile.AlertOnTamper,
            _ => true
        };

    /// <summary>
    /// Ignition ON on a disarmed vehicle during authorized hours is normal operation;
    /// tamper, towing, power cut, geofence exit, offline, GPS loss, and low battery
    /// must evaluate even when the vehicle is disarmed (arming adds +15 risk points).
    /// </summary>
    public static bool RequiresArmOrAfterHours(string guardianEventType)
        => string.Equals(guardianEventType, UnauthorizedIgnition, StringComparison.OrdinalIgnoreCase);
}

public sealed record GuardianProfileSwitches(
    bool AlertOnUnauthorizedIgnition,
    bool AlertOnUnauthorizedMovement,
    bool AlertOnPowerCut,
    bool AlertOnGeofenceExit,
    bool AlertOnOffline,
    bool AlertOnTamper);
