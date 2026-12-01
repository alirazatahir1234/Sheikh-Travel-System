using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule;

// SG-25 maintenance v2 — queries and commands for the Fleet v2 "Service" screens.
// Handlers stay thin: validation runs in the FluentValidation behaviour, SQL lives in Infrastructure.

/* ---------------------------------- queries ---------------------------------- */

/// <summary>Overview. <paramref name="From"/>/<paramref name="To"/> are the spend window (UTC); both or neither.</summary>
public record GetMaintenanceOverviewQuery(DateTime? From = null, DateTime? To = null)
    : IRequest<ApiResponse<MaintenanceOverviewDto>>;

public class GetMaintenanceOverviewQueryValidator : AbstractValidator<GetMaintenanceOverviewQuery>
{
    public GetMaintenanceOverviewQueryValidator()
    {
        RuleFor(x => x).Must(q => q.From.HasValue == q.To.HasValue)
            .WithMessage("Send both from and to, or neither.");
        RuleFor(x => x).Must(q => !q.From.HasValue || q.To > q.From)
            .WithMessage("'to' must be after 'from'.");
        RuleFor(x => x).Must(q => !q.From.HasValue || (q.To!.Value - q.From!.Value).TotalDays <= 400)
            .WithMessage("The window cannot be longer than 400 days.");
    }
}

public class GetMaintenanceOverviewQueryHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<GetMaintenanceOverviewQuery, ApiResponse<MaintenanceOverviewDto>>
{
    public Task<ApiResponse<MaintenanceOverviewDto>> Handle(GetMaintenanceOverviewQuery request, CancellationToken cancellationToken)
        => repository.GetOverviewAsync(request.From, request.To, cancellationToken);
}

public record GetMaintenancePredictionsQuery : IRequest<ApiResponse<MaintenancePredictionsDto>>;

public class GetMaintenancePredictionsQueryHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<GetMaintenancePredictionsQuery, ApiResponse<MaintenancePredictionsDto>>
{
    public Task<ApiResponse<MaintenancePredictionsDto>> Handle(GetMaintenancePredictionsQuery request, CancellationToken cancellationToken)
        => repository.GetPredictionsAsync(cancellationToken);
}

public record GetVehicleMaintenanceProfileQuery(int VehicleId) : IRequest<ApiResponse<VehicleMaintenanceProfileDto>>;

public class GetVehicleMaintenanceProfileQueryHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<GetVehicleMaintenanceProfileQuery, ApiResponse<VehicleMaintenanceProfileDto>>
{
    public Task<ApiResponse<VehicleMaintenanceProfileDto>> Handle(GetVehicleMaintenanceProfileQuery request, CancellationToken cancellationToken)
        => repository.GetVehicleProfileAsync(request.VehicleId, cancellationToken);
}

public record GetWorkOrderWorkflowQuery(int WorkOrderId) : IRequest<ApiResponse<WorkOrderWorkflowDto>>;

public class GetWorkOrderWorkflowQueryHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<GetWorkOrderWorkflowQuery, ApiResponse<WorkOrderWorkflowDto>>
{
    public Task<ApiResponse<WorkOrderWorkflowDto>> Handle(GetWorkOrderWorkflowQuery request, CancellationToken cancellationToken)
        => repository.GetWorkOrderWorkflowAsync(request.WorkOrderId, cancellationToken);
}

public record ListMaintenanceProgramsQuery : IRequest<ApiResponse<IReadOnlyList<MaintenanceProgramDto>>>;

public class ListMaintenanceProgramsQueryHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<ListMaintenanceProgramsQuery, ApiResponse<IReadOnlyList<MaintenanceProgramDto>>>
{
    public Task<ApiResponse<IReadOnlyList<MaintenanceProgramDto>>> Handle(ListMaintenanceProgramsQuery request, CancellationToken cancellationToken)
        => repository.ListProgramsAsync(cancellationToken);
}

public record GetMaintenanceProgramQuery(int ProgramId) : IRequest<ApiResponse<MaintenanceProgramDetailDto>>;

public class GetMaintenanceProgramQueryHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<GetMaintenanceProgramQuery, ApiResponse<MaintenanceProgramDetailDto>>
{
    public Task<ApiResponse<MaintenanceProgramDetailDto>> Handle(GetMaintenanceProgramQuery request, CancellationToken cancellationToken)
        => repository.GetProgramAsync(request.ProgramId, cancellationToken);
}

