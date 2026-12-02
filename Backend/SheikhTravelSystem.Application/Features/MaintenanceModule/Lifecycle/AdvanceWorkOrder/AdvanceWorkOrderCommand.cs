using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record AdvanceWorkOrderCommand(int Id) : IRequest<ApiResponse<WorkOrderBoardDto>>, IAuditableCommand
{
    public string AuditAction => "Advance";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => Id;
}
public class AdvanceWorkOrderCommandHandler(IWorkOrderLifecycleRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<AdvanceWorkOrderCommand, ApiResponse<WorkOrderBoardDto>>
{
    public async Task<ApiResponse<WorkOrderBoardDto>> Handle(AdvanceWorkOrderCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await repo.AdvanceAsync(tenantId, request.Id, currentUser.UserId, ct);
        return await LifecycleResponses.AfterMoveAsync(repo, tenantId, request.Id, result, ct);
    }
}
