using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;

// Command Center — scheduled commands and automations (design pages 8 and 11).
// Everything here is pure: dates in, decisions out. Storage and the worker call these rules.

/// <summary>How often a schedule runs. Sent as its name.</summary>
public enum ScheduleRecurrence { Once, Daily, Weekly }

/// <summary>Which vehicles a schedule sends to. Sent as its name.</summary>
public enum ScheduleTarget { Devices, Branch, All }

/// <summary>What starts an automation. Sent as its name.</summary>
public enum AutomationTrigger { Alert, RentalOverdue }

/// <summary>Outcome of one planned automation run. Stored and sent as its name.</summary>
public enum AutomationRunStatus { Due, Running, Queued, Skipped, Failed }

public static class CommandScheduleRules
{
    /// <summary>
    /// Commands a schedule may send: anything a tenant may bulk-send (never immobilise or relay),
    /// and not free text by SMS, which needs a person to word it.
    /// </summary>
    public static bool AllowedCommand(string commandType)
        => GpsCommandCatalog.Find(commandType) is not null
           && GpsCommandPolicy.AllowedInBulk(commandType)
           && !string.Equals(commandType, "customSms", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The first run strictly after <paramref name="afterUtc"/>, worked out in the company's own
    /// timezone (03:00 means 03:00 there), or null when a one-off schedule has already passed.
    /// </summary>
    public static DateTime? NextRunUtc(
        ScheduleRecurrence recurrence,
        DateTime? onceAtLocal,
        TimeOnly? timeOfDay,
        IReadOnlyCollection<DayOfWeek> days,
        TimeZoneInfo zone,
        DateTime afterUtc)
    {
        switch (recurrence)
        {
            case ScheduleRecurrence.Once:
            {
                if (onceAtLocal is null) return null;
                var utc = LocalToUtc(DateTime.SpecifyKind(onceAtLocal.Value, DateTimeKind.Unspecified), zone);
                return utc > afterUtc ? utc : null;
            }
            case ScheduleRecurrence.Daily:
            case ScheduleRecurrence.Weekly:
            {
                if (timeOfDay is null) return null;
                if (recurrence == ScheduleRecurrence.Weekly && days.Count == 0) return null;

                var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(afterUtc, DateTimeKind.Utc), zone);
                var day = DateOnly.FromDateTime(localNow);
                // Eight days always contains the next matching weekday.
                for (var i = 0; i <= 8; i++)
                {
                    var candidateDay = day.AddDays(i);
                    if (recurrence == ScheduleRecurrence.Weekly && !days.Contains(candidateDay.DayOfWeek)) continue;
                    var utc = LocalToUtc(candidateDay.ToDateTime(timeOfDay.Value), zone);
                    if (utc > afterUtc) return utc;
                }
                return null;
            }
            default:
                return null;
        }
    }

