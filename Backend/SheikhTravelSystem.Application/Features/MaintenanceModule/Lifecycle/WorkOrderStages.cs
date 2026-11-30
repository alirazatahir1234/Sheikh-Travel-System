namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

/// <summary>
/// The six work order stages of the maintenance design (screen 4), stored in <c>WorkOrders.Status</c> as strings.
/// Every stage has a gate (<see cref="WorkOrderGateRules"/>); nothing skips a stage.
/// "Waiting parts" is a flag inside <see cref="InShop"/>, not a stage.
/// </summary>
public static class WorkOrderStages
{
    public const string Requested = "Requested";
    public const string Approved = "Approved";
    public const string Scheduled = "Scheduled";
    public const string InShop = "InShop";
    public const string QaCheck = "QaCheck";
    public const string Closed = "Closed";
    public const string Cancelled = "Cancelled";

    /// <summary>The stages in order. Cancelled is not part of the flow.</summary>
    public static readonly IReadOnlyList<string> Flow = [Requested, Approved, Scheduled, InShop, QaCheck, Closed];

    /// <summary>Not closed and not cancelled.</summary>
    public static readonly IReadOnlyList<string> Open = [Requested, Approved, Scheduled, InShop, QaCheck];

    /// <summary>The vehicle is physically at the workshop: blocked for assignments until the work order closes.</summary>
    public static readonly IReadOnlyList<string> InWorkshop = [InShop, QaCheck];

    /// <summary>SQL list of <see cref="Open"/> for <c>Status IN (…)</c>.</summary>
    public const string SqlOpen = "N'Requested', N'Approved', N'Scheduled', N'InShop', N'QaCheck'";

    /// <summary>SQL list of <see cref="InWorkshop"/> for <c>Status IN (…)</c>.</summary>
    public const string SqlInWorkshop = "N'InShop', N'QaCheck'";

    public static bool IsKnown(string? stage) =>
        stage is not null && (Flow.Contains(stage) || stage == Cancelled);

    public static bool IsOpen(string? stage) => stage is not null && Open.Contains(stage);

    public static bool IsInWorkshop(string? stage) => stage is not null && InWorkshop.Contains(stage);

    public static int IndexOf(string stage)
    {
        for (var i = 0; i < Flow.Count; i++)
            if (Flow[i] == stage) return i;
        return -1;
    }

    /// <summary>The next stage, or null at Closed / Cancelled.</summary>
    public static string? Next(string stage)
    {
        var i = IndexOf(stage);
        return i >= 0 && i < Flow.Count - 1 ? Flow[i + 1] : null;
    }

    /// <summary>The previous stage, or null at Requested, Closed and Cancelled (a closed work order is final).</summary>
    public static string? Previous(string stage)
    {
        var i = IndexOf(stage);
        return i > 0 && stage != Closed ? Flow[i - 1] : null;
    }

    public static string Label(string stage) => stage switch
    {
        Requested => "Requested",
        Approved => "Approved",
        Scheduled => "Scheduled",
        InShop => "In shop",
        QaCheck => "QA check",
        Closed => "Closed",
        Cancelled => "Cancelled",
        _ => stage
    };

    /// <summary>
    /// Maps a status of the old lifecycle (Draft/Open/Assigned/InProgress/WaitingParts/Completed/Closed/Cancelled)
    /// to its stage. Used by the migration and by the old <c>PUT /WorkOrders/{id}/status</c> endpoint.
    /// </summary>
    public static string? FromLegacy(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return null;
        var s = status.Trim();
        if (IsKnown(s)) return s;
        return s.ToLowerInvariant() switch
        {
            "draft" or "open" or "pending" or "requested" => Requested,
            "approved" => Approved,
            "assigned" or "scheduled" => Scheduled,
            "inprogress" or "in_progress" or "waitingparts" or "waiting_parts" or "inshop" => InShop,
            "completed" or "qacheck" or "qa" => QaCheck,
            "closed" => Closed,
            "cancelled" or "canceled" => Cancelled,
            _ => null
        };
    }
}
