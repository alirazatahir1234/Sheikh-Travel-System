namespace SheikhTravelSystem.Application.Features.Assignments;

public static class AssignmentValidation
{
    /// <summary>
    /// Stored status of a new assignment. Only an explicit approval request parks it in PendingApproval;
    /// otherwise it is Active when the start has passed and Scheduled when it is still ahead. Every
    /// "current driver" lookup (vehicle detail, driver roster, driver app) reads stored Active rows only,
    /// so the type of assignment must never leave a created row short of Active.
    /// </summary>
    public static string ResolveInitialStatus(DateTime startDateUtc, bool requiresApproval)
    {
        if (requiresApproval)
            return "PendingApproval";

        return ResolveApprovedStatus(startDateUtc);
    }

    /// <summary>Status an approved (or newly created, non-pending) assignment takes for its start time.</summary>
    public static string ResolveApprovedStatus(DateTime startDateUtc)
        => startDateUtc > DateTime.UtcNow ? "Scheduled" : "Active";

    public static bool IsOpenStatus(string status)
        => status is "Active" or "Scheduled" or "PendingApproval" or "Assigned";
}
