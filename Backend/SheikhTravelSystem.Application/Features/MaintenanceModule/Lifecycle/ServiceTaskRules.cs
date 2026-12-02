namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

/// <summary>
/// One preventive task's interval (design screen 5): every N km, every N months, every N engine hours —
/// whichever comes first. Any of the three may be blank. Due-soon warns early so the job can be planned.
/// </summary>
public sealed record ServiceInterval(
    decimal? EveryKm,
    int? EveryMonths,
    decimal? EveryEngineHours,
    decimal? DueSoonKm = null,
    int? DueSoonDays = null,
    decimal? DueSoonEngineHours = null,
    int? EveryDays = null)
{
    public bool IsEmpty =>
        EveryKm is not > 0 && EveryMonths is not > 0 && EveryEngineHours is not > 0 && EveryDays is not > 0;

    /// <summary>The interval of an old single-interval schedule row (IntervalType + IntervalValue).</summary>
    public static ServiceInterval FromLegacy(string intervalType, int intervalValue)
    {
        if (MaintenanceScheduleHelper.IsMileageInterval(intervalType)) return new(intervalValue, null, null);
        if (MaintenanceScheduleHelper.IsEngineHoursInterval(intervalType)) return new(null, null, intervalValue);
        if (intervalType.StartsWith("Day", StringComparison.OrdinalIgnoreCase)) return new(null, null, null, EveryDays: intervalValue);
        return new(null, intervalValue, null);
    }
}

/// <summary>When a task is next due, from the last time it was done.</summary>
public sealed record ServiceDue(DateTime? Date, decimal? Km, decimal? EngineHours);

public static class ServiceTaskRules
{
    public const string Upcoming = MaintenanceScheduleHelper.StatusUpcoming;
    public const string DueSoon = MaintenanceScheduleHelper.StatusDueSoon;
    public const string Overdue = MaintenanceScheduleHelper.StatusOverdue;

    /// <summary>
    /// Next due on each dimension the interval has. A dimension without a "last done" value is not due on it
    /// (no guessing), except time, which counts from <paramref name="fallbackStartUtc"/> when given.
    /// </summary>
    public static ServiceDue NextDue(
        ServiceInterval interval,
        DateTime? lastDoneUtc,
        decimal? lastDoneKm,
        decimal? lastDoneEngineHours,
        DateTime? fallbackStartUtc = null)
    {
        DateTime? date = null;
        if ((lastDoneUtc ?? fallbackStartUtc) is { } from)
        {
            if (interval.EveryMonths is > 0) date = from.AddMonths(interval.EveryMonths.Value);
            if (interval.EveryDays is > 0)
            {
                var byDays = from.AddDays(interval.EveryDays.Value);
                date = date is null || byDays < date ? byDays : date;
            }
        }

        decimal? km = interval.EveryKm is > 0 && lastDoneKm.HasValue ? lastDoneKm.Value + interval.EveryKm.Value : null;
        decimal? hours = interval.EveryEngineHours is > 0 && lastDoneEngineHours.HasValue
            ? lastDoneEngineHours.Value + interval.EveryEngineHours.Value
            : null;
        return new ServiceDue(date, km, hours);
    }

    /// <summary>The worst of the three dimensions: Overdue, then DueSoon, else Upcoming.</summary>
    public static string Status(
        ServiceDue due,
        decimal currentKm,
        decimal? currentEngineHours,
        DateTime todayUtc,
        ServiceInterval? interval = null)
    {
        var soonKm = interval?.DueSoonKm ?? MaintenanceScheduleHelper.DueSoonMileageKm;
        var soonDays = interval?.DueSoonDays ?? MaintenanceScheduleHelper.DueSoonDays;
        var soonHours = interval?.DueSoonEngineHours ?? MaintenanceScheduleHelper.DueSoonEngineHours;
        var worst = Upcoming;

        if (due.Date is { } d)
        {
            var day = d.Date;
            var today = todayUtc.Date;
            worst = Max(worst, day < today ? Overdue : day <= today.AddDays(soonDays) ? DueSoon : Upcoming);
        }

        if (due.Km is { } km)
            worst = Max(worst, currentKm >= km ? Overdue : currentKm >= km - soonKm ? DueSoon : Upcoming);

        if (due.EngineHours is { } h && currentEngineHours is { } ch)
            worst = Max(worst, ch >= h ? Overdue : ch >= h - soonHours ? DueSoon : Upcoming);

        return worst;
    }

    /// <summary>"Overdue 410 km", "in 640 km", "Thu, 3 Dec"-style short text for the nearest dimension, in km or days.</summary>
    public static string DueText(ServiceDue due, decimal currentKm, DateTime todayUtc)
    {
        if (due.Km is { } km)
        {
            var left = km - currentKm;
            if (left <= 0) return $"Overdue {Math.Round(-left):#,0} km";
            if (due.Date is null || left < 1000) return $"in {Math.Round(left):#,0} km";
        }

        if (due.Date is { } d)
        {
            var days = (d.Date - todayUtc.Date).Days;
            if (days < 0) return days == -1 ? "Overdue 1 day" : $"Overdue {-days} days";
            if (days == 0) return "Today";
            return days == 1 ? "in 1 day" : $"in {days} days";
        }

        return "—";
    }

    public static int Rank(string status) => status switch
    {
        Overdue => 3,
        DueSoon => 2,
        _ => 1
    };

    private static string Max(string a, string b) => Rank(b) > Rank(a) ? b : a;
}
