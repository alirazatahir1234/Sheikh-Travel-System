using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record ListServiceProgramsQuery : IRequest<ApiResponse<IReadOnlyList<ServiceProgramSummaryDto>>>;
public class ListServiceProgramsQueryHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext)
    : IRequestHandler<ListServiceProgramsQuery, ApiResponse<IReadOnlyList<ServiceProgramSummaryDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<ServiceProgramSummaryDto>>> Handle(ListServiceProgramsQuery request, CancellationToken ct)
        => ApiResponse<IReadOnlyList<ServiceProgramSummaryDto>>.SuccessResponse(
            await repo.ListProgramsAsync(tenantContext.GetRequiredTenantId(), DateTime.UtcNow, ct));
}
