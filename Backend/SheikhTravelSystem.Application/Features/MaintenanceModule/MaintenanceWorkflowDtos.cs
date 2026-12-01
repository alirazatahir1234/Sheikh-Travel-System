namespace SheikhTravelSystem.Application.Features.MaintenanceModule;

// SG-25 maintenance v2 (Fleet v2 "Service" screens). Every count states its window in the DTO name or doc.

/// <summary>Command center: one call, one source of truth for every card on the overview.</summary>
public record MaintenanceOverviewDto(
    string? CurrencyCode,
    DateTime WindowFromUtc,
    DateTime WindowToUtc,
    MaintenanceOverviewKpisDto Kpis,
    IReadOnlyList<MaintenanceIssueDto> Issues,
    IReadOnlyList<MaintenancePipelineStageDto> Pipeline,
    IReadOnlyList<MaintenanceInShopDto> InShop,
    IReadOnlyList<MaintenanceDueItemDto> DueNext7Days,
    IReadOnlyList<MaintenanceSpendByCategoryDto> SpendByCategory,
    DateTime GeneratedAtUtc);

/// <summary>
/// "Now" counts are current state; Spend* are for the requested window (default: this calendar month)
/// and the window before it of the same length.
/// </summary>
public record MaintenanceOverviewKpisDto(
    int ActiveVehicles,
    int OutOfServiceNow,
    int ActiveSchedulesNow,
    int OverdueSchedulesNow,
    int DueSoonSchedulesNow,
    decimal? PmCompliancePctNow,
    int OpenWorkOrdersNow,
    int WaitingPartsNow,
    int PendingRequestsNow,
    decimal SpendInWindow,
    decimal SpendPreviousWindow,
    int PredictedNext30Days);

/// <summary>One row of the "Needs attention" queue. Source: Request | Alert | Schedule | Prediction | Inspection.</summary>
public record MaintenanceIssueDto(
    string Key,
    string Source,
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    string Title,
    string? Detail,
    string Severity,
    DateTime? RaisedAt,
    int? ReferenceId,
    string Action);

public record MaintenancePipelineStageDto(string Stage, string Label, int Count, string Note);

public record MaintenanceInShopDto(
    int WorkOrderId,
    string WorkOrderNumber,
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    string? ServiceTypeName,
    string? WorkshopName,
    string Status,
    DateTime? EstimatedCompletionDate);

public record MaintenanceDueItemDto(
    int ScheduleId,
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    string ServiceTypeName,
    string Status,
    DateTime? NextDueDate,
    decimal? NextDueMileage,
    decimal CurrentMileage);

public record MaintenanceSpendByCategoryDto(string Category, decimal Amount);

/// <summary>Predictions screen: alerts, a per-vehicle component matrix and which signals the model could use.</summary>
public record MaintenancePredictionsDto(
    IReadOnlyList<PredictiveMaintenanceAlertDto> Predictions,
    IReadOnlyList<VehicleComponentHealthDto> Vehicles,
    PredictionSignalCoverageDto Coverage,
    DateTime GeneratedAtUtc);

/// <summary>Remaining life per component in percent (100 = new). Null = no prediction inside the planning horizon.</summary>
public record VehicleComponentHealthDto(
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    decimal CurrentMileage,
    decimal? AvgDailyKm,
    bool HasTracker,
    int? HealthScore,
    int? OilRemainingPct,
    int? TireRemainingPct,
    int? EngineRemainingPct,
    int? WorstScheduleRemainingPct);

public record PredictionSignalCoverageDto(
    int TotalVehicles,
    int WithTracker,
    int WithFuelLogsLast90Days,
    int WithServiceHistory,
    int WithOilChangeHistory);

/// <summary>Vehicle maintenance profile (Fleet v2 vehicle → Maintenance).</summary>
public record VehicleMaintenanceProfileDto(
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    string? Make,
    string? Model,
    int? Year,
    string? VehicleCode,
    string VehicleStatus,
    decimal CurrentMileage,
    decimal? CurrentEngineHours,
    string? DriverName,
    string? BranchName,
    string? CurrencyCode,
    int? HealthScore,
    IReadOnlyList<PredictiveMaintenanceAlertDto> Predictions,
    IReadOnlyList<VehicleScheduleDto> Schedules,
    IReadOnlyList<WorkOrderListItemDto> OpenWorkOrders,
    IReadOnlyList<VehicleMaintenanceEventDto> Timeline,
    VehicleMaintenanceCostDto Cost);

