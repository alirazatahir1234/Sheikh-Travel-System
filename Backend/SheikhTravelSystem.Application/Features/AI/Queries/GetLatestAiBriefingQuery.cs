using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.AI.DTOs;

namespace SheikhTravelSystem.Application.Features.AI.Queries;

/// <summary>Latest morning briefing for the signed-in tenant; null when none was generated yet.</summary>
public record GetLatestAiBriefingQuery(int TenantId) : IRequest<ApiResponse<AiBriefingDto?>>;

public sealed class GetLatestAiBriefingQueryHandler(IAiInsightsRepository insights)
    : IRequestHandler<GetLatestAiBriefingQuery, ApiResponse<AiBriefingDto?>>
{
    public async Task<ApiResponse<AiBriefingDto?>> Handle(
        GetLatestAiBriefingQuery request, CancellationToken cancellationToken)
    {
        if (request.TenantId <= 0)
            return ApiResponse<AiBriefingDto?>.FailResponse("Tenant context is required.");

        var briefing = await insights.GetLatestBriefingAsync(request.TenantId, cancellationToken);
        if (briefing is not null)
            briefing = briefing with { CreatedAtUtc = DateTime.SpecifyKind(briefing.CreatedAtUtc, DateTimeKind.Utc) };
        return ApiResponse<AiBriefingDto?>.SuccessResponse(briefing);
    }
}
