using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

/// <summary>
/// The rule-based predictions on their own, light endpoint. The predictions page used to load the whole
/// maintenance dashboard (eight heavy queries) just to read this list, and timed out.
/// </summary>
public record GetMaintenancePredictionsQuery(int? BranchId = null) : IRequest<ApiResponse<IReadOnlyList<PredictiveMaintenanceAlertDto>>>;

public class GetMaintenancePredictionsQueryHandler(IMaintenanceModuleRepository repo)
    : IRequestHandler<GetMaintenancePredictionsQuery, ApiResponse<IReadOnlyList<PredictiveMaintenanceAlertDto>>>
{
    public Task<ApiResponse<IReadOnlyList<PredictiveMaintenanceAlertDto>>> Handle(GetMaintenancePredictionsQuery request, CancellationToken ct)
        => repo.GetMaintenancePredictionsAsync(request, ct);
}
