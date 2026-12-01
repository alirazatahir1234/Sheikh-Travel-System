using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.AI.DTOs;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// Dapper reads for the AI settings screen and morning briefing.
/// Root of every query is filtered on TenantId (AiChatSessions, AiUsageLedger,
/// AiLearningSignals, AiDigests); Users is joined only to show a name.
/// </summary>
public sealed class AiInsightsRepository(IDbConnectionFactory dbFactory) : IAiInsightsRepository
{
    public const string FeedbackEventType = "assistant_answer";

    public async Task<AiUsageCounters> GetUsageCountersAsync(
        int tenantId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleAsync<AiUsageCounters>(new CommandDefinition("""
            SELECT
                (SELECT COUNT(*)
                   FROM AiChatMessages m
                   INNER JOIN AiChatSessions s ON s.Id = m.SessionId
                  WHERE s.TenantId = @TenantId AND s.IsDeleted = 0
                    AND m.Role = 'user'
                    AND m.CreatedAt >= @FromUtc AND m.CreatedAt < @ToUtc) AS Questions,
                (SELECT COUNT(*)
                   FROM AiChatSessions s
                  WHERE s.TenantId = @TenantId AND s.IsDeleted = 0
                    AND s.CreatedAt >= @FromUtc AND s.CreatedAt < @ToUtc) AS Conversations,
                (SELECT ISNULL(SUM(l.TokensUsed), 0)
                   FROM AiUsageLedger l
                  WHERE l.TenantId = @TenantId
                    AND l.CreatedAt >= @FromUtc AND l.CreatedAt < @ToUtc) AS TokensUsed,
                (SELECT CAST(ISNULL(SUM(l.CostUsd), 0) AS DECIMAL(18,4))
                   FROM AiUsageLedger l
                  WHERE l.TenantId = @TenantId
                    AND l.CreatedAt >= @FromUtc AND l.CreatedAt < @ToUtc) AS CostUsd,
                (SELECT COUNT(*)
                   FROM AiLearningSignals g
                  WHERE g.TenantId = @TenantId AND g.EventType = @EventType AND g.Action = 'helpful'
                    AND g.CreatedAt >= @FromUtc AND g.CreatedAt < @ToUtc) AS HelpfulVotes,
                (SELECT COUNT(*)
                   FROM AiLearningSignals g
                  WHERE g.TenantId = @TenantId AND g.EventType = @EventType AND g.Action = 'not_helpful'
                    AND g.CreatedAt >= @FromUtc AND g.CreatedAt < @ToUtc) AS NotHelpfulVotes
            """,
            new { TenantId = tenantId, FromUtc = fromUtc, ToUtc = toUtc, EventType = FeedbackEventType },
            cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<AiAuditRow>> GetAuditRowsAsync(
        int tenantId, DateTime fromUtc, DateTime toUtc, int take, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<AiAuditRow>(new CommandDefinition("""
            SELECT TOP (@Take)
                   a.CreatedAt AS AtUtc,
                   u.FullName AS UserName,
                   LEFT(q.Content, 160) AS Request,
                   a.ToolUsed AS ToolsUsed
              FROM AiChatMessages a
              INNER JOIN AiChatSessions s ON s.Id = a.SessionId
              LEFT JOIN Users u ON u.Id = s.UserId
              OUTER APPLY (
                    SELECT TOP 1 m.Content
                      FROM AiChatMessages m
                     WHERE m.SessionId = a.SessionId AND m.Id < a.Id AND m.Role = 'user'
                     ORDER BY m.Id DESC) q
             WHERE s.TenantId = @TenantId AND s.IsDeleted = 0
               AND a.Role = 'assistant'
               AND a.CreatedAt >= @FromUtc AND a.CreatedAt < @ToUtc
             ORDER BY a.Id DESC
            """,
            new { TenantId = tenantId, FromUtc = fromUtc, ToUtc = toUtc, Take = take },
            cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<AiBriefingDto?> GetLatestBriefingAsync(
        int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<AiBriefingDto>(new CommandDefinition("""
            SELECT TOP 1 d.Id, d.Title, d.Body, d.StatsJson, d.CreatedAt AS CreatedAtUtc
              FROM AiDigests d
             WHERE d.TenantId = @TenantId AND d.DigestType = 'Morning'
             ORDER BY d.CreatedAt DESC, d.Id DESC
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }
}
