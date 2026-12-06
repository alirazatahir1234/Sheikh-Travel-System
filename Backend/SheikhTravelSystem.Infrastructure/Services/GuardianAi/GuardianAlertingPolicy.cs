using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>A person to alert as the vehicle owner (resolved per vehicle, else the tenant's owners).</summary>
public sealed record GuardianOwnerRecipient(int? UserId, string? Phone, string? Email);

/// <summary>One NotificationDeliveries row to queue.</summary>
public sealed record GuardianDeliveryStep(
    int EscalationLevel,
    string Channel,
    string Recipient,
    int? RecipientUserId);

/// <summary>
/// Pure Guardian alerting rules (no SQL) so they can be unit tested:
/// which channels fire for a new alert, when the unanswered-alert timeout escalates,
/// and whether a remote engine stop is still safe at dispatch time.
/// </summary>
public static class GuardianAlertingPolicy
{
    /// <summary>Owner has this long to acknowledge a critical alert before contacts + SOC are alerted.</summary>
    public static readonly TimeSpan OwnerResponseTimeout = TimeSpan.FromMinutes(5);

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

    /// <summary>True when a critical alert has gone unanswered past the owner timeout.</summary>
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

    /// <summary>Level 4 (emergency contacts by their chosen channels) and Level 5 (SOC).</summary>
    public static IReadOnlyList<GuardianDeliveryStep> BuildUnansweredSteps(
        IReadOnlyList<EmergencyContactDto> contacts)
    {
        var steps = new List<GuardianDeliveryStep>();
        foreach (var c in contacts.Where(c => c.IsActive).OrderBy(c => c.PriorityOrder))
        {
            if (c.ReceiveSms && !string.IsNullOrWhiteSpace(c.PhoneNumber))
                steps.Add(new GuardianDeliveryStep(4, "EmergencyContact", c.PhoneNumber.Trim(), null));

            var whatsApp = string.IsNullOrWhiteSpace(c.WhatsAppNumber) ? c.PhoneNumber : c.WhatsAppNumber;
            if (c.ReceiveWhatsApp && !string.IsNullOrWhiteSpace(whatsApp))
                steps.Add(new GuardianDeliveryStep(4, "WhatsApp", whatsApp!.Trim(), null));
        }

        steps.Add(new GuardianDeliveryStep(5, "Soc", "sheikhgo-soc", null));
        return steps;
    }

    public static string BuildAlertMessage(string riskLevel, string? plateNumber, string? vehicleName, string alertTitle)
    {
        var vehicle = !string.IsNullOrWhiteSpace(plateNumber)
            ? plateNumber!.Trim()
            : (!string.IsNullOrWhiteSpace(vehicleName) ? vehicleName!.Trim() : "your vehicle");
        var text = $"SheikhGo Guardian: {riskLevel} risk on {vehicle}. {alertTitle}. " +
                   "Open the SheikhGo app to confirm or report theft.";
        return text.Length <= 1000 ? text : text[..1000];
    }

    /// <summary>
    /// Re-checks a queued engine stop right before it is sent. Returns a rejection reason,
    /// or null when the vehicle is verified stationary on fresh telemetry.
    /// </summary>
    public static string? EvaluateEngineStopAtDispatch(
        DateTime requestedAtUtc, DateTime? lastUpdateUtc, decimal? speedKmh, DateTime utcNow)
    {
        if (utcNow - requestedAtUtc > MaxEngineStopQueueAge)
            return "Expired: engine stop was not sent within 2 minutes of the request. Request it again.";

        if (lastUpdateUtc is null || speedKmh is null || utcNow - lastUpdateUtc.Value > MaxStationaryTelemetryAge)
            return "Safety block at dispatch: no GPS speed in the last 5 minutes, so the vehicle cannot be verified stationary.";

        if (speedKmh.Value > MaxStationarySpeedKmh)
            return $"Safety block at dispatch: vehicle is moving at {speedKmh.Value:F1} km/h.";

        return null;
    }

    /// <summary>Hour of day (0–23) of a UTC instant in the given zone.</summary>
    public static int LocalHour(DateTime utc, TimeZoneInfo zone)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).Hour;
}
