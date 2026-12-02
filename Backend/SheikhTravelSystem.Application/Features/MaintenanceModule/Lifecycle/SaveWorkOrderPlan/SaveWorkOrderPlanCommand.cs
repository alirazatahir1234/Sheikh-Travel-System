using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record SaveWorkOrderPlanCommand(int Id, SaveWorkOrderPlanDto Plan) : IRequest<ApiResponse<WorkOrderBoardDto>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => Id;
}
public class SaveWorkOrderPlanCommandValidator : AbstractValidator<SaveWorkOrderPlanCommand>
{
    public SaveWorkOrderPlanCommandValidator()
    {
        RuleFor(x => x.Plan.EstimateLabour).InclusiveBetween(0, WorkOrderValidation.MaxCost).When(x => x.Plan.EstimateLabour is not null);
        RuleFor(x => x.Plan.EstimateParts).InclusiveBetween(0, WorkOrderValidation.MaxCost).When(x => x.Plan.EstimateParts is not null);
        RuleFor(x => x.Plan.OdometerIn).InclusiveBetween(0, 9_999_999).When(x => x.Plan.OdometerIn is not null);
        RuleFor(x => x.Plan.OdometerOut).InclusiveBetween(0, 9_999_999).When(x => x.Plan.OdometerOut is not null);
        RuleFor(x => x.Plan.Notes).MaximumLength(WorkOrderValidation.NotesMaxLength);
    }
}
public class SaveWorkOrderPlanCommandHandler(IWorkOrderLifecycleRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<SaveWorkOrderPlanCommand, ApiResponse<WorkOrderBoardDto>>
{
    public async Task<ApiResponse<WorkOrderBoardDto>> Handle(SaveWorkOrderPlanCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await repo.SavePlanAsync(tenantId, request.Id, request.Plan, currentUser.UserId, ct);
        return await LifecycleResponses.AfterWriteAsync(repo, tenantId, request.Id, result, ct);
    }
}
