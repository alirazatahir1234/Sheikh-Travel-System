using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record GetWorkOrderBoardQuery(int Id) : IRequest<ApiResponse<WorkOrderBoardDto>>;
public class GetWorkOrderBoardQueryHandler(IWorkOrderLifecycleRepository repo, ITenantContext tenantContext)
    : IRequestHandler<GetWorkOrderBoardQuery, ApiResponse<WorkOrderBoardDto>>
{
    public async Task<ApiResponse<WorkOrderBoardDto>> Handle(GetWorkOrderBoardQuery request, CancellationToken ct)
    {
        var board = await repo.GetBoardAsync(tenantContext.GetRequiredTenantId(), request.Id, ct)
            ?? throw new NotFoundException("WorkOrder", request.Id);
        return ApiResponse<WorkOrderBoardDto>.SuccessResponse(board);
    }
}