public record VehicleScheduleDto(
    int Id,
    string ServiceTypeName,
    string IntervalType,
    int IntervalValue,
    DateTime? LastServiceDate,
    decimal? LastServiceMileage,
    DateTime? NextDueDate,
    decimal? NextDueMileage,
    decimal? NextDueEngineHours,
    string Status,
    string Priority,
    int? ProgramId,
    string? ProgramName);

/// <summary>Kind: WorkOrder | Request | Alert | Inspection | Record.</summary>
public record VehicleMaintenanceEventDto(
    string Kind,
    string Title,
    string? Detail,
    DateTime OccurredAt,
    int? ReferenceId,
    decimal? Amount,
    string? Status);

/// <summary>Lifetime (all time) and last-90-days work order + legacy record cost.</summary>
public record VehicleMaintenanceCostDto(
    decimal Lifetime,
    decimal Preventive,
    decimal Unplanned,
    decimal Last90Days,
    decimal? CostPerKm,
    IReadOnlyList<MaintenanceSpendByCategoryDto> ByCategory);

/// <summary>Everything the work order drawer needs beyond the classic detail: gates, lines, check-in/out, QA.</summary>
public record WorkOrderWorkflowDto(
    int Id,
    string WorkOrderNumber,
    string Status,
    string? NextStatus,
    IReadOnlyList<string> MissingForNext,
    DateTime? ApprovedAt,
    string? ApprovedBy,
    DateTime? StartDate,
    DateTime? EstimatedCompletionDate,
    decimal? OdometerIn,
    decimal? OdometerOut,
    DateTime? CheckedInAt,
    bool QaRoadTestPassed,
    bool QaInvoiceAttached,
    DateTime? CompletedAt,
    DateTime? ClosedAt,
    decimal VehicleMileage,
    string? CurrencyCode,
    IReadOnlyList<WorkOrderItemDto> Items,
    IReadOnlyList<WorkOrderLinkedIssueDto> LinkedIssues);

/// <summary>ItemType: Labor | Part | Other. Part lines here are parts not drawn from stock (stock parts use PartUsage).</summary>
public record WorkOrderItemDto(
    int Id,
    string ItemType,
    string Description,
    decimal Quantity,
    decimal UnitCost,
    decimal TotalCost,
    DateTime CreatedAt);

/// <summary>Kind: Request | Schedule.</summary>
public record WorkOrderLinkedIssueDto(string Kind, int Id, string Title, string? Detail);

public record AddWorkOrderItemDto(string ItemType, string Description, decimal Quantity, decimal UnitCost);

/// <summary>Null fields are left unchanged.</summary>
public record UpdateWorkOrderWorkflowDto(
    decimal? OdometerIn,
    decimal? OdometerOut,
    DateTime? StartDate,
    DateTime? EstimatedCompletionDate,
    bool? QaRoadTestPassed,
    bool? QaInvoiceAttached);

/// <summary>A reusable PM checklist. Each task fires on whichever interval comes first.</summary>
public record MaintenanceProgramDto(
    int Id,
    string Name,
    string? Description,
    bool AutoDraftWorkOrders,
    int VehicleCount,
    int OverdueNow,
    int DueSoonNow,
    decimal? CompliancePctNow,
    IReadOnlyList<MaintenanceProgramTaskDto> Tasks);

public record MaintenanceProgramTaskDto(
    int Id,
    string ServiceTypeName,
    int? IntervalKm,
    int? IntervalDays,
    int? IntervalEngineHours,
    string Priority);

public record MaintenanceProgramVehicleDto(
    int VehicleId,
    string? VehicleName,
    string? VehicleRegistration,
    string? NextTask,
    string Status,
    DateTime? NextDueDate,
    decimal? NextDueMileage,
    decimal CurrentMileage,
    int? ScheduleId);

public record MaintenanceProgramDetailDto(
    MaintenanceProgramDto Program,
    IReadOnlyList<MaintenanceProgramVehicleDto> Vehicles);

public record SaveMaintenanceProgramDto(
    string Name,
    string? Description,
    bool AutoDraftWorkOrders,
    IReadOnlyList<SaveMaintenanceProgramTaskDto> Tasks);

public record SaveMaintenanceProgramTaskDto(
    string ServiceTypeName,
    int? IntervalKm,
    int? IntervalDays,
    int? IntervalEngineHours,
    string? Priority);

public record AttachMaintenanceProgramDto(IReadOnlyList<int> VehicleIds);

public record AttachMaintenanceProgramResultDto(int VehiclesAttached, int SchedulesCreated, int SchedulesAlreadyPresent);
