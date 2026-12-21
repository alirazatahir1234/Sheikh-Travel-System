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
    // SupportsAutoCall reflects the EV26R / GT06 alarm commands: POWERALM (power cut),
    // PULLALM (tamper), MOVING (vehicle movement) and SOS accept reporting-method modes 2/3
    // (SMS+GPRS+Call / GPRS+Call). ACCALM, SPEED, BATALM, SWERVE, SPEEDCHECK, FENCE accept
    // 0/1 only (GPRS or SMS+GPRS). Collision stays call-capable here for the older GT06
    // keys, which still send SENALM; on the EV26R set it is COLLIDE (0/1 only) and the
    // compiler clamps it to SMS. AutoCallMode is "Off" or "TrackerSim" — there is no
    // server voice fallback, the device auto-dials its own SOS numbers.
    public static readonly IReadOnlyList<SimAlertEventDefinition> All =
    [
        new("ignition_on",        "Ignition ON",        "Vehicle started",              "Normal",   true,  false, "Off",         120, null, false),
        new("ignition_off",       "Ignition OFF",       "Vehicle stopped",              "Normal",   true,  false, "Off",         120, null, false),
        new("geofence_enter",     "Geofence Enter",     "Entered restricted zone",      "High",     true,  false, "Off",         180, null, false),
        new("geofence_exit",      "Geofence Exit",      "Left permitted zone",          "High",     true,  false, "Off",         180, null, false),
        new("collision",          "Collision",          "Accident detected + location", "Critical", true,  false, "TrackerSim",  60,  null, true),
        new("harsh_cornering",    "Harsh Cornering",    "Sharp turn detected",          "Medium",   true,  false, "Off",         180, null, false),
        new("harsh_braking",      "Harsh Braking",      "Sudden braking",               "Medium",   true,  false, "Off",         180, null, false),
        new("harsh_acceleration", "Harsh Acceleration", "Sudden acceleration",          "Medium",   true,  false, "Off",         180, null, false),
        new("speed_exceeded",     "Overspeed",          "Speed limit exceeded",         "High",     true,  false, "Off",         300, 100,  false),
        new("power_cut",          "Power Disconnect",   "External power disconnected",  "Critical", true,  false, "TrackerSim",  60,  null, true),
        new("device_tamper",      "Device Tamper",      "Device tampered",              "Critical", true,  false, "TrackerSim",  60,  null, true),
        new("low_battery",        "Low Battery",        "Battery low",                  "High",     true,  false, "Off",         900, null, false),
        new("vehicle_movement",   "Vehicle Movement",   "Unexpected movement",          "High",     true,  false, "Off",         180, null, true),
        new("sos",                "SOS",                "Emergency alert",              "Critical", true,  false, "TrackerSim",  30,  null, true),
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

    public static string BuildJimiTechnicalInquiryEmail(int trackerCount) =>
        $"""
        Dear Jimi IoT Technical Support Team,

        We are integrating the EV26R GPS tracker ({Math.Max(trackerCount, 1)} unit(s) in our fleet) into our SheikhGo Fleet Management Platform.

        We would like to implement direct SMS notifications from the tracker's installed SIM card to the vehicle owner's personal mobile number, using the EV26R alarm commands (SENALM / BATALM / POWERALM / MOVING / SPEED / ACCALM / FENCE / PULLALM / COLLIDE / SWERVE / SPEEDCHECK) with reporting-method modes 1, 2, and 3 from the EV26R Operational Commands Manual (V1.0, 2025-05-21), so that the device SIM carries the SMS and Auto-Call to the SOS numbers directly.

        Please confirm the following technical capabilities for the EV26R batch we have deployed:
        1. Can the EV26R send SMS messages directly from its installed SIM to predefined customer mobile numbers (via SOS,A,n1,n2,n3# / CENTER,A,n1#)?
        2. Can multiple authorized mobile numbers (up to 3 SOS slots) be configured on the device?
        3. Does the device firmware support direct SIM SMS alerts (alarm reporting method 1) for:
           - Ignition ON/OFF (ACCALM)
           - Geofence Enter/Exit (FENCE)
           - Collision / Crash Detection (SENALM / COLLIDE)
           - Harsh Cornering (SWERVE), Harsh Braking / Acceleration (SPEEDCHECK)
           - Overspeed (SPEED)
           - Power Disconnection (POWERALM)
           - Device Tampering / Removal (PULLALM)
           - Unexpected Vehicle Movement / Towing (MOVING)
        4. Which EV26R alarm commands accept Auto-Call (reporting method 2 / 3) and which are SMS+GPRS only (0 / 1)? The manual we received lists SENALM, POWERALM, PULLALM, MOVING, SOS with modes 0–3 and ACCALM, SPEED, BATALM, SWERVE, SPEEDCHECK, FENCE with modes 0–1 only — please confirm this matches current firmware.
        5. Any specific firmware revisions or activation commands required to unlock these features on our batch?
        6. Please share the latest EV26R SMS Command Protocol & Alarm Configuration Manual for our hardware batch (we have V1.0 2025-05-21 — confirm it is current).

        If any of the listed alarm commands do not accept the reporting mode we expect, please recommend the closest compatible Jimi IoT 4G tracker model that supports both direct SIM SMS alerts and automatic voice calling from its installed SIM for every alarm.

        Best regards,
        SheikhGo Technologies
        """;

    [GeneratedRegex(@"\D")]
    private static partial Regex DigitsOnly();

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex PlaceholderRegex();
}
