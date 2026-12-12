using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.GpsTracking.Geofences;

/// <summary>The six KPI cards on the geofences screen, from one call (ERP rule: no KPIs added up in the browser).</summary>
public record GetGeofenceSummaryQuery : IRequest<ApiResponse<GeofenceSummaryDto>>;

public class GetGeofenceSummaryQueryHandler(
    IGeofenceWorkspaceRepository repository,
    IAlertModuleGate alertModuleGate,
    ITenantContext tenantContext)
    : IRequestHandler<GetGeofenceSummaryQuery, ApiResponse<GeofenceSummaryDto>>
{
    public async Task<ApiResponse<GeofenceSummaryDto>> Handle(GetGeofenceSummaryQuery request, CancellationToken cancellationToken)
    {
        var summary = await repository.GetSummaryAsync(cancellationToken);
        // Lets the screen say why entry/exit alerts are not arriving (plan, subscription status or add-on).
        var tenantId = tenantContext.TenantId ?? 0;
        var alertsOn = tenantId > 0
                       && await alertModuleGate.IsAlertTypeEnabledAsync(tenantId, "geofence_enter", cancellationToken);
        return ApiResponse<GeofenceSummaryDto>.SuccessResponse(summary with { AlertsModuleEnabled = alertsOn });
    }
}
