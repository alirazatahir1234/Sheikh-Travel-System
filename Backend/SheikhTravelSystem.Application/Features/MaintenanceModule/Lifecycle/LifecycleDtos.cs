namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

// ── Work order board (design screen 4) ────────────────────────────────────────────────────────────────

/// <summary>One step of the stage bar. <c>State</c>: Done | Current | Next.</summary>
public sealed record WorkOrderStageStepDto(string Stage, string Label, string State, DateTime? At);

/// <summary><c>Type</c>: Labour | Part.</summary>
public sealed record WorkOrderLineDto(
    int Id,
    string Type,
    string Description,
    decimal Quantity,
    decimal UnitCost,
    decimal Amount,
    int? PartId,
    string? PartNumber,
    int? StockLeft,
    string? TechnicianName,
    DateTime CreatedAt);

/// <summary><c>Kind</c>: CheckIn | Invoice | Other.</summary>
public sealed record WorkOrderFileDto(int Id, string Kind, string FileName, string Url, DateTime UploadedAt);

/// <summary><c>Type</c>: Request | Schedule | Inspection | Prediction.</summary>
public sealed record WorkOrderLinkDto(int Id, string Type, int RefId, string Title, string? Detail);

public sealed record AffectedTripDto(
    int TripId,
    string TripNumber,
    string TripName,
    DateTime PlannedStart,
    DateTime? PlannedEnd,
    string? DriverName);

public sealed record WorkOrderActivityDto(DateTime At, string Actor, string Action, string? Detail);

public sealed record WorkOrderBoardDto(
    int Id,
    string WorkOrderNumber,
    string Stage,
    string? Priority,
    string? MaintenanceType,
    int VehicleId,
    string Plate,
    string? VehicleName,
    string? Model,
    decimal CurrentMileage,
    int? RequestId,
    string? RequestNumber,
    string? ServiceTypeName,
    string? Notes,
    string CurrencyCode,
    decimal EstimateLabour,
    decimal EstimateParts,
    decimal EstimateTotal,
    decimal LabourTotal,
    decimal PartsTotal,
    decimal Total,
    decimal? ApprovalLimit,
    bool NeedsSecondApproval,
    string? ApprovedByName,
    DateTime? ApprovedAt,
    string? SecondApprovedByName,
    DateTime? SecondApprovedAt,
    int? WorkshopId,
    string? WorkshopName,
    int? TechnicianId,
    string? TechnicianName,
    DateTime? SlotStart,
    DateTime? SlotEnd,
    decimal? OdometerIn,
    decimal? OdometerOut,
    bool WaitingParts,
    bool TripsAcknowledged,
    bool RoadTestPassed,
    bool WorkChecked,
    IReadOnlyList<WorkOrderStageStepDto> Steps,
    string? NextStage,
    IReadOnlyList<string> MissingForNext,
    string? PreviousStage,
    bool CanCancel,
    IReadOnlyList<WorkOrderLineDto> Lines,
    IReadOnlyList<WorkOrderFileDto> Files,
    IReadOnlyList<WorkOrderLinkDto> Links,
    IReadOnlyList<AffectedTripDto> TripsInSlot,
    IReadOnlyList<WorkOrderActivityDto> Activity,
    DateTime CreatedAt,
    DateTime? ClosedAt,
    string? CancelReason);

/// <summary>A partial update: a null field is left as it is.</summary>
public sealed record SaveWorkOrderPlanDto(
    int? WorkshopId = null,
    int? TechnicianId = null,
    DateTime? SlotStart = null,
    DateTime? SlotEnd = null,
    decimal? OdometerIn = null,
    decimal? OdometerOut = null,
    bool? WaitingParts = null,
    bool? TripsAcknowledged = null,
    decimal? EstimateLabour = null,
    decimal? EstimateParts = null,
    string? Priority = null,
    string? Notes = null,
    bool? RoadTestPassed = null,
    bool? WorkChecked = null);

/// <summary><c>Type</c>: Labour | Part. A part line takes its price from the part and takes it out of stock.</summary>
public sealed record AddWorkOrderLineDto(
    string Type,
    string? Description,
    decimal Quantity,
    decimal? UnitCost,
    int? PartId,
    string? TechnicianName = null);

public sealed record WorkOrderMoveDto(string? Reason);

// ── Command center (design screen 1) ─────────────────────────────────────────────────────────────────

