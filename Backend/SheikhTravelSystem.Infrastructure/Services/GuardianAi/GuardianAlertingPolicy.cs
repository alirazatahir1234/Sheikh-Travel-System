using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>A person to alert as the vehicle owner (resolved per vehicle, rental/driver, else tenant owners).</summary>
public sealed record GuardianOwnerRecipient(int? UserId, string? Phone, string? Email);

/// <summary>An on-duty SOC operator eligible for Level 5 SMS/Voice paging.</summary>
public sealed record GuardianSocOperatorRecipient(int Id, string FullName, string? Phone, string? Email);

/// <summary>One NotificationDeliveries row to queue.</summary>
public sealed record GuardianDeliveryStep(
    int EscalationLevel,
    string Channel,
    string Recipient,
    int? RecipientUserId);

/// <summary>
/// Pure Guardian alerting rules (no SQL) so they can be unit tested:
/// which channels fire for a new alert, customer preference & consent filtering,
/// unanswered-alert timeout escalation (both High 61–80 and Critical 81–100),
/// automatic parking-radius exit checks, and stationary verification for remote engine stop.
/// </summary>
public static class GuardianAlertingPolicy
{
    /// <summary>Owner has this long to acknowledge a critical alert before contacts + SOC are alerted.</summary>
    public static readonly TimeSpan OwnerResponseTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Owner has this long to acknowledge a high-risk (61–80) alert before a Level 3 follow-up fires.</summary>
    public static readonly TimeSpan HighRiskFollowUpTimeout = TimeSpan.FromMinutes(10);

    /// <summary>Do not escalate alerts older than this (e.g. after a long outage).</summary>
    public static readonly TimeSpan MaxEscalationAge = TimeSpan.FromHours(6);

    /// <summary>A queued engine stop older than this is expired instead of sent.</summary>
    public static readonly TimeSpan MaxEngineStopQueueAge = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Telemetry must be this fresh to verify the vehicle is stationary at dispatch. Matches the
    /// request-time check: parked trackers often report only every few minutes with ACC off.
    /// </summary>
    public static readonly TimeSpan MaxStationaryTelemetryAge = TimeSpan.FromMinutes(5);

    public const decimal MaxStationarySpeedKmh = 2.0m;

    /// <summary>Speed at or above which an armed vehicle counts as moving.</summary>
    public const decimal MovementSpeedKmh = 5.0m;

    /// <summary>Minimum allowed automatic parking geofence radius in meters.</summary>
    public const int MinParkingRadiusMeters = 25;

    /// <summary>
    /// Levels 1–3 for a newly raised alert, by risk score (spec 3.2 / 3.3):
    /// 31–60 push; 61–80 + SMS and WhatsApp; 81–100 + automated call to the primary owner.
    /// Levels 4–5 are not queued here; they follow only if the owner does not respond.
    /// </summary>
    public static IReadOnlyList<GuardianDeliveryStep> BuildInitialSteps(
        int riskScore, IReadOnlyList<GuardianOwnerRecipient> owners)
    {
        var steps = new List<GuardianDeliveryStep>();
        if (riskScore <= 30 || owners.Count == 0)
            return steps;

        foreach (var owner in owners.Where(o => o.UserId is > 0))
        {
            var recipient = !string.IsNullOrWhiteSpace(owner.Email)
                ? owner.Email!.Trim()
                : $"user:{owner.UserId}";
            steps.Add(new GuardianDeliveryStep(1, "Push", recipient, owner.UserId));
        }

        if (riskScore <= 60)
            return steps;

        var phones = owners
            .Select(o => o.Phone?.Trim())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var phone in phones)
        {
            steps.Add(new GuardianDeliveryStep(2, "Sms", phone, null));
            steps.Add(new GuardianDeliveryStep(2, "WhatsApp", phone, null));
        }

        if (riskScore <= 80)
            return steps;

        // One call only: ringing every owner at once is noise, and the call's keypad answer
        // (1 = authorized, 2 = emergency) acts for the whole alert.
        if (phones.Count > 0)
            steps.Add(new GuardianDeliveryStep(3, "VoiceCall", phones[0], null));

