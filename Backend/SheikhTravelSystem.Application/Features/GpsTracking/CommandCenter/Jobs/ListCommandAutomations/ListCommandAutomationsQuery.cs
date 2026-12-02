using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.ListCommandAutomations;

public sealed record ListCommandAutomationsQuery : IRequest<ApiResponse<IReadOnlyList<CommandAutomationDto>>>;

public sealed class ListCommandAutomationsQueryHandler(ICommandJobsRepository repository, ITenantContext tenantContext)
    : IRequestHandler<ListCommandAutomationsQuery, ApiResponse<IReadOnlyList<CommandAutomationDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<CommandAutomationDto>>> Handle(ListCommandAutomationsQuery request, CancellationToken ct)
        => ApiResponse<IReadOnlyList<CommandAutomationDto>>.SuccessResponse(
            await repository.ListAutomationsAsync(tenantContext.GetRequiredTenantId(), ct));
}
