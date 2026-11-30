using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record GetMaintenanceCommandCenterQuery : IRequest<ApiResponse<MaintenanceCommandCenterDto>>;
public class GetMaintenanceCommandCenterQueryHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext)
    : IRequestHandler<GetMaintenanceCommandCenterQuery, ApiResponse<MaintenanceCommandCenterDto>>
{
    public async Task<ApiResponse<MaintenanceCommandCenterDto>> Handle(GetMaintenanceCommandCenterQuery request, CancellationToken ct)
        => ApiResponse<MaintenanceCommandCenterDto>.SuccessResponse(
            await repo.GetCommandCenterAsync(tenantContext.GetRequiredTenantId(), DateTime.UtcNow, ct));
}
