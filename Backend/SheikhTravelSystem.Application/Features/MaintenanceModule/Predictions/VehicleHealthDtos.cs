using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

/// <summary>One bar of "remaining life" (0–100, or null without data) with a plain note.</summary>
public sealed record ComponentLifeDto(string Component, int? Health, string Note);

/// <summary><c>Kind</c>: WorkOrder | Fault | Inspection | Prediction | Alert.</summary>
public sealed record TimelineItemDto(DateTime At, string Kind, string Title, string? Detail, int? WorkOrderId);

public sealed record VehicleTaskDto(int ScheduleId, string Task, string Every, string LastDone, string NextDue, string Status, int? OpenWorkOrderId);

public sealed record CostSummaryDto(decimal Total, decimal Preventive, decimal Unplanned, decimal Last90Days, IReadOnlyList<SpendBySystemDto> BySystem);

/// <summary><c>Status</c>: Valid | Expiring | Expired.</summary>
public sealed record ComplianceItemDto(string Name, DateTime? ExpiresOn, string Status);

public sealed record VehicleProfileDto(DateTime? WarrantyUntil, decimal? WarrantyKm, decimal? ResaleValue);

public sealed record VehicleHealthDto(
    int VehicleId,
    string Plate,
    string? Model,
    string? VehicleCode,
    string? BranchName,
    string? DriverName,
    decimal Odometer,
    decimal EngineHours,
    decimal? KmPerDay,
    decimal? CostPerKm,
    string CurrencyCode,
    int? Score,
    bool ServiceOverdue,
    bool OutOfService,
    string? ProgramName,
    IReadOnlyList<ComponentLifeDto> Components,
    IReadOnlyList<PredictionDto> Predictions,
    IReadOnlyList<TimelineItemDto> Timeline,
    IReadOnlyList<VehicleTaskDto> Tasks,
    CostSummaryDto Cost,
    VehicleProfileDto Profile,
    IReadOnlyList<ComplianceItemDto> Compliance);

/// <summary>What the repository loads for the health screen besides the prediction facts.</summary>
public sealed record VehicleHealthData(
    string? VehicleCode,
    string? BranchName,
    string? DriverName,
    decimal EngineHours,
    int VehicleStatus,
    string? ProgramName,
    IReadOnlyList<VehicleTaskDto> Tasks,
    IReadOnlyList<TimelineItemDto> Timeline,
    CostSummaryDto Cost,
    VehicleProfileDto Profile,
    IReadOnlyList<ComplianceItemDto> Compliance);
