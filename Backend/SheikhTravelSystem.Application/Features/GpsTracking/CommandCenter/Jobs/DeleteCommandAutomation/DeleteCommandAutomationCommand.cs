using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.DeleteCommandAutomation;

/// <summary>Deletes an automation; its waiting runs are skipped. Commands it already sent stay in Activity.</summary>
public sealed record DeleteCommandAutomationCommand(int Id) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Delete";
    public string AuditEntityName => "GpsCommandAutomation";
    public int? AuditEntityId => Id;
}

public sealed class DeleteCommandAutomationCommandHandler(ICommandJobsRepository repository, ITenantContext tenantContext)
    : IRequestHandler<DeleteCommandAutomationCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteCommandAutomationCommand request, CancellationToken ct)
        => await repository.DeleteAutomationAsync(tenantContext.GetRequiredTenantId(), request.Id, ct)
            ? ApiResponse<bool>.SuccessResponse(true, "Automation deleted.")
            : ApiResponse<bool>.FailResponse("Automation not found.");
}