/* ---------------------------------- work order workflow ---------------------------------- */

public record ApproveWorkOrderCommand(int Id) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Approve";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => Id;
}

public class ApproveWorkOrderCommandHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<ApproveWorkOrderCommand, ApiResponse<bool>>
{
    public Task<ApiResponse<bool>> Handle(ApproveWorkOrderCommand request, CancellationToken cancellationToken)
        => repository.ApproveWorkOrderAsync(request.Id, cancellationToken);
}

public record UpdateWorkOrderWorkflowCommand(int Id, UpdateWorkOrderWorkflowDto Body) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => Id;
}

public class UpdateWorkOrderWorkflowCommandValidator : AbstractValidator<UpdateWorkOrderWorkflowCommand>
{
    public UpdateWorkOrderWorkflowCommandValidator()
    {
        RuleFor(x => x.Body.OdometerIn).InclusiveBetween(0m, MaintenanceWorkflowRules.MaxOdometerKm)
            .When(x => x.Body.OdometerIn.HasValue).WithMessage("Odometer in must be between 0 and 3,000,000 km.");
        RuleFor(x => x.Body.OdometerOut).InclusiveBetween(0m, MaintenanceWorkflowRules.MaxOdometerKm)
            .When(x => x.Body.OdometerOut.HasValue).WithMessage("Odometer out must be between 0 and 3,000,000 km.");
        RuleFor(x => x.Body).Must(b => !(b.OdometerIn.HasValue && b.OdometerOut.HasValue) || b.OdometerOut >= b.OdometerIn)
            .WithMessage("Odometer out cannot be lower than odometer in.");
        RuleFor(x => x.Body).Must(b => WorkOrderValidation.IsValidDateRange(b.StartDate, b.EstimatedCompletionDate))
            .WithMessage("Estimated completion must be on or after the start time.");
    }
}

public class UpdateWorkOrderWorkflowCommandHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<UpdateWorkOrderWorkflowCommand, ApiResponse<bool>>
{
    public Task<ApiResponse<bool>> Handle(UpdateWorkOrderWorkflowCommand request, CancellationToken cancellationToken)
        => repository.UpdateWorkOrderWorkflowAsync(request.Id, request.Body, cancellationToken);
}

public record AddWorkOrderItemCommand(int WorkOrderId, AddWorkOrderItemDto Body) : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "AddLine";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => WorkOrderId;
}

public class AddWorkOrderItemCommandValidator : AbstractValidator<AddWorkOrderItemCommand>
{
    public AddWorkOrderItemCommandValidator()
    {
        RuleFor(x => x.Body.ItemType).Must(MaintenanceWorkflowRules.IsValidItemType)
            .WithMessage("Line type must be Labor, Part or Other.");
        RuleFor(x => x.Body.Description).NotEmpty().WithMessage("Describe the line.")
            .MaximumLength(500).WithMessage("Description cannot exceed 500 characters.");
        RuleFor(x => x.Body.Quantity).GreaterThan(0).WithMessage("Quantity must be more than 0.")
            .LessThanOrEqualTo(10_000).WithMessage("Quantity cannot exceed 10,000.");
        RuleFor(x => x.Body.UnitCost).GreaterThanOrEqualTo(0).WithMessage("Rate cannot be negative.")
            .LessThanOrEqualTo(WorkOrderValidation.MaxCost).WithMessage($"Rate cannot exceed {WorkOrderValidation.MaxCost:N2}.");
    }
}

public class AddWorkOrderItemCommandHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<AddWorkOrderItemCommand, ApiResponse<int>>
{
    public Task<ApiResponse<int>> Handle(AddWorkOrderItemCommand request, CancellationToken cancellationToken)
        => repository.AddWorkOrderItemAsync(request.WorkOrderId, request.Body, cancellationToken);
}

public record DeleteWorkOrderItemCommand(int WorkOrderId, int ItemId) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "RemoveLine";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => WorkOrderId;
}

public class DeleteWorkOrderItemCommandHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<DeleteWorkOrderItemCommand, ApiResponse<bool>>
{
    public Task<ApiResponse<bool>> Handle(DeleteWorkOrderItemCommand request, CancellationToken cancellationToken)
        => repository.DeleteWorkOrderItemAsync(request.WorkOrderId, request.ItemId, cancellationToken);
}

