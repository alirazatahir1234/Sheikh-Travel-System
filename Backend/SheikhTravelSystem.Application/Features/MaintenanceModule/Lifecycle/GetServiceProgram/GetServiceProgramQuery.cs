using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record GetServiceProgramQuery(int Id) : IRequest<ApiResponse<ServiceProgramDetailDto>>;
public class GetServiceProgramQueryHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext)
    : IRequestHandler<GetServiceProgramQuery, ApiResponse<ServiceProgramDetailDto>>
{
    public async Task<ApiResponse<ServiceProgramDetailDto>> Handle(GetServiceProgramQuery request, CancellationToken ct)
        => ApiResponse<ServiceProgramDetailDto>.SuccessResponse(
            await repo.GetProgramAsync(tenantContext.GetRequiredTenantId(), request.Id, DateTime.UtcNow, ct)
            ?? throw new NotFoundException("ServiceProgram", request.Id));
}
