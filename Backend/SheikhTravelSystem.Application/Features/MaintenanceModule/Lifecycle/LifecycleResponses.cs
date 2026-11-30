using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

/// <summary>Turns a stage move into the response the screens expect: the fresh board, or the gate's missing items.</summary>
public static class LifecycleResponses
{
    public const string GateCode = "STAGE_GATE";

    public static async Task<ApiResponse<WorkOrderBoardDto>> AfterMoveAsync(
        IWorkOrderLifecycleRepository repo, int tenantId, int id, StageMoveResult result, CancellationToken ct)
    {
        if (!result.Found) throw new NotFoundException("WorkOrder", id);
        if (!result.Moved)
            return ApiResponse<WorkOrderBoardDto>.FailResponse(result.Message ?? "This move is not allowed.", result.Missing.ToList(), GateCode);
        var board = await repo.GetBoardAsync(tenantId, id, ct) ?? throw new NotFoundException("WorkOrder", id);
        return ApiResponse<WorkOrderBoardDto>.SuccessResponse(board, $"Moved to {WorkOrderStages.Label(result.Stage!)}");
    }

    public static async Task<ApiResponse<WorkOrderBoardDto>> AfterWriteAsync(
        IWorkOrderLifecycleRepository repo, int tenantId, int id, LifecycleWriteResult result, CancellationToken ct)
    {
        if (!result.Found) throw new NotFoundException("WorkOrder", id);
        if (!result.Ok) return ApiResponse<WorkOrderBoardDto>.FailResponse(result.Message ?? "This change is not allowed.");
        var board = await repo.GetBoardAsync(tenantId, id, ct) ?? throw new NotFoundException("WorkOrder", id);
        return ApiResponse<WorkOrderBoardDto>.SuccessResponse(board);
    }
}
