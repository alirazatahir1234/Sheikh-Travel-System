using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record RemoveWorkOrderLineCommand(int Id, int LineId) : IRequest<ApiResponse<WorkOrderBoardDto>>, IAuditableCommand
{
    public string AuditAction => "RemoveLine";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => Id;
}
public class RemoveWorkOrderLineCommandHandler(IWorkOrderLifecycleRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<RemoveWorkOrderLineCommand, ApiResponse<WorkOrderBoardDto>>
{
    public async Task<ApiResponse<WorkOrderBoardDto>> Handle(RemoveWorkOrderLineCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await repo.RemoveLineAsync(tenantId, request.Id, request.LineId, currentUser.UserId, ct);
        return await LifecycleResponses.AfterWriteAsync(repo, tenantId, request.Id, result, ct);
    }
}
