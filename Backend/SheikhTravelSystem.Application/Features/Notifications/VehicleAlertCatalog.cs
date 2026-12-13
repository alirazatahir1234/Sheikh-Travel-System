namespace SheikhTravelSystem.Application.Features.Notifications;

/// <summary>How one tracker alert type is announced: its bell title, its SMS wording, its priority and whether it goes by SMS.</summary>
public sealed record VehicleAlertProfile(string Title, string SmsEvent, int Priority, bool Sms);

/// <summary>
/// Tracker alerts that used to be written to the Alerts list and announced to nobody.
/// Security alerts are critical (priority 4, never capped). Signal-quality alerts happen many
/// times a day on a healthy vehicle, so they reach the bell only. "alarm" is a device alarm
/// SheikhGo has no own name for (door, vibration, ...).
/// </summary>
public static class VehicleAlertCatalog
{
    private static readonly Dictionary<string, VehicleAlertProfile> Profiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["power_cut"] = new("Power disconnected", "POWER CUT - tracker power disconnected", 4, true),
        ["tow"] = new("Towing alarm", "TOW alarm - moving with ignition off", 4, true),
        ["tamper"] = new("Tracker tampering", "TAMPER alarm - tracker being removed", 4, true),
        ["low_battery"] = new("Low tracker battery", "Low tracker battery", 3, true),
        ["low_fuel"] = new("Low fuel", "Low fuel", 3, true),
        ["harsh_acceleration"] = new("Harsh acceleration", "Harsh acceleration", 3, true),
        ["alarm"] = new("Tracker alarm", "Tracker alarm", 3, true),
        ["gps_lost"] = new("GPS signal lost", "GPS signal lost", 2, false),
        ["gps_unreliable"] = new("GPS signal unreliable", "GPS signal unreliable", 2, false),
        ["online"] = new("Vehicle back online", "Back online", 2, false),
    };

    public static bool TryGet(string? eventType, out VehicleAlertProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(eventType) && Profiles.TryGetValue(eventType.Trim(), out var found))
        {
            profile = found;
            return true;
        }

        profile = default!;
        return false;
    }

    public static IReadOnlyCollection<string> EventTypes => Profiles.Keys;
}
