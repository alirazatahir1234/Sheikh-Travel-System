namespace SheikhTravelSystem.Application.Features.MaintenanceModule;

/// <summary>
/// What a work order must have before it may enter a status (SG-25). Status names are unchanged
/// (Open → Assigned → InProgress → Completed → Closed); the gates are what is new:
/// <list type="bullet">
/// <item>Assigned ("Scheduled"): estimate approved, workshop and start slot chosen.</item>
/// <item>InProgress / WaitingParts ("In shop"): approved, workshop chosen, odometer in captured.</item>
/// <item>Completed ("QA check"): odometer in and out captured, at least one line or cost posted.</item>
/// <item>Closed: road test passed and invoice / parts slip attached.</item>
/// </list>
/// Pure — the repository loads the snapshot, this decides.
/// </summary>
public static class WorkOrderLifecycle
{
    public const string Assigned = "Assigned";
    public const string InProgress = "InProgress";
    public const string WaitingParts = "WaitingParts";
    public const string Completed = "Completed";
    public const string Closed = "Closed";

    public static IReadOnlyList<string> MissingFor(WorkOrderGateSnapshot wo, string targetStatus)
    {
        var missing = new List<string>();
        var target = targetStatus?.Trim() ?? string.Empty;

        if (Is(target, Assigned))
        {
            if (wo.ApprovedAt is null) missing.Add("Approve the estimate");
            if (wo.WorkshopId is null) missing.Add("Choose a workshop");
            if (wo.StartDate is null) missing.Add("Book a start time");
        }
        else if (Is(target, InProgress) || Is(target, WaitingParts))
        {
            if (wo.ApprovedAt is null) missing.Add("Approve the estimate");
            if (wo.WorkshopId is null) missing.Add("Choose a workshop");
            if (wo.OdometerIn is null or <= 0) missing.Add("Record the odometer at check-in");
        }
        else if (Is(target, Completed))
        {
            if (wo.OdometerIn is null or <= 0) missing.Add("Record the odometer at check-in");
            if (wo.OdometerOut is null or <= 0) missing.Add("Record the odometer at check-out");
            else if (wo.OdometerIn is > 0 && wo.OdometerOut < wo.OdometerIn)
                missing.Add("Odometer out cannot be lower than odometer in");
            // Lines, not the estimate copied into LaborCost at creation, prove the work was done.
            if (wo.LineCount == 0)
                missing.Add("Post at least one labour or part line");
        }
        else if (Is(target, Closed))
        {
            if (!Is(wo.Status, Completed)) missing.Add("Complete the work first");
            if (!wo.QaRoadTestPassed) missing.Add("Confirm the road test passed");
            if (!wo.QaInvoiceAttached) missing.Add("Confirm the invoice or parts slip is attached");
        }

        return missing;
    }

    /// <summary>The next status the UI offers from <paramref name="status"/> (null when finished).</summary>
    public static string? NextStatus(string status) => status switch
    {
        _ when Is(status, "Draft") || Is(status, "Open") => Assigned,
        _ when Is(status, Assigned) => InProgress,
        _ when Is(status, InProgress) || Is(status, WaitingParts) => Completed,
        _ when Is(status, Completed) => Closed,
        _ => null
    };

    private static bool Is(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

public sealed record WorkOrderGateSnapshot(
    string Status,
    int? WorkshopId,
    DateTime? StartDate,
    DateTime? ApprovedAt,
    decimal? OdometerIn,
    decimal? OdometerOut,
    decimal LaborCost,
    decimal PartsCost,
    int LineCount,
    bool QaRoadTestPassed,
    bool QaInvoiceAttached);
