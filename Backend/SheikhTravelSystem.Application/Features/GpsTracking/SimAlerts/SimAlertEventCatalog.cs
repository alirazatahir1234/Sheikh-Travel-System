using System.Globalization;
using System.Text.RegularExpressions;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

public sealed record SimAlertEventDefinition(
    string EventType,
    string Label,
    string DefaultSummary,
    string DefaultPriority,
    bool DefaultTrackerSimSms,
    bool DefaultServerSmsFallback,
    string DefaultAutoCallMode,
    int DefaultCooldownSeconds,
    int? DefaultSpeedThresholdKmh,
    bool SupportsAutoCall);

/// <summary>
/// Authoritative 14-event catalogue, template renderer, Google Maps link generator,
/// and Pakistani GSM carrier classifier for SheikhGo Tracker SIM SMS &amp; Auto-Call System.
/// </summary>
public static partial class SimAlertEventCatalog
{
    public static readonly IReadOnlyList<SimAlertEventDefinition> All =
    [
        new("ignition_on",        "Ignition ON",        "Vehicle started",              "Normal",   true,  false, "Off",                        120, null, true),
        new("ignition_off",       "Ignition OFF",       "Vehicle stopped",              "Normal",   true,  false, "Off",                        120, null, true),
        new("geofence_enter",     "Geofence Enter",     "Entered restricted zone",      "High",     true,  true,  "Off",                        180, null, false),
        new("geofence_exit",      "Geofence Exit",      "Left permitted zone",          "High",     true,  true,  "ServerVoice",                180, null, true),
        new("collision",          "Collision",          "Accident detected + location", "Critical", true,  true,  "TrackerThenServerFallback",  60,  null, true),
        new("harsh_cornering",    "Harsh Cornering",    "Sharp turn detected",          "Medium",   true,  false, "Off",                        180, null, false),
        new("harsh_braking",      "Harsh Braking",      "Sudden braking",               "Medium",   true,  false, "Off",                        180, null, false),
        new("harsh_acceleration", "Harsh Acceleration", "Sudden acceleration",          "Medium",   true,  false, "Off",                        180, null, false),
        new("speed_exceeded",     "Overspeed",          "Speed limit exceeded",         "High",     true,  true,  "Off",                        300, 100,  false),
        new("power_cut",          "Power Disconnect",   "External power disconnected",  "Critical", true,  true,  "TrackerThenServerFallback",  60,  null, true),
        new("device_tamper",      "Device Tamper",      "Device tampered",              "Critical", true,  true,  "TrackerThenServerFallback",  60,  null, true),
        new("low_battery",        "Low Battery",        "Battery low",                  "High",     true,  true,  "Off",                        900, null, false),
        new("vehicle_movement",   "Vehicle Movement",   "Unexpected movement",          "High",     true,  true,  "Off",                        180, null, false),
        new("sos",                "SOS",                "Emergency alert",              "Critical", true,  true,  "TrackerThenServerFallback",  30,  null, true),
    ];

    private static readonly Dictionary<string, SimAlertEventDefinition> ByType =
        All.ToDictionary(x => x.EventType, StringComparer.OrdinalIgnoreCase);

    public static SimAlertEventDefinition? Find(string? eventType)
    {
        var canonical = MapToCatalogEventType(eventType);
        return canonical is not null && ByType.TryGetValue(canonical, out var def) ? def : null;
    }

    /// <summary>
    /// Maps SheikhGo / Traccar event &amp; alarm codes onto the 14 customer SIM alert event types
    /// without altering existing <c>TraccarAlertEventMapper</c> contracts.
    /// </summary>
    public static string? MapToCatalogEventType(string? eventType, string? rawAlarm = null)
    {
        if (!string.IsNullOrWhiteSpace(rawAlarm))
        {
            var alarmKey = rawAlarm.Trim().ToLowerInvariant();
            var fromAlarm = alarmKey switch
            {
                "collision" or "severe_crash" or "rollover" => "collision",
                "cornering" or "hardcornering" or "harsh_cornering" or "sharpturn" => "harsh_cornering",
                "hardbraking" or "harsh_braking" => "harsh_braking",
                "hardacceleration" or "harsh_acceleration" => "harsh_acceleration",
                "tampering" or "tamper" or "removing" or "removal" or "device_tamper" => "device_tamper",
                "tow" or "towing" or "movement" or "moving" or "vibration" or "vehicle_movement" => "vehicle_movement",
                "powercut" or "poweroff" or "powerdisconnect" or "power_cut" => "power_cut",
                "lowbattery" or "lowpower" or "low_battery" => "low_battery",
                "overspeed" or "speed_exceeded" => "speed_exceeded",
                "sos" or "panic" => "sos",
                _ => null
            };
            if (fromAlarm is not null)
                return fromAlarm;
        }

        if (string.IsNullOrWhiteSpace(eventType))
            return null;

        var key = eventType.Trim().ToLowerInvariant();
        return key switch
        {
            "ignition_on" or "ignitionon" => "ignition_on",
            "ignition_off" or "ignitionoff" => "ignition_off",
            "geofence_enter" or "geofenceenter" => "geofence_enter",
            "geofence_exit" or "geofenceexit" => "geofence_exit",
            "collision" or "crash" or "accident_confirmed" => "collision",
            "harsh_cornering" or "hard_cornering" or "hardcornering" or "sharp_turn" => "harsh_cornering",
            "harsh_braking" or "hard_braking" or "hardbraking" => "harsh_braking",
            "harsh_acceleration" or "hard_acceleration" or "hardacceleration" => "harsh_acceleration",
            "speed_exceeded" or "road_speed_exceeded" or "overspeed" or "device_overspeed" or "deviceoverspeed" => "speed_exceeded",
            "power_cut" or "powercut" or "power_disconnect" => "power_cut",
            "device_tamper" or "tamper" or "tampering" => "device_tamper",
            "low_battery" or "lowbattery" => "low_battery",
            "vehicle_movement" or "tow" or "towing" or "unauthorized_movement" => "vehicle_movement",
            "sos" or "panic" => "sos",
            _ => null
        };
    }

