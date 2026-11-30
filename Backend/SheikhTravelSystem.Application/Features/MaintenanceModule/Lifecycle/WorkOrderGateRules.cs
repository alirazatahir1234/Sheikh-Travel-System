using System.Globalization;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

/// <summary>Everything a stage gate looks at, read from the work order and its lines, files and trips.</summary>
public sealed record WorkOrderGateFacts(
    string CurrencyCode,
    decimal EstimateTotal,
    string? ApprovedBy,
    string? SecondApprovedBy,
    decimal? ApprovalLimit,
    int? WorkshopId,
    DateTime? SlotStart,
    DateTime? SlotEnd,
    int TripsInSlot,
    bool TripsAcknowledged,
    int? TechnicianId,
    decimal? OdometerIn,
    int CheckInPhotos,
    int LineCount,
    decimal? OdometerOut,
    bool WaitingParts,
    bool RoadTestPassed,
    bool QaChecklistDone,
    int InvoiceFiles);

/// <summary>
/// The gate in front of each stage (design screen 4): what must be true to move a work order into that stage.
/// An empty list means the move is allowed. The messages are shown to the person as they are.
/// </summary>
public static class WorkOrderGateRules
{
    public static IReadOnlyList<string> MissingFor(string targetStage, WorkOrderGateFacts f)
    {
        var missing = new List<string>();
        switch (targetStage)
        {
            case WorkOrderStages.Approved:
                if (f.EstimateTotal <= 0)
                    missing.Add("Add an estimate (labour or parts).");
                if (string.IsNullOrWhiteSpace(f.ApprovedBy))
                    missing.Add("An approver must approve the estimate.");
                else if (NeedsSecondApproval(f.EstimateTotal, f.ApprovalLimit) && string.IsNullOrWhiteSpace(f.SecondApprovedBy))
                    missing.Add($"The estimate is above the approval limit of {Money(f.ApprovalLimit!.Value, f.CurrencyCode)}: a second approver is needed.");
                break;

            case WorkOrderStages.Scheduled:
                if (f.WorkshopId is null or <= 0)
                    missing.Add("Choose a workshop.");
                if (f.SlotStart is null || f.SlotEnd is null)
                    missing.Add("Book a time slot.");
                else if (f.SlotEnd <= f.SlotStart)
                    missing.Add("The slot must end after it starts.");
                if (f.TripsInSlot > 0 && !f.TripsAcknowledged)
                    missing.Add(f.TripsInSlot == 1
                        ? "1 trip uses this vehicle in the slot: reassign it or confirm."
                        : $"{f.TripsInSlot} trips use this vehicle in the slot: reassign them or confirm.");
                break;

            case WorkOrderStages.InShop:
                if (f.TechnicianId is null or <= 0)
                    missing.Add("Assign a technician.");
                if (f.OdometerIn is null or <= 0)
                    missing.Add("Record the odometer at check-in.");
                if (f.CheckInPhotos <= 0)
                    missing.Add("Add at least one check-in photo.");
                break;

            case WorkOrderStages.QaCheck:
                if (f.LineCount <= 0)
                    missing.Add("Post the parts and labour used.");
                if (f.OdometerOut is null or <= 0)
                    missing.Add("Record the odometer out.");
                else if (f.OdometerIn is > 0 && f.OdometerOut < f.OdometerIn)
                    missing.Add("Odometer out cannot be lower than odometer in.");
                if (f.WaitingParts)
                    missing.Add("Parts are still awaited.");
                break;

            case WorkOrderStages.Closed:
                if (!f.RoadTestPassed)
                    missing.Add("Pass the road test.");
                if (!f.QaChecklistDone)
                    missing.Add("Tick every item of the QA checklist.");
                if (f.InvoiceFiles <= 0)
                    missing.Add("Attach the invoice or parts slip.");
                break;
        }

        return missing;
    }

    /// <summary>A second, different approver is needed only when a limit is set and the estimate is above it.</summary>
    public static bool NeedsSecondApproval(decimal estimateTotal, decimal? approvalLimit) =>
        approvalLimit is > 0 && estimateTotal > approvalLimit.Value;

    /// <summary>Whether a move from <paramref name="from"/> to <paramref name="to"/> is one step forward.</summary>
    public static bool IsOneStepForward(string from, string to) => WorkOrderStages.Next(from) == to;

    /// <summary>Whether a move from <paramref name="from"/> to <paramref name="to"/> is one step back.</summary>
    public static bool IsOneStepBack(string from, string to) => WorkOrderStages.Previous(from) == to;

    public static string Money(decimal amount, string currencyCode) =>
        string.IsNullOrWhiteSpace(currencyCode)
            ? amount.ToString("#,0.##", CultureInfo.InvariantCulture)
            : $"{currencyCode} {amount.ToString("#,0.##", CultureInfo.InvariantCulture)}";
}