    /// <summary>A local wall-clock time to UTC; a time skipped by a clock change moves forward an hour.</summary>
    public static DateTime LocalToUtc(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(unspecified)) unspecified = unspecified.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, zone);
    }

    /// <summary>"1,3,5" (Monday, Wednesday, Friday) ⇄ days. Sunday is 0, as in .NET.</summary>
    public static IReadOnlyList<DayOfWeek> ParseDays(string? stored)
        => (stored ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, out var n) && n is >= 0 and <= 6 ? (DayOfWeek?)n : null)
            .Where(d => d is not null)
            .Select(d => d!.Value)
            .Distinct()
            .OrderBy(d => (int)d)
            .ToList();

    public static string FormatDays(IEnumerable<DayOfWeek> days)
        => string.Join(',', days.Distinct().OrderBy(d => (int)d).Select(d => ((int)d).ToString()));

    /// <summary>"03:00" → 03:00; null for anything else.</summary>
    public static TimeOnly? ParseTime(string? value)
        => TimeOnly.TryParseExact((value ?? string.Empty).Trim(), ["HH:mm", "H:mm", "HH:mm:ss"],
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t)
            ? t : null;

    public static string? FormatTime(TimeOnly? value) => value?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>"2026-12-01T03:00" (company-local) → that wall-clock time; null for anything else.</summary>
    public static DateTime? ParseLocalDateTime(string? value)
        => DateTime.TryParseExact((value ?? string.Empty).Trim(), ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm"],
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
            ? DateTime.SpecifyKind(d, DateTimeKind.Unspecified) : null;

    public static string? FormatLocalDateTime(DateTime? value)
        => value?.ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record AutomationCondition(
    IReadOnlyList<string> AlertTypes,
    int? GeofenceId,
    TimeOnly? WindowStart,
    TimeOnly? WindowEnd,
    int? OfflineHours,
    int RentalGraceHours);

public static class CommandAutomationRules
{
    /// <summary>Alert types an automation can react to (the GPS alert catalogue).</summary>
    public static IReadOnlyList<string> AlertTypes => AlertTypeCatalog.Types;

    /// <summary>At most this many planned runs per trigger, so a repeat can never flood a tracker.</summary>
    public const int MaxRunsPerTrigger = 60;

    /// <summary>
    /// A critical command (immobilise, relay) started by a machine always waits for a person,
    /// and still passes the speed interlock after approval.
    /// </summary>
    public static bool NeedsApproval(string commandType)
        => GpsCommandPolicy.RiskOf(commandType) == CommandRisk.Critical;

    /// <summary>"NeedsApproval" or "Auto": the Guard column of the automations list.</summary>
    public static string Guard(string commandType) => NeedsApproval(commandType) ? "NeedsApproval" : "Auto";

    public static bool AllowedCommand(string commandType)
        => GpsCommandCatalog.Find(commandType) is not null
           && !string.Equals(commandType, "customSms", StringComparison.OrdinalIgnoreCase)
           && !string.Equals(commandType, "custom", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Inside the local time window? A window may cross midnight (23:00–05:00). No window, or a
    /// window with equal ends, means all day.
    /// </summary>
    public static bool InWindow(TimeOnly local, TimeOnly? start, TimeOnly? end)
    {
        if (start is null || end is null || start == end) return true;
        return start < end
            ? local >= start && local < end
            : local >= start || local < end;
    }

    /// <summary>Does this alert start the automation?</summary>
    public static bool MatchesAlert(AutomationCondition condition, string eventType, int? geofenceId, TimeOnly localTime)
    {
        if (!condition.AlertTypes.Contains(eventType, StringComparer.OrdinalIgnoreCase)) return false;
        if (condition.GeofenceId is { } wanted && geofenceId != wanted) return false;
        return InWindow(localTime, condition.WindowStart, condition.WindowEnd);
    }

    /// <summary>
    /// When the first command goes: at once, or — for "offline for N hours" — N hours after the
    /// tracker went offline (the worker then checks it is still offline).
    /// </summary>
    public static DateTime FirstRunUtc(DateTime triggerUtc, int? offlineHours)
        => offlineHours is > 0 ? triggerUtc.AddHours(offlineHours.Value) : triggerUtc;

    /// <summary>
    /// The planned send times: the first, then every <paramref name="repeatEveryMinutes"/> until
    /// <paramref name="repeatForMinutes"/> have passed (e.g. every 2 min for 30 min = 16 sends).
    /// </summary>
    public static IReadOnlyList<DateTime> PlannedRuns(DateTime firstUtc, int? repeatEveryMinutes, int? repeatForMinutes)
    {
        var runs = new List<DateTime> { firstUtc };
        if (repeatEveryMinutes is not > 0 || repeatForMinutes is not > 0) return runs;

        for (var offset = repeatEveryMinutes.Value;
             offset <= repeatForMinutes.Value && runs.Count < MaxRunsPerTrigger;
             offset += repeatEveryMinutes.Value)
        {
            runs.Add(firstUtc.AddMinutes(offset));
        }
        return runs;
    }

    /// <summary>
    /// A rental is overdue when the car is still out (picked up, not returned), its end has passed
    /// by the grace hours, and it is not paid in full (payment status Unpaid or Partial).
    /// </summary>
    public static bool IsRentalOverdue(
        DateTime endAtUtc, DateTime? returnedAtUtc, string? status, string? paymentStatus, int graceHours, DateTime nowUtc)
    {
        if (returnedAtUtc is not null) return false;
        if (!string.Equals(status, "PickedUp", StringComparison.OrdinalIgnoreCase)) return false;
        if (string.Equals(paymentStatus, "Paid", StringComparison.OrdinalIgnoreCase)) return false;
        return nowUtc >= endAtUtc.AddHours(Math.Max(0, graceHours));
    }

    /// <summary>The key that makes one alert or rental start an automation once.</summary>
    public static string TriggerKey(AutomationTrigger trigger, long sourceId)
        => trigger == AutomationTrigger.Alert ? $"alert:{sourceId}" : $"rental:{sourceId}";
}
