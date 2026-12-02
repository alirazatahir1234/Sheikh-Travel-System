namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

/// <summary>
/// Which fields can change in which stage. A closed or cancelled work order is final. The estimate is fixed once
/// approved (move the work order back to Requested to change it); the slot and workshop are fixed once the
/// vehicle is in the shop; QA is filled in at the QA check.
/// </summary>
public static class WorkOrderEditRules
{
    public static string? Problem(string stage, SaveWorkOrderPlanDto p)
    {
        if (!WorkOrderStages.IsOpen(stage))
            return "This work order is closed and can no longer change.";

        var i = WorkOrderStages.IndexOf(stage);
        var inShop = WorkOrderStages.IndexOf(WorkOrderStages.InShop);
        var qa = WorkOrderStages.IndexOf(WorkOrderStages.QaCheck);

        if ((p.EstimateLabour is not null || p.EstimateParts is not null) && stage != WorkOrderStages.Requested)
            return "The estimate is approved. Move the work order back to Requested to change it.";
        if (p.EstimateLabour < 0 || p.EstimateParts < 0)
            return "An estimate cannot be negative.";

        if ((p.WorkshopId is not null || p.SlotStart is not null || p.SlotEnd is not null) && i >= inShop)
            return "The vehicle is already in the shop: the workshop and slot can no longer change.";
        if (p.SlotStart is not null && p.SlotEnd is not null && p.SlotEnd <= p.SlotStart)
            return "The slot must end after it starts.";

        if (p.OdometerIn is not null && i > inShop)
            return "Odometer in was recorded at check-in and can no longer change.";
        if (p.OdometerIn is < 0 || p.OdometerOut is < 0)
            return "An odometer reading cannot be negative.";
        if (p.OdometerOut is not null && i < inShop)
            return "Odometer out is recorded once the vehicle is in the shop.";

        if (p.WaitingParts is not null && stage != WorkOrderStages.InShop)
            return "Waiting for parts can only be set while the vehicle is in the shop.";

        if ((p.RoadTestPassed is not null || p.WorkChecked is not null) && i != qa)
            return "The QA checklist is filled in at the QA check.";

        if (p.TripsAcknowledged is not null && i >= inShop)
            return "Trips are checked before the vehicle goes into the shop.";

        if (p.Priority is not null && !WorkOrderValidation.IsValidPriority(p.Priority))
            return "Priority is invalid.";
        if (p.Notes is { Length: > WorkOrderValidation.NotesMaxLength })
            return $"Notes cannot exceed {WorkOrderValidation.NotesMaxLength} characters.";

        return null;
    }

    /// <summary>Lines can be added or removed while the work order is open and before QA has started closing it.</summary>
    public static string? LineProblem(string stage) =>
        WorkOrderStages.IsOpen(stage) ? null : "This work order is closed and can no longer change.";

    public static readonly IReadOnlyList<string> FileKinds = ["CheckIn", "Invoice", "Other"];
}
