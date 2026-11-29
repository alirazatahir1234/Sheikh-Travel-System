using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;

namespace SheikhTravelSystem.Application.Features.Vehicles.Queries.GetVehicleSummary;

/// <summary>KPI summary for the vehicle register (whole tenant fleet, data-scope aware).</summary>
public record GetVehicleSummaryQuery(int? TenantId = null) : IRequest<ApiResponse<VehicleSummaryDto>>;

public class GetVehicleSummaryQueryHandler(
    IVehicleRepository vehicleRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    IDataScopeEngine dataScopeEngine)
    : IRequestHandler<GetVehicleSummaryQuery, ApiResponse<VehicleSummaryDto>>
{
    public async Task<ApiResponse<VehicleSummaryDto>> Handle(GetVehicleSummaryQuery request, CancellationToken cancellationToken)
    {
        int tenantId;
        try
        {
            tenantId = platformScope.ResolveTenantId(request.TenantId);
        }
        catch (InvalidOperationException)
        {
            throw new ForbiddenException(
                "Company context is missing. Sign in again or select a company (tenant) before loading vehicles.");
        }

        DataScopeResult? scope = null;
        if (currentUser.UserId is int userId)
            scope = await dataScopeEngine.ResolveAsync(userId, tenantId, cancellationToken);

        var summary = await vehicleRepository.GetSummaryAsync(tenantId, scope, cancellationToken);
        return ApiResponse<VehicleSummaryDto>.SuccessResponse(summary);
    }
}
