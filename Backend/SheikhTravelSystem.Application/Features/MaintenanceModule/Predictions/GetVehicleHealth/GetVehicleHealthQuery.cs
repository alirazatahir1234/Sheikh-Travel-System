using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

/// <summary>Vehicle health profile (design screen 3).</summary>
public record GetVehicleHealthQuery(int VehicleId) : IRequest<ApiResponse<VehicleHealthDto>>;

public class GetVehicleHealthQueryHandler(IMaintenancePredictionRepository repo, ITenantContext tenantContext)
    : IRequestHandler<GetVehicleHealthQuery, ApiResponse<VehicleHealthDto>>
{
    public async Task<ApiResponse<VehicleHealthDto>> Handle(GetVehicleHealthQuery request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var now = DateTime.UtcNow;
        var data = await repo.LoadVehicleHealthAsync(tenantId, request.VehicleId, now, ct) ?? throw new NotFoundException("Vehicle", request.VehicleId);
        var bundle = await repo.LoadFactsAsync(tenantId, request.VehicleId, now, ct);
        if (bundle.Vehicles.Count == 0) throw new NotFoundException("Vehicle", request.VehicleId);
        return ApiResponse<VehicleHealthDto>.SuccessResponse(PredictionAssembly.Health(bundle, data, now));
    }
}
