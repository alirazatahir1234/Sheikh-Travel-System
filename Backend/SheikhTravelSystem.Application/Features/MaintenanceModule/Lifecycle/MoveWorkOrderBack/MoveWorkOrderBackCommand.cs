using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record MoveWorkOrderBackCommand(int Id, string? Reason) : IRequest<ApiResponse<WorkOrderBoardDto>>, IAuditableCommand
{
    public string AuditAction => "MoveBack";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => Id;
}
public class MoveWorkOrderBackCommandValidator : AbstractValidator<MoveWorkOrderBackCommand>
{
    public MoveWorkOrderBackCommandValidator() => RuleFor(x => x.Reason).MaximumLength(1000);
}
public class MoveWorkOrderBackCommandHandler(IWorkOrderLifecycleRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<MoveWorkOrderBackCommand, ApiResponse<WorkOrderBoardDto>>
{
    public async Task<ApiResponse<WorkOrderBoardDto>> Handle(MoveWorkOrderBackCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await repo.MoveBackAsync(tenantId, request.Id, request.Reason, currentUser.UserId, ct);
        return await LifecycleResponses.AfterMoveAsync(repo, tenantId, request.Id, result, ct);
    }
}
