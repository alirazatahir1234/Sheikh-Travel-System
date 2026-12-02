namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

/// <summary>Wire strings of the command center queue (match the ERP's TypeScript unions).</summary>
public static class AttentionSources
{
    public const string FaultCode = "FaultCode";
    public const string Prediction = "Prediction";
    public const string Inspection = "Inspection";
    public const string PmDue = "PmDue";
    public const string DriverReport = "DriverReport";
    public const string Request = "Request";
}

public static class AttentionSeverity
{
    public const string Critical = "Critical";
    public const string High = "High";
    public const string Medium = "Medium";
    public const string Low = "Low";

    public static int Rank(string severity) => severity switch
    {
        Critical => 4,
        High => 3,
        Medium => 2,
        _ => 1
    };

    /// <summary>A request's priority as a queue severity.</summary>
    public static string FromPriority(string? priority) => (priority ?? "").Trim().ToLowerInvariant() switch
    {
        "critical" or "urgent" or "emergency" => Critical,
        "high" => High,
        "low" => Low,
        _ => Medium
    };
}

public static class AttentionActions
{
    public const string CreateWorkOrder = "CreateWorkOrder";
    public const string Schedule = "Schedule";
    public const string Review = "Review";
    public const string Open = "Open";
}

/// <summary>Pure rules behind the command center: queue ranking and the KPI arithmetic.</summary>
public static class CommandCenterRules
{
    /// <summary>Highest risk first; among equals, the oldest first (it has waited longest).</summary>
    public static IReadOnlyList<AttentionItemDto> Rank(IEnumerable<AttentionItemDto> items) =>
        items.OrderByDescending(i => AttentionSeverity.Rank(i.Severity))
             .ThenBy(i => i.RaisedAt)
             .ThenBy(i => i.Key, StringComparer.Ordinal)
             .ToList();

    /// <summary>A due/overdue preventive task as a queue severity: overdue is Medium, due soon is Low.</summary>
    public static string PmSeverity(string taskStatus) =>
        taskStatus == ServiceTaskRules.Overdue ? AttentionSeverity.Medium : AttentionSeverity.Low;

    /// <summary>
    /// Fleet uptime over a window: the share of vehicle-days not spent in the workshop.
    /// <paramref name="workshopSpans"/> are (vehicle, from, to) of work orders in InShop/QaCheck; overlaps per
    /// vehicle count once. Null when there are no vehicles.
    /// </summary>
    public static decimal? UptimePct(
        int vehicleCount,
        IEnumerable<(int VehicleId, DateTime From, DateTime? To)> workshopSpans,
        DateTime windowStartUtc,
        DateTime windowEndUtc)
    {
        if (vehicleCount <= 0 || windowEndUtc <= windowStartUtc) return null;
        var totalHours = (decimal)(windowEndUtc - windowStartUtc).TotalHours * vehicleCount;
        decimal downHours = 0;

        foreach (var group in workshopSpans.GroupBy(s => s.VehicleId))
        {
            var spans = group
                .Select(s => (From: Max(s.From, windowStartUtc), To: Min(s.To ?? windowEndUtc, windowEndUtc)))
                .Where(s => s.To > s.From)
                .OrderBy(s => s.From)
                .ToList();
            DateTime? curFrom = null, curTo = null;
            foreach (var s in spans)
            {
                if (curTo is null || s.From > curTo)
                {
                    if (curFrom is not null) downHours += (decimal)(curTo!.Value - curFrom.Value).TotalHours;
                    curFrom = s.From;
                    curTo = s.To;
                }
                else if (s.To > curTo) curTo = s.To;
            }
            if (curFrom is not null) downHours += (decimal)(curTo!.Value - curFrom.Value).TotalHours;
        }

        var pct = 100m * (totalHours - Math.Min(downHours, totalHours)) / totalHours;
        return Math.Round(pct, 1);
    }

    /// <summary>Share of active preventive tasks that are not overdue. Null when there are no tasks.</summary>
    public static decimal? PmCompliancePct(int activeTasks, int overdueTasks) =>
        activeTasks <= 0 ? null : Math.Round(100m * (activeTasks - Math.Min(overdueTasks, activeTasks)) / activeTasks, 0);

    /// <summary>Spend divided by km driven; null when no km were driven (no fake zero).</summary>
    public static decimal? CostPerKm(decimal spend, decimal kmDriven) =>
        kmDriven <= 0 ? null : Math.Round(spend / kmDriven, 2);

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
