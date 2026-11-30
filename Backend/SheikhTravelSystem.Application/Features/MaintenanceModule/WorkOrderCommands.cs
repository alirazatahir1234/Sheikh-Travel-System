using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using Lifecycle = SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule;

public record CreateWorkOrderCommand(CreateWorkOrderDto Body) : IRequest<ApiResponse<int>>;

public record UpdateWorkOrderStatusCommand(int Id, UpdateWorkOrderStatusDto Body) : IRequest<ApiResponse<bool>>;

public record UpdateWorkOrderCommand(int Id, UpdateWorkOrderDto Body) : IRequest<ApiResponse<bool>>;

public class CreateWorkOrderCommandValidator : AbstractValidator<CreateWorkOrderCommand>
{
    public CreateWorkOrderCommandValidator()
    {
        RuleFor(x => x.Body.VehicleId)
            .GreaterThan(0)
            .WithMessage("Please select a vehicle.");

        RuleFor(x => x.Body.ServiceTypeName)
            .Must(s => !string.IsNullOrWhiteSpace(s))
            .WithMessage("Select at least one service item.");

        RuleFor(x => x.Body.Priority)
            .Must(WorkOrderValidation.IsValidPriority)
            .When(x => !string.IsNullOrWhiteSpace(x.Body.Priority))
            .WithMessage("Priority is invalid.");

        RuleFor(x => x.Body.MaintenanceType)
            .Must(WorkOrderValidation.IsValidMaintenanceType)
            .When(x => !string.IsNullOrWhiteSpace(x.Body.MaintenanceType))
            .WithMessage("Maintenance type is invalid.");

        RuleFor(x => x.Body.LaborCost)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Labor cost cannot be negative.")
            .LessThanOrEqualTo(WorkOrderValidation.MaxCost)
            .WithMessage($"Labor cost cannot exceed {WorkOrderValidation.MaxCost:N2}.");

        RuleFor(x => x.Body.PartsCost)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Parts cost cannot be negative.")
            .LessThanOrEqualTo(WorkOrderValidation.MaxCost)
            .WithMessage($"Parts cost cannot exceed {WorkOrderValidation.MaxCost:N2}.");

        RuleFor(x => x.Body.Notes)
            .MaximumLength(WorkOrderValidation.NotesMaxLength)
            .WithMessage($"Notes cannot exceed {WorkOrderValidation.NotesMaxLength} characters.");

        RuleFor(x => x.Body)
            .Must(b => WorkOrderValidation.IsValidDateRange(b.StartDate, b.EstimatedCompletionDate))
            .WithMessage("Estimated completion must be on or after the start date.");

        RuleFor(x => x.Body)
            .Must(b => !string.Equals(b.MaintenanceType, "Emergency", StringComparison.OrdinalIgnoreCase) || b.StartDate.HasValue)
            .WithMessage("Start date is required for emergency work orders.");
    }
}

public class CreateWorkOrderCommandHandler(IMaintenanceModuleRepository maintenanceModuleRepository)
    : IRequestHandler<CreateWorkOrderCommand, ApiResponse<int>>
{
    public Task<ApiResponse<int>> Handle(CreateWorkOrderCommand request, CancellationToken cancellationToken)
        => maintenanceModuleRepository.CreateWorkOrderAsync(request, cancellationToken);
}

/// <summary>
/// The old status endpoint (ERP list, mobile app) goes through the same stage gates: one stage at a time,
/// forward or back, or cancel. Old status names (InProgress, Completed…) are mapped to the stages.
/// </summary>
public class UpdateWorkOrderStatusCommandHandler(
    IWorkOrderLifecycleRepository lifecycle, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<UpdateWorkOrderStatusCommand, ApiResponse<bool>>
{
    public Task<ApiResponse<bool>> Handle(UpdateWorkOrderStatusCommand request, CancellationToken cancellationToken)
        => WorkOrderStatusMove.ApplyAsync(lifecycle, tenantContext.GetRequiredTenantId(), currentUser.UserId,
            request.Id, request.Body.Status, request.Body.TechnicianNotes, cancellationToken);
}

public class UpdateWorkOrderCommandHandler(
    IMaintenanceModuleRepository maintenanceModuleRepository, IWorkOrderLifecycleRepository lifecycle,
    ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<UpdateWorkOrderCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateWorkOrderCommand request, CancellationToken cancellationToken)
    {
        var saved = await maintenanceModuleRepository.UpdateWorkOrderAsync(request, cancellationToken);
        if (!saved.Success || string.IsNullOrWhiteSpace(request.Body.Status)) return saved;
        return await WorkOrderStatusMove.ApplyAsync(lifecycle, tenantContext.GetRequiredTenantId(), currentUser.UserId,
            request.Id, request.Body.Status, null, cancellationToken);
    }
}

public static class WorkOrderStatusMove
{
    public static async Task<ApiResponse<bool>> ApplyAsync(
        IWorkOrderLifecycleRepository lifecycle, int tenantId, int? userId, int id, string status, string? note, CancellationToken ct)
    {
        var board = await lifecycle.GetBoardAsync(tenantId, id, ct) ?? throw new NotFoundException("WorkOrder", id);
        var target = Lifecycle.WorkOrderStages.FromLegacy(status)
            ?? throw new ConflictException($"Unknown work order status {status}.");
        if (target == board.Stage) return ApiResponse<bool>.SuccessResponse(true);

        StageMoveResult result;
        if (target == Lifecycle.WorkOrderStages.Cancelled)
            result = await lifecycle.CancelAsync(tenantId, id, string.IsNullOrWhiteSpace(note) ? "Cancelled" : note.Trim(), userId, ct);
        else if (Lifecycle.WorkOrderGateRules.IsOneStepForward(board.Stage, target))
            result = await lifecycle.AdvanceAsync(tenantId, id, userId, ct);
        else if (Lifecycle.WorkOrderGateRules.IsOneStepBack(board.Stage, target))
            result = await lifecycle.MoveBackAsync(tenantId, id, note, userId, ct);
        else
            return ApiResponse<bool>.FailResponse(board.NextStage is null
                ? "This work order cannot move on."
                : $"Move one stage at a time: next is {Lifecycle.WorkOrderStages.Label(board.NextStage)}.", null, Lifecycle.LifecycleResponses.GateCode);

        return result.Moved
            ? ApiResponse<bool>.SuccessResponse(true)
            : ApiResponse<bool>.FailResponse(result.Message ?? "This move is not allowed.", result.Missing.ToList(), Lifecycle.LifecycleResponses.GateCode);
    }
}