/// <summary>
/// One row of the "Needs attention" queue. <c>Source</c>: FaultCode | Prediction | Inspection | PmDue |
/// DriverReport | Request. <c>Severity</c>: Critical | High | Medium | Low. <c>Action</c>: CreateWorkOrder |
/// Schedule | Review | Open.
/// </summary>
public sealed record AttentionItemDto(
    string Key,
    string Source,
    int VehicleId,
    string Plate,
    string? Model,
    string Title,
    string? Detail,
    string Severity,
    DateTime RaisedAt,
    string Action,
    int? ReferenceId,
    int? WorkOrderId);

public sealed record CommandCenterKpisDto(
    int TotalVehicles,
    decimal? UptimePct30d,
    int OutOfService,
    string? OutOfServiceNote,
    decimal? PmCompliancePct,
    int PmOverdue,
    int PmDueSoon,
    int OpenWorkOrders,
    int WaitingParts,
    decimal SpendThisMonth,
    decimal? MonthlyBudget,
    decimal? CostPerKm90d);

public sealed record WorkshopNowDto(
    int WorkOrderId,
    string WorkOrderNumber,
    int VehicleId,
    string Plate,
    string? Model,
    string? ServiceTypeName,
    string? WorkshopName,
    string Stage,
    bool WaitingParts,
    DateTime? SlotEnd);

public sealed record DueTaskDto(
    int ScheduleId,
    int VehicleId,
    string Plate,
    string Task,
    string Status,
    string DueText,
    DateTime? DueDate,
    decimal? DueKm,
    int? OpenWorkOrderId);

public sealed record SpendBySystemDto(string Name, decimal Amount);

public sealed record PipelineStageDto(string Stage, string Label, int Count);

public sealed record MaintenanceCommandCenterDto(
    string CurrencyCode,
    CommandCenterKpisDto Kpis,
    IReadOnlyList<AttentionItemDto> Attention,
    IReadOnlyList<WorkshopNowDto> InWorkshop,
    IReadOnlyList<DueTaskDto> DueSoon,
    IReadOnlyList<SpendBySystemDto> SpendBySystem,
    IReadOnlyList<PipelineStageDto> Pipeline,
    int ClosedThisMonth,
    decimal ClosedThisMonthAmount);

// ── Settings ──────────────────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Per-company maintenance settings. Every estimate needs one approval; above <c>ApprovalLimit</c> a second,
/// different person must approve too (blank = no second approval). <c>CurrencyCode</c> is the company's and read-only here.
/// </summary>
public sealed record MaintenanceSettingsDto(
    string CurrencyCode,
    decimal? ApprovalLimit,
    decimal? MonthlyBudget,
    bool AutoDraftWorkOrders);

public sealed record SaveMaintenanceSettingsDto(decimal? ApprovalLimit, decimal? MonthlyBudget, bool AutoDraftWorkOrders);

// ── Service programs (design screen 5) ───────────────────────────────────────────────────────────────

public sealed record ServiceProgramTaskDto(
    int Id,
    string Name,
    decimal? EveryKm,
    int? EveryMonths,
    decimal? EveryEngineHours,
    decimal? DueSoonKm,
    int? DueSoonDays,
    string? PartsKit,
    string? Note);

public sealed record ServiceProgramVehicleDto(
    int VehicleId,
    string Plate,
    string? Model,
    string? NextTask,
    string Status,
    string DueText,
    int ProgressPct,
    int? ScheduleId,
    int? OpenWorkOrderId);

public sealed record ServiceProgramSummaryDto(
    int Id,
    string Name,
    string? Description,
    int TaskCount,
    int VehicleCount,
    decimal? CompliancePct,
    int DueSoonCount,
    int OverdueCount);

public sealed record ServiceProgramDetailDto(
    int Id,
    string Name,
    string? Description,
    decimal? CompliancePct,
    IReadOnlyList<ServiceProgramTaskDto> Tasks,
    IReadOnlyList<ServiceProgramVehicleDto> Vehicles);

public sealed record SaveServiceProgramTaskDto(
    int? Id,
    string Name,
    decimal? EveryKm,
    int? EveryMonths,
    decimal? EveryEngineHours,
    decimal? DueSoonKm,
    int? DueSoonDays,
    string? PartsKit,
    string? Note);

public sealed record SaveServiceProgramDto(
    string Name,
    string? Description,
    IReadOnlyList<SaveServiceProgramTaskDto> Tasks);

/// <summary>When the vehicle last had each task done, so the first due point is right. Optional.</summary>
public sealed record AttachProgramVehiclesDto(IReadOnlyList<int> VehicleIds);
