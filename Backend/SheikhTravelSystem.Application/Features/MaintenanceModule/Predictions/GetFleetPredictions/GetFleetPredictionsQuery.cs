using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

/// <summary>AI predictive maintenance page (design screen 2): coverage, predictions, heatmap, insights.</summary>
public record GetFleetPredictionsQuery : IRequest<ApiResponse<FleetPredictionsDto>>;

public class GetFleetPredictionsQueryHandler(IMaintenancePredictionRepository repo, ITenantContext tenantContext)
    : IRequestHandler<GetFleetPredictionsQuery, ApiResponse<FleetPredictionsDto>>
{
    public async Task<ApiResponse<FleetPredictionsDto>> Handle(GetFleetPredictionsQuery request, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var bundle = await repo.LoadFactsAsync(tenantContext.GetRequiredTenantId(), null, now, ct);
        return ApiResponse<FleetPredictionsDto>.SuccessResponse(PredictionAssembly.Fleet(bundle, now));
    }
}
