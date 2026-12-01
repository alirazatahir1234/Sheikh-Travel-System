namespace SheikhTravelSystem.Application.Features.AI;

/// <summary>Pure rules behind the AI settings screen, kept static for unit tests.</summary>
public static class AiInsightsRules
{
    /// <summary>Calendar month to date in UTC: [first of month 00:00, first of next month).</summary>
    public static (DateTime FromUtc, DateTime ToUtc, string Label) MonthWindow(DateTime nowUtc)
    {
        var from = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        return (from, from.AddMonths(1), $"This month ({from:MMM yyyy}, UTC)");
    }

    public static decimal? HelpfulPercent(int helpful, int notHelpful)
    {
        var rated = helpful + notHelpful;
        return rated <= 0 ? null : Math.Round(helpful * 100m / rated, 1);
    }

    /// <summary>
    /// Split the stored ToolUsed text (comma / semicolon separated) into tool names and drop
    /// internal markers that are not tools.
    /// </summary>
    public static IReadOnlyList<string> SplitTools(string? toolsUsed)
    {
        if (string.IsNullOrWhiteSpace(toolsUsed))
            return [];
        return toolsUsed
            .Split([',', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => !IsMarker(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>answered | waiting_approval | approved | failed</summary>
    public static string Outcome(string? toolsUsed)
    {
        var raw = toolsUsed ?? string.Empty;
        if (raw.Contains("confirm_failed", StringComparison.OrdinalIgnoreCase)) return "failed";
        if (raw.Contains("confirm_executed", StringComparison.OrdinalIgnoreCase)) return "approved";
        if (raw.Contains("pending_confirm", StringComparison.OrdinalIgnoreCase)) return "waiting_approval";
        return "answered";
    }

    private static bool IsMarker(string t) =>
        t.Equals("pending_confirm", StringComparison.OrdinalIgnoreCase)
        || t.Equals("confirm_executed", StringComparison.OrdinalIgnoreCase)
        || t.Equals("confirm_failed", StringComparison.OrdinalIgnoreCase)
        || t.Equals("conversation_clarify", StringComparison.OrdinalIgnoreCase);
}
