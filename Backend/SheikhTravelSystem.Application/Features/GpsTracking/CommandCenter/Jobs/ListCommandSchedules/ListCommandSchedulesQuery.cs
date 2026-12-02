using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.ListCommandSchedules;

public sealed record ListCommandSchedulesQuery : IRequest<ApiResponse<IReadOnlyList<CommandScheduleDto>>>;

public sealed class ListCommandSchedulesQueryHandler(ICommandJobsRepository repository, ITenantContext tenantContext)
    : IRequestHandler<ListCommandSchedulesQuery, ApiResponse<IReadOnlyList<CommandScheduleDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<CommandScheduleDto>>> Handle(ListCommandSchedulesQuery request, CancellationToken ct)
        => ApiResponse<IReadOnlyList<CommandScheduleDto>>.SuccessResponse(
            await repository.ListSchedulesAsync(tenantContext.GetRequiredTenantId(), ct));
}
