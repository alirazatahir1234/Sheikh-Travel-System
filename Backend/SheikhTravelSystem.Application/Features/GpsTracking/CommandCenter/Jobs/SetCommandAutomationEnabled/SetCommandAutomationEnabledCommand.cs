using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.SetCommandAutomationEnabled;

/// <summary>Switches an automation on or off. Runs already planned are skipped while it is off.</summary>
public sealed record SetCommandAutomationEnabledCommand(int Id, bool Enabled)
    : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => Enabled ? "Enable" : "Disable";
    public string AuditEntityName => "GpsCommandAutomation";
    public int? AuditEntityId => Id;
}

public sealed class SetCommandAutomationEnabledCommandHandler(ICommandJobsRepository repository, ITenantContext tenantContext)
    : IRequestHandler<SetCommandAutomationEnabledCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(SetCommandAutomationEnabledCommand request, CancellationToken ct)
        => await repository.SetAutomationEnabledAsync(tenantContext.GetRequiredTenantId(), request.Id, request.Enabled, ct)
            ? ApiResponse<bool>.SuccessResponse(true, request.Enabled ? "Automation on." : "Automation off.")
            : ApiResponse<bool>.FailResponse("Automation not found.");
}
