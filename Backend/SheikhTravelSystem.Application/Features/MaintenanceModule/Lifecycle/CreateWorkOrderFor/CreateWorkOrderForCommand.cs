using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

/// <summary>"Create work order" from the queue: <c>LinkType</c> Schedule (a due task) or Inspection (defects).</summary>
public record CreateWorkOrderForCommand(string LinkType, int RefId) : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "Create";
    public string AuditEntityName => "WorkOrder";
    public int? AuditEntityId => null;
}
public class CreateWorkOrderForCommandValidator : AbstractValidator<CreateWorkOrderForCommand>
{
    public CreateWorkOrderForCommandValidator()
    {
        RuleFor(x => x.LinkType).Must(t => t is "Schedule" or "Inspection").WithMessage("A work order is made for a due task or an inspection.");
        RuleFor(x => x.RefId).GreaterThan(0);
    }
}
public class CreateWorkOrderForCommandHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<CreateWorkOrderForCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateWorkOrderForCommand request, CancellationToken ct)
    {
        var id = await repo.CreateWorkOrderForAsync(tenantContext.GetRequiredTenantId(), request.LinkType, request.RefId, currentUser.UserId, ct)
            ?? throw new NotFoundException(request.LinkType, request.RefId);
        return ApiResponse<int>.SuccessResponse(id);
    }
}
