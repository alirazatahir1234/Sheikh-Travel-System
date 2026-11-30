using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record GetMaintenanceSettingsQuery : IRequest<ApiResponse<MaintenanceSettingsDto>>;
public class GetMaintenanceSettingsQueryHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext)
    : IRequestHandler<GetMaintenanceSettingsQuery, ApiResponse<MaintenanceSettingsDto>>
{
    public async Task<ApiResponse<MaintenanceSettingsDto>> Handle(GetMaintenanceSettingsQuery request, CancellationToken ct)
        => ApiResponse<MaintenanceSettingsDto>.SuccessResponse(await repo.GetSettingsAsync(tenantContext.GetRequiredTenantId(), ct));
}
