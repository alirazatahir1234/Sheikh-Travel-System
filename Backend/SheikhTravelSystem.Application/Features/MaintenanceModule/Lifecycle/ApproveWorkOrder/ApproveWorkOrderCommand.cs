using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record ApproveWorkOrderCommand(int Id) : IRequest<ApiResponse<WorkOrderBoardDto>>, IAuditableCommand
{
    public string AuditAction => "Approve";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => Id;
}
public class ApproveWorkOrderCommandHandler(IWorkOrderLifecycleRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<ApproveWorkOrderCommand, ApiResponse<WorkOrderBoardDto>>
{
    public async Task<ApiResponse<WorkOrderBoardDto>> Handle(ApproveWorkOrderCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await repo.ApproveAsync(tenantId, request.Id, currentUser.UserId, ct);
        return await LifecycleResponses.AfterMoveAsync(repo, tenantId, request.Id, result, ct);
    }
}
