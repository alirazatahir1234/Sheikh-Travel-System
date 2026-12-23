using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule;

namespace SheikhTravelSystem.Application.Features.DriverApp.Queries;

/// Returns active maintenance schedules for the driver's primary assigned vehicle,
/// so the mobile inbox push for `MaintenanceScheduled` / `MaintenanceDue` can land
/// on a read-only screen the driver actually has permission to open.
public record GetDriverUpcomingMaintenanceQuery
    : IRequest<ApiResponse<IReadOnlyList<MaintenanceScheduleListItemDto>>>;

public class GetDriverUpcomingMaintenanceQueryHandler(
    IDriverAppRepository driverAppRepository,
    IMaintenanceModuleRepository maintenanceModuleRepository,
    ICurrentUserService currentUser,
    ITenantContext tenantContext)
    : IRequestHandler<GetDriverUpcomingMaintenanceQuery, ApiResponse<IReadOnlyList<MaintenanceScheduleListItemDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<MaintenanceScheduleListItemDto>>> Handle(
        GetDriverUpcomingMaintenanceQuery request, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue)
            return ApiResponse<IReadOnlyList<MaintenanceScheduleListItemDto>>.FailResponse("Driver identity required.");

        var tenantId = tenantContext.GetRequiredTenantId();

        var vehicle = await driverAppRepository.GetPrimaryAssignedVehicleAsync(
            driverId.Value, tenantId, cancellationToken);
        if (vehicle is null)
            return ApiResponse<IReadOnlyList<MaintenanceScheduleListItemDto>>.SuccessResponse(
                Array.Empty<MaintenanceScheduleListItemDto>());

        return await maintenanceModuleRepository.ListMaintenanceSchedulesAsync(
            new ListMaintenanceSchedulesQuery(VehicleId: vehicle.Value.Id),
            cancellationToken);
    }
}
