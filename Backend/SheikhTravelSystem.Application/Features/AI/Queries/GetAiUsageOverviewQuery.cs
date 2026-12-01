using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.AI.DTOs;

namespace SheikhTravelSystem.Application.Features.AI.Queries;

/// <summary>AI settings KPI strip — questions, cost and helpful rating, this month (UTC).</summary>
public record GetAiUsageOverviewQuery(int TenantId) : IRequest<ApiResponse<AiUsageOverviewDto>>;

public sealed class GetAiUsageOverviewQueryHandler(
    IAiInsightsRepository insights,
    IAiManagementService management)
    : IRequestHandler<GetAiUsageOverviewQuery, ApiResponse<AiUsageOverviewDto>>
{
    public async Task<ApiResponse<AiUsageOverviewDto>> Handle(
        GetAiUsageOverviewQuery request, CancellationToken cancellationToken)
    {
        if (request.TenantId <= 0)
            return ApiResponse<AiUsageOverviewDto>.FailResponse("Tenant context is required.");

        var (from, to, label) = AiInsightsRules.MonthWindow(DateTime.UtcNow);
        var counters = await insights.GetUsageCountersAsync(request.TenantId, from, to, cancellationToken);
        var config = await management.GetConfigAsync(request.TenantId, cancellationToken);

        return ApiResponse<AiUsageOverviewDto>.SuccessResponse(new AiUsageOverviewDto(
            from, to, label,
            counters.Questions,
            counters.Conversations,
            counters.TokensUsed,
            counters.CostUsd,
            config.MonthlyBudgetUsd,
            counters.HelpfulVotes,
            counters.NotHelpfulVotes,
            AiInsightsRules.HelpfulPercent(counters.HelpfulVotes, counters.NotHelpfulVotes)));
    }
}