    public static string BuildGoogleMapsUrl(double latitude, double longitude)
    {
        var lat = latitude.ToString("0.######", CultureInfo.InvariantCulture);
        var lng = longitude.ToString("0.######", CultureInfo.InvariantCulture);
        return $"https://maps.google.com/?q={lat},{lng}";
    }

    /// <summary>
    /// Normalizes Pakistani local (`03001234567`) and international (`+923001234567`) numbers.
    /// </summary>
    public static string? NormalizeCustomerPhone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var trimmed = raw.Trim();
        var digits = DigitsOnly().Replace(trimmed, "");
        if (digits.Length == 11 && digits.StartsWith("03", StringComparison.Ordinal))
            return "+92" + digits[1..];
        if (digits.Length == 12 && digits.StartsWith("923", StringComparison.Ordinal))
            return "+" + digits;
        if (digits.Length == 10 && digits.StartsWith("3", StringComparison.Ordinal))
            return "+92" + digits;

        return GpsDeviceSosNumberResolver.NormalizePhone(trimmed);
    }

    public static string DetectPakistaniOperator(string? normalizedPhone, string? explicitOperator = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitOperator)
            && !string.Equals(explicitOperator, "Auto", StringComparison.OrdinalIgnoreCase))
            return explicitOperator.Trim();

        if (string.IsNullOrWhiteSpace(normalizedPhone))
            return "Other";

        var digits = DigitsOnly().Replace(normalizedPhone, "");
        string? prefix = null;
        if (digits.StartsWith("923", StringComparison.Ordinal) && digits.Length >= 5)
            prefix = "0" + digits.Substring(2, 2);
        else if (digits.StartsWith("03", StringComparison.Ordinal) && digits.Length >= 4)
            prefix = digits[..3];

        return prefix switch
        {
            "030" or "032" => "Jazz",
            "031" => "Zong",
            "033" => "Ufone",
            "034" => "Telenor",
            "035" => "SCO",
            _ => "Other"
        };
    }

    public static string RenderTemplate(string template, IReadOnlyDictionary<string, string> variables)
    {
        if (string.IsNullOrEmpty(template))
            return string.Empty;

        return PlaceholderRegex().Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            return variables.TryGetValue(key, out var val) ? val : string.Empty;
        });
    }

    public static string BuildJimiTechnicalInquiryEmail(int vg03Count) =>
        $"""
        Dear Jimi IoT Technical Support Team,

        We are integrating the JM-VG03 GPS tracker ({Math.Max(vg03Count, 1)} unit(s) in our fleet) into our SheikhGo Fleet Management Platform.

        We would like to implement direct SMS notifications from the tracker's installed SIM card to the vehicle owner's personal mobile number.
        Currently, we receive telemetry and alarm packets through our tracking server, and we want to enable autonomous device-SIM alerts alongside server fallback.

        Please confirm the following technical capabilities for JM-VG03:
        1. Can JM-VG03 send SMS messages directly from its installed SIM to predefined customer mobile numbers (via SOS,A,n1,n2,n3# / CENTER,A,n1#)?
        2. Can multiple authorized mobile numbers (up to 3 SOS slots) be configured on the device?
        3. Does the device firmware support direct SIM SMS alerts (alarm mode 1) for:
           - Ignition ON/OFF (ACCALM)
           - Geofence Enter/Exit (FENCE)
           - Collision / Crash Detection (SENALM / ACLRALM)
           - Harsh Cornering, Harsh Braking, Harsh Acceleration
           - Overspeed (SPEED)
           - Power Disconnection (POWERALM)
           - Device Tampering (DISALM / TAMPERALM)
           - Unexpected Vehicle Movement (MOVING)
        4. Can individual SMS alerts be toggled per event over GPRS custom commands?
        5. Does JM-VG03 support automatic outgoing GSM voice calls (alarm mode 2/3) to customer mobile numbers?
        6. Does it support automatic calling after collision detection, SOS, or power disconnection?
        7. Are any specific firmware revisions or activation commands required to unlock these features?
        8. Please share the complete JM-VG03 SMS Command Protocol & Alarm Configuration Manual for our current hardware batch.

        If outgoing voice auto-dial is not supported on JM-VG03 hardware, please recommend the closest compatible Jimi IoT 4G tracker model that supports both direct SIM SMS alerts and automatic voice calling from its installed SIM.

        Best regards,
        SheikhGo Technologies
        """;

    [GeneratedRegex(@"\D")]
    private static partial Regex DigitsOnly();

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex PlaceholderRegex();
}