/* ---------------------------------- service programs ---------------------------------- */

public record CreateMaintenanceProgramCommand(SaveMaintenanceProgramDto Body) : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "Create";
    public string AuditEntityName => "MaintenanceProgram";
    public int? AuditEntityId => null;
}

public record UpdateMaintenanceProgramCommand(int Id, SaveMaintenanceProgramDto Body) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "MaintenanceProgram";
    public int? AuditEntityId => Id;
}

public class CreateMaintenanceProgramCommandValidator : AbstractValidator<CreateMaintenanceProgramCommand>
{
    public CreateMaintenanceProgramCommandValidator() => RuleFor(x => x.Body).SetValidator(new SaveMaintenanceProgramDtoValidator());
}

public class UpdateMaintenanceProgramCommandValidator : AbstractValidator<UpdateMaintenanceProgramCommand>
{
    public UpdateMaintenanceProgramCommandValidator() => RuleFor(x => x.Body).SetValidator(new SaveMaintenanceProgramDtoValidator());
}

public class SaveMaintenanceProgramDtoValidator : AbstractValidator<SaveMaintenanceProgramDto>
{
    public SaveMaintenanceProgramDtoValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name the program.")
            .MaximumLength(150).WithMessage("Name cannot exceed 150 characters.");
        RuleFor(x => x.Description).MaximumLength(500).WithMessage("Description cannot exceed 500 characters.");
        RuleFor(x => x.Tasks).NotEmpty().WithMessage("Add at least one task.")
            .Must(t => t.Count <= 40).WithMessage("A program can have at most 40 tasks.");
        RuleForEach(x => x.Tasks).ChildRules(task =>
        {
            task.RuleFor(t => t.ServiceTypeName).NotEmpty().WithMessage("Each task needs a name.")
                .MaximumLength(150).WithMessage("Task names cannot exceed 150 characters.");
            task.RuleFor(t => t).Must(t => t.IntervalKm.HasValue || t.IntervalDays.HasValue || t.IntervalEngineHours.HasValue)
                .WithMessage("Each task needs at least one interval: km, days or engine hours.");
            task.RuleFor(t => t.IntervalKm).InclusiveBetween(100, 1_000_000).When(t => t.IntervalKm.HasValue)
                .WithMessage("Km interval must be between 100 and 1,000,000.");
            task.RuleFor(t => t.IntervalDays).InclusiveBetween(1, 3_650).When(t => t.IntervalDays.HasValue)
                .WithMessage("Day interval must be between 1 and 3,650.");
            task.RuleFor(t => t.IntervalEngineHours).InclusiveBetween(10, 100_000).When(t => t.IntervalEngineHours.HasValue)
                .WithMessage("Engine-hour interval must be between 10 and 100,000.");
            task.RuleFor(t => t.Priority).Must(p => p is null || WorkOrderValidation.IsValidPriority(p))
                .WithMessage("Priority must be Low, Medium, High or Critical.");
        });
    }
}

public class CreateMaintenanceProgramCommandHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<CreateMaintenanceProgramCommand, ApiResponse<int>>
{
    public Task<ApiResponse<int>> Handle(CreateMaintenanceProgramCommand request, CancellationToken cancellationToken)
        => repository.CreateProgramAsync(request.Body, cancellationToken);
}

public class UpdateMaintenanceProgramCommandHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<UpdateMaintenanceProgramCommand, ApiResponse<bool>>
{
    public Task<ApiResponse<bool>> Handle(UpdateMaintenanceProgramCommand request, CancellationToken cancellationToken)
        => repository.UpdateProgramAsync(request.Id, request.Body, cancellationToken);
}

public record AttachMaintenanceProgramCommand(int ProgramId, AttachMaintenanceProgramDto Body)
    : IRequest<ApiResponse<AttachMaintenanceProgramResultDto>>, IAuditableCommand
{
    public string AuditAction => "Attach";
    public string AuditEntityName => "MaintenanceProgram";
    public int? AuditEntityId => ProgramId;
}

