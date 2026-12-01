using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.AI.DTOs;

namespace SheikhTravelSystem.Application.Features.AI.Queries;

/// <summary>Latest assistant turns for the tenant (who asked what, which tools ran, outcome).</summary>
public record GetAiAuditLogQuery(int TenantId, int Take = 50) : IRequest<ApiResponse<IReadOnlyList<AiAuditEntryDto>>>;

public sealed class GetAiAuditLogQueryHandler(IAiInsightsRepository insights)
    : IRequestHandler<GetAiAuditLogQuery, ApiResponse<IReadOnlyList<AiAuditEntryDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<AiAuditEntryDto>>> Handle(
        GetAiAuditLogQuery request, CancellationToken cancellationToken)
    {
        if (request.TenantId <= 0)
            return ApiResponse<IReadOnlyList<AiAuditEntryDto>>.FailResponse("Tenant context is required.");

        var take = Math.Clamp(request.Take, 1, 200);
        var (from, to, _) = AiInsightsRules.MonthWindow(DateTime.UtcNow);
        var rows = await insights.GetAuditRowsAsync(request.TenantId, from, to, take, cancellationToken);

        IReadOnlyList<AiAuditEntryDto> entries = rows
            .Select(r => new AiAuditEntryDto(
                DateTime.SpecifyKind(r.AtUtc, DateTimeKind.Utc),
                string.IsNullOrWhiteSpace(r.UserName) ? "Unknown user" : r.UserName!,
                r.Request ?? string.Empty,
                AiInsightsRules.SplitTools(r.ToolsUsed),
                AiInsightsRules.Outcome(r.ToolsUsed)))
            .ToList();

        return ApiResponse<IReadOnlyList<AiAuditEntryDto>>.SuccessResponse(entries);
    }
}
