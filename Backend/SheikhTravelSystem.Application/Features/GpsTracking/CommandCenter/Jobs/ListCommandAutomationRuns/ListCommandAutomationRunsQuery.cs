using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.ListCommandAutomationRuns;

/// <summary>The run log of one automation, newest first.</summary>
public sealed record ListCommandAutomationRunsQuery(int AutomationId, int Take = 100)
    : IRequest<ApiResponse<IReadOnlyList<CommandAutomationRunDto>>>;

public sealed class ListCommandAutomationRunsQueryHandler(ICommandJobsRepository repository, ITenantContext tenantContext)
    : IRequestHandler<ListCommandAutomationRunsQuery, ApiResponse<IReadOnlyList<CommandAutomationRunDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<CommandAutomationRunDto>>> Handle(ListCommandAutomationRunsQuery request, CancellationToken ct)
        => ApiResponse<IReadOnlyList<CommandAutomationRunDto>>.SuccessResponse(
            await repository.ListAutomationRunsAsync(
                tenantContext.GetRequiredTenantId(), request.AutomationId, Math.Clamp(request.Take, 1, 500), ct));
}
