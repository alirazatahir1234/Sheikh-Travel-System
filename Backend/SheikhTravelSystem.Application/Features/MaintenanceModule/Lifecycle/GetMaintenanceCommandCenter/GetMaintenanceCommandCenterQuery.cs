using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record GetMaintenanceCommandCenterQuery : IRequest<ApiResponse<MaintenanceCommandCenterDto>>;
/// <summary>The command center, with AI predictions (High / Critical) and fault codes added to the queue.</summary>
public class GetMaintenanceCommandCenterQueryHandler(
    IMaintenanceServiceRepository repo, IMaintenancePredictionRepository predictions, ITenantContext tenantContext)
    : IRequestHandler<GetMaintenanceCommandCenterQuery, ApiResponse<MaintenanceCommandCenterDto>>
{
    public async Task<ApiResponse<MaintenanceCommandCenterDto>> Handle(GetMaintenanceCommandCenterQuery request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var now = DateTime.UtcNow;
        var center = await repo.GetCommandCenterAsync(tenantId, now, ct);
        var facts = await predictions.LoadFactsAsync(tenantId, null, now, ct);
        var extra = Predictions.PredictionAssembly.AttentionItems(facts, now);
        return ApiResponse<MaintenanceCommandCenterDto>.SuccessResponse(
            center with { Attention = CommandCenterRules.Rank(center.Attention.Concat(extra)) });
    }
}
