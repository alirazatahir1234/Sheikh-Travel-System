namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public static class GuardianEventBridge
{
    public static string? MapGpsAlertToGuardianEventType(string? gpsEventType)
    {
        if (string.IsNullOrWhiteSpace(gpsEventType))
            return null;

        return gpsEventType.Trim().ToLowerInvariant() switch
        {
            "ignition_on" or "ignitionon" => "unauthorized_ignition",
            "powercut" or "power_cut" or "powerdisconnection" => "power_disconnection",
            "tampering" or "device_tamper" or "tamper" => "device_tamper",
            "geofenceexit" or "geofence_exit" => "geofence_exit",
            "deviceoffline" or "device_offline" => "device_offline",
            "lowbattery" or "low_battery" => "low_backup_battery",
            "movement" or "unauthorized_movement" => "unauthorized_movement",
            _ => null
        };
    }
}