public class AttachMaintenanceProgramCommandValidator : AbstractValidator<AttachMaintenanceProgramCommand>
{
    public AttachMaintenanceProgramCommandValidator()
    {
        RuleFor(x => x.Body.VehicleIds).NotEmpty().WithMessage("Pick at least one vehicle.")
            .Must(v => v.Count <= 500).WithMessage("Attach at most 500 vehicles at a time.");
    }
}

public class AttachMaintenanceProgramCommandHandler(IMaintenanceWorkflowRepository repository)
    : IRequestHandler<AttachMaintenanceProgramCommand, ApiResponse<AttachMaintenanceProgramResultDto>>
{
    public Task<ApiResponse<AttachMaintenanceProgramResultDto>> Handle(AttachMaintenanceProgramCommand request, CancellationToken cancellationToken)
        => repository.AttachProgramAsync(request.ProgramId, request.Body, cancellationToken);
}

/* ---------------------------------- rules ---------------------------------- */

public static class MaintenanceWorkflowRules
{
    public const decimal MaxOdometerKm = 3_000_000m;
    public static readonly string[] ItemTypes = ["Labor", "Part", "Other"];

    public static bool IsValidItemType(string? value) =>
        !string.IsNullOrWhiteSpace(value) && ItemTypes.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string NormalizeItemType(string value) =>
        ItemTypes.First(t => t.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Issue queue severity rank: Critical 4 … Low 1.</summary>
    public static int SeverityRank(string severity) => severity switch
    {
        "Critical" => 4,
        "High" => 3,
        "Medium" => 2,
        _ => 1
    };

    /// <summary>Maintenance alert severity → queue severity.</summary>
    public static string AlertSeverity(string? alertSeverity) => alertSeverity switch
    {
        "Critical" => "Critical",
        "Error" => "High",
        "Warning" => "Medium",
        _ => "Low"
    };

    /// <summary>Prediction severity → queue severity (a prediction is never more than High).</summary>
    public static string PredictionSeverity(string? severity) => severity switch
    {
        "Critical" => "High",
        "Warning" => "Medium",
        _ => "Low"
    };

    /// <summary>Which prediction category a PM service name covers (oil / tyres), or null.</summary>
    public static string? PredictionCategoryFor(string? serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return null;
        if (serviceName.Contains("oil", StringComparison.OrdinalIgnoreCase)) return PredictiveMaintenanceHelper.CategoryOil;
        if (serviceName.Contains("tire", StringComparison.OrdinalIgnoreCase) || serviceName.Contains("tyre", StringComparison.OrdinalIgnoreCase))
            return PredictiveMaintenanceHelper.CategoryTire;
        return null;
    }

    /// <summary>Remaining life from a prediction's ProgressPercent (percent used).</summary>
    public static int? RemainingPct(int? progressPercent) =>
        progressPercent.HasValue ? Math.Clamp(100 - progressPercent.Value, 0, 100) : null;

    /// <summary>Health = the worst remaining component, so one failing part is never averaged away.</summary>
    public static int? HealthScore(params int?[] remaining)
    {
        var values = remaining.Where(r => r.HasValue).Select(r => r!.Value).ToList();
        return values.Count == 0 ? null : values.Min();
    }

    /// <summary>PM compliance = share of active schedules not overdue. Null when there are none.</summary>
    public static decimal? CompliancePct(int active, int overdue) =>
        active <= 0 ? null : Math.Round(100m * (active - Math.Min(overdue, active)) / active, 1);

    /// <summary>Schedule remaining life in percent from its interval and position.</summary>
    public static int? ScheduleRemainingPct(string intervalType, int intervalValue, DateTime? nextDueDate, decimal? nextDueMileage,
        decimal currentMileage, DateTime today)
    {
        if (intervalValue <= 0) return null;
        if (MaintenanceScheduleHelper.IsMileageInterval(intervalType) && nextDueMileage.HasValue)
            return (int)Math.Clamp(Math.Round(100m * (nextDueMileage.Value - currentMileage) / intervalValue), 0m, 100m);
        if (MaintenanceScheduleHelper.IsDateInterval(intervalType) && nextDueDate.HasValue)
        {
            var days = intervalType.StartsWith("Month", StringComparison.OrdinalIgnoreCase) ? intervalValue * 30 : intervalValue;
            return (int)Math.Clamp(Math.Round(100.0 * (nextDueDate.Value.Date - today.Date).TotalDays / days), 0, 100);
        }
        return null;
    }
}
