using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record AddWorkOrderLineCommand(int Id, AddWorkOrderLineDto Line) : IRequest<ApiResponse<WorkOrderBoardDto>>, IAuditableCommand
{
    public string AuditAction => "AddLine";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => Id;
}
public class AddWorkOrderLineCommandValidator : AbstractValidator<AddWorkOrderLineCommand>
{
    public AddWorkOrderLineCommandValidator()
    {
        RuleFor(x => x.Line.Type).Must(t => t is "Labour" or "Part").WithMessage("A line is labour or a part.");
        RuleFor(x => x.Line.Quantity).GreaterThan(0).LessThanOrEqualTo(10_000);
        RuleFor(x => x.Line.UnitCost).InclusiveBetween(0, WorkOrderValidation.MaxCost).When(x => x.Line.UnitCost is not null);
        RuleFor(x => x.Line.Description).MaximumLength(500);
        RuleFor(x => x.Line.TechnicianName).MaximumLength(150);
    }
}
public class AddWorkOrderLineCommandHandler(IWorkOrderLifecycleRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<AddWorkOrderLineCommand, ApiResponse<WorkOrderBoardDto>>
{
    public async Task<ApiResponse<WorkOrderBoardDto>> Handle(AddWorkOrderLineCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await repo.AddLineAsync(tenantId, request.Id, request.Line, currentUser.UserId, ct);
        return await LifecycleResponses.AfterWriteAsync(repo, tenantId, request.Id, result, ct);
    }
}