        return steps;
    }

    /// <summary>True when a critical (81–100) alert has gone unanswered past the 5-minute timeout.</summary>
    public static bool ShouldEscalateUnanswered(
        int riskScore, string? status, DateTime createdAtUtc, DateTime utcNow)
    {
        if (riskScore <= 80)
            return false;
        if (!string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase))
            return false;
        var age = utcNow - createdAtUtc;
        return age >= OwnerResponseTimeout && age <= MaxEscalationAge;
    }

    /// <summary>True when a high-risk (61–80) alert has gone unanswered past the 10-minute follow-up timeout.</summary>
    public static bool ShouldFollowUpHighRisk(
        int riskScore, string? status, DateTime createdAtUtc, DateTime utcNow)
    {
        if (riskScore is <= 60 or > 80)
            return false;
        if (!string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase))
            return false;
        var age = utcNow - createdAtUtc;
        return age >= HighRiskFollowUpTimeout && age <= MaxEscalationAge;
    }

    /// <summary>Level 3 follow-up for unanswered high-risk (61–80) alerts: voice call + reminder SMS to primary owner.</summary>
    public static IReadOnlyList<GuardianDeliveryStep> BuildHighRiskFollowUpSteps(
        IReadOnlyList<GuardianOwnerRecipient> owners)
    {
        var steps = new List<GuardianDeliveryStep>();
        var primaryPhone = owners
            .Select(o => o.Phone?.Trim())
            .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));

        if (!string.IsNullOrWhiteSpace(primaryPhone))
        {
            steps.Add(new GuardianDeliveryStep(3, "Sms", primaryPhone!, null));
            steps.Add(new GuardianDeliveryStep(3, "VoiceCall", primaryPhone!, null));
        }

        return steps;
    }

    /// <summary>
    /// Level 4 (emergency contacts by SMS, WhatsApp, and VoiceCall per contact preferences)
    /// and Level 5 (SOC SignalR broadcast plus SMS/Voice paging to on-duty SOC operators).
    /// </summary>
    public static IReadOnlyList<GuardianDeliveryStep> BuildUnansweredSteps(
        IReadOnlyList<EmergencyContactDto> contacts,
        IReadOnlyList<GuardianSocOperatorRecipient>? onDutyOperators = null)
    {
        var steps = new List<GuardianDeliveryStep>();
        foreach (var c in contacts.Where(c => c.IsActive).OrderBy(c => c.PriorityOrder))
        {
            if (c.ReceiveSms && !string.IsNullOrWhiteSpace(c.PhoneNumber))
                steps.Add(new GuardianDeliveryStep(4, "EmergencyContact", c.PhoneNumber.Trim(), null));

            var whatsApp = string.IsNullOrWhiteSpace(c.WhatsAppNumber) ? c.PhoneNumber : c.WhatsAppNumber;
            if (c.ReceiveWhatsApp && !string.IsNullOrWhiteSpace(whatsApp))
                steps.Add(new GuardianDeliveryStep(4, "WhatsApp", whatsApp!.Trim(), null));

            if (c.ReceiveVoiceCall && !string.IsNullOrWhiteSpace(c.PhoneNumber))
                steps.Add(new GuardianDeliveryStep(4, "VoiceCall", c.PhoneNumber.Trim(), null));
        }

        steps.Add(new GuardianDeliveryStep(5, "Soc", "sheikhgo-soc", null));

        if (onDutyOperators is { Count: > 0 })
        {
            var operatorPhones = onDutyOperators
                .Select(o => o.Phone?.Trim())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p!)
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var phone in operatorPhones)
            {
                steps.Add(new GuardianDeliveryStep(5, "Sms", phone, null));
                steps.Add(new GuardianDeliveryStep(5, "VoiceCall", phone, null));
            }
        }

        return steps;
    }

    /// <summary>True when localHour (0–23) falls inside [quietStart, quietEnd), supporting overnight wrap.</summary>
    public static bool IsInQuietHours(int localHour, int? quietStart, int? quietEnd)
    {
        if (quietStart is null || quietEnd is null)
            return false;
        var s = ((quietStart.Value % 24) + 24) % 24;
        var e = ((quietEnd.Value % 24) + 24) % 24;
        var h = ((localHour % 24) + 24) % 24;
        if (s == e)
            return false;
        return s < e ? (h >= s && h < e) : (h >= s || h < e);
    }

    /// <summary>
    /// Filters owner-level (levels 1–3) delivery steps against customer notification preferences,
    /// quiet hours, and automated voice-call consent. Emergency contacts & SOC (levels 4–5) are never muted.
    /// </summary>
    public static IReadOnlyList<GuardianDeliveryStep> ApplyPreferences(
        IReadOnlyList<GuardianDeliveryStep> steps,
        GuardianNotificationPreferenceDto? preference,
        int riskScore,
        int localHour)
    {
        if (preference is null || steps.Count == 0)
            return steps;

        var inQuietHours = IsInQuietHours(localHour, preference.QuietHoursStartHour, preference.QuietHoursEndHour);
        var bypassQuiet = riskScore > 80 && preference.BypassQuietHoursForCritical;

        var filtered = new List<GuardianDeliveryStep>(steps.Count);
        foreach (var step in steps)
        {
            if (step.EscalationLevel >= 4)
            {
                filtered.Add(step);
                continue;
            }

            if (inQuietHours && !bypassQuiet)
                continue;

            var allowed = step.Channel.ToLowerInvariant() switch
            {
                "push" => preference.AllowPush,
                "sms" => preference.AllowSms,
                "whatsapp" => preference.AllowWhatsApp,
                "voicecall" => preference.AllowVoiceCall && preference.VoiceCallConsentGranted,
                _ => true
            };

            if (allowed)
                filtered.Add(step);
        }

        return filtered;
    }

    public static string BuildAlertMessage(
        string riskLevel,
        string? plateNumber,
        string? vehicleName,
        string alertTitle,
        string? language = null)
    {
        var vehicle = !string.IsNullOrWhiteSpace(plateNumber)
            ? plateNumber!.Trim()
            : (!string.IsNullOrWhiteSpace(vehicleName) ? vehicleName!.Trim() : "your vehicle");

        var lang = (language ?? "en").Trim().ToLowerInvariant();
        var text = lang switch
        {
            "ur" => $"شیخ گو گارڈین الرٹ: گاڑی {vehicle} پر {riskLevel} خطرہ ({alertTitle})۔ تصدیق یا چوری کی رپورٹ کے لیے ایپ کھولیں۔",
            "ur-latn" or "roman-ur" => $"SheikhGo Guardian Alert: {vehicle} par {riskLevel} khatra ({alertTitle}). Tasdeeq ya chori report karne ke liye SheikhGo app kholein.",
            "ar" => $"تنبيه SheikhGo Guardian: خطر {riskLevel} على المركبة {vehicle} ({alertTitle}). افتح التطبيق للتأكيد أو الإبلاغ عن سرقة.",
            _ => $"SheikhGo Guardian: {riskLevel} risk on {vehicle}. {alertTitle}. Open the SheikhGo app to confirm or report theft."
        };

        return text.Length <= 1000 ? text : text[..1000];
    }

    /// <summary>Haversine distance in meters between two WGS84 coordinates.</summary>
    public static double DistanceMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double earthRadiusMeters = 6_371_000.0;
        static double ToRad(double deg) => deg * Math.PI / 180.0;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2))
                * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2.0 * earthRadiusMeters * Math.Asin(Math.Min(1.0, Math.Sqrt(a)));
    }

    /// <summary>True when an armed vehicle with a captured parking anchor has moved past its allowed parking radius.</summary>
    public static bool HasExitedParkingZone(
        double? armedLat, double? armedLon, int radiusMeters, double currentLat, double currentLon)
    {
        if (armedLat is null || armedLon is null)
            return false;
        if (armedLat == 0 && armedLon == 0)
            return false;
        if (currentLat == 0 && currentLon == 0)
            return false;
        var effectiveRadius = Math.Max(radiusMeters, MinParkingRadiusMeters);
        return DistanceMeters(armedLat.Value, armedLon.Value, currentLat, currentLon) > effectiveRadius;
    }

    /// <summary>
    /// Telemetry freshness window when a parked vehicle has ignition OFF and speed <= 2 km/h:
    /// parked trackers commonly sleep and heartbeat every 10–15 minutes.
    /// </summary>
    public static readonly TimeSpan MaxParkedStationaryTelemetryAge = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Filters delivery steps by the tenant's active Guardian package tier
    /// (Basic: Push/SMS only; Advanced: +WhatsApp/Voice/EmergencyContacts; Enterprise: +SOC).
    /// </summary>
    public static IReadOnlyList<GuardianDeliveryStep> ApplyPackageTier(
        IReadOnlyList<GuardianDeliveryStep> steps,
        SheikhTravelSystem.Application.Features.GuardianAi.GuardianPackageTier? tier)
    {
        if (tier is null || steps.Count == 0)
            return steps;

        var filtered = new List<GuardianDeliveryStep>(steps.Count);
        foreach (var step in steps)
        {
            if (step.EscalationLevel == 5 && !tier.IncludesSecurityOperationsCenter)
                continue;

            if (step.EscalationLevel == 4 && !tier.IncludesEmergencyContacts)
                continue;

            var ch = step.Channel.ToLowerInvariant();
            if ((ch is "whatsapp" or "voicecall") && !tier.IncludesWhatsAppAndVoiceEscalation)
                continue;

            filtered.Add(step);
        }

        return filtered;
    }

    /// <summary>
    /// Evaluates whether a non-Manual ArmMode (Scheduled, IgnitionOff, Geofence) should change IsArmed.
    /// Returns null when Manual or when no state transition is warranted.
    /// </summary>
    public static bool? EvaluateAutoArmState(
        string? armMode,
        bool currentlyArmed,
        bool? isWithinAuthorizedHours,
        bool? ignitionOn,
        decimal? speedKmh,
        DateTime? lastUpdateUtc,
        bool isInsideWatchedGeofence,
        DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(armMode)
            || string.Equals(armMode, "Manual", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.Equals(armMode, "Scheduled", StringComparison.OrdinalIgnoreCase))
        {
            if (isWithinAuthorizedHours is null)
                return null;
            var desired = !isWithinAuthorizedHours.Value;
            return desired != currentlyArmed ? desired : null;
        }

        if (string.Equals(armMode, "IgnitionOff", StringComparison.OrdinalIgnoreCase))
        {
            if (!currentlyArmed
                && ignitionOn == false
                && (speedKmh is null || speedKmh.Value <= MaxStationarySpeedKmh)
                && lastUpdateUtc.HasValue
                && (utcNow - lastUpdateUtc.Value) >= TimeSpan.FromMinutes(5))
            {
                return true;
            }

            if (currentlyArmed && ignitionOn == true && isWithinAuthorizedHours == true)
                return false;

            return null;
        }

        if (string.Equals(armMode, "Geofence", StringComparison.OrdinalIgnoreCase))
        {
            if (!currentlyArmed
                && isInsideWatchedGeofence
                && (speedKmh is null || speedKmh.Value <= MaxStationarySpeedKmh)
                && ignitionOn != true)
            {
                return true;
            }

            return null;
        }

        return null;
    }

    /// <summary>
    /// Re-checks a queued engine stop right before it is sent. Returns a rejection reason,
    /// or null when the vehicle is verified stationary on fresh telemetry.
    /// Parked vehicles with ignition OFF and speed <= 2 km/h get a 15-minute heartbeat window.
    /// </summary>
    public static string? EvaluateEngineStopAtDispatch(
        DateTime requestedAtUtc,
        DateTime? lastUpdateUtc,
        decimal? speedKmh,
        DateTime utcNow,
        bool? ignitionOn = null)
    {
        if (utcNow - requestedAtUtc > MaxEngineStopQueueAge)
            return "Expired: engine stop was not sent within 2 minutes of the request. Request it again.";

        var isParkedHeartbeat = ignitionOn == false && speedKmh is not null && speedKmh.Value <= MaxStationarySpeedKmh;
        var allowedAge = isParkedHeartbeat ? MaxParkedStationaryTelemetryAge : MaxStationaryTelemetryAge;

        if (lastUpdateUtc is null || speedKmh is null || utcNow - lastUpdateUtc.Value > allowedAge)
        {
            return $"Safety block at dispatch: no GPS speed in the last {(int)allowedAge.TotalMinutes} minutes, so the vehicle cannot be verified stationary.";
        }

        if (speedKmh.Value > MaxStationarySpeedKmh)
            return $"Safety block at dispatch: vehicle is moving at {speedKmh.Value:F1} km/h.";

        return null;
    }

    /// <summary>Hour of day (0–23) of a UTC instant in the given zone.</summary>
    public static int LocalHour(DateTime utc, TimeZoneInfo zone)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).Hour;
}
