using SheikhTravelSystem.Application.Features.AI.DTOs;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>Read-only AI usage, audit and briefing data. Every method is tenant-scoped.</summary>
public interface IAiInsightsRepository
{
    Task<AiUsageCounters> GetUsageCountersAsync(
        int tenantId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AiAuditRow>> GetAuditRowsAsync(
        int tenantId, DateTime fromUtc, DateTime toUtc, int take, CancellationToken cancellationToken = default);

    Task<AiBriefingDto?> GetLatestBriefingAsync(
        int tenantId, CancellationToken cancellationToken = default);
}
