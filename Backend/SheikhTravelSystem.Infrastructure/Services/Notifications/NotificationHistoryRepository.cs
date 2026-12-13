using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

/// <summary>
/// Dapper implementation of <see cref="INotificationHistoryRepository"/>. Pure read:
/// no writes, no schema. Joins two existing tables for the delivery feed, and selects
/// from a third for the suppression feed. Every statement is tenant-scoped (CLAUDE.md
/// non-negotiable) and uses OFFSET/FETCH paging so the page size caps the SQL work.
///
/// Normalisation rules (applied in SQL, not in C#, so pagination stays correct):
///  * Notifications (ERP pipeline): Status = DeliveryStatus if set, else "Sent" if IsSent,
///    else "Pending". FailureReason is Message when DeliveryStatus = "Failed"; nulled
///    otherwise so the UI shows gateway errors only on actual failures.
///  * NotificationDeliveries (Guardian pipeline): Status already matches the normalised
///    vocabulary. FailureReason = ResponsePayload (gateway text) when Status = "Failed".
/// Both tables have CreatedAt; results sort newest first.
/// </summary>
public sealed class NotificationHistoryRepository(IDbConnectionFactory dbFactory) : INotificationHistoryRepository
{
    private const int MaxPageSize = 200;

    public async Task<NotificationHistoryPage> GetDeliveriesAsync(
        NotificationHistoryQuery query, CancellationToken cancellationToken = default)
    {
        if (query.TenantId <= 0)
            return new NotificationHistoryPage([], query.Page, query.PageSize, 0);

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);

        using var connection = dbFactory.CreateConnection();

        // Build the unified SELECT exactly once; both count and paged queries wrap it.
        // The CTE normalises ERP and Guardian rows into the same column set, so filters
        // can be applied uniformly on the outer query.
        var filters = BuildFilters(query, prefix: "x", out var parameters);
        var sql = $"""
            WITH unified AS (
                SELECT
                    N'Erp' AS Pipeline,
                    CAST(n.Id AS BIGINT) AS Id,
                    n.TenantId,
                    n.TemplateKey AS EventType,
                    n.Title,
                    ISNULL(n.Channel, N'InApp') AS Channel,
                    CAST(
                        CASE
                            WHEN n.DeliveryStatus IS NOT NULL THEN n.DeliveryStatus
                            WHEN n.IsSent = 1 THEN N'Sent'
                            ELSE N'Pending'
                        END
                    AS NVARCHAR(32)) AS Status,
                    -- An SMS to a vehicle's Owner Phone has no user: show the number's last three digits.
                    CAST(COALESCE(u.Email,
                        CASE WHEN n.RecipientPhone IS NOT NULL
                             THEN N'Owner phone ***' + RIGHT(n.RecipientPhone, 3) END) AS NVARCHAR(200)) AS Recipient,
                    CAST(NULL AS INT) AS AttemptCount,
                    CAST(NULL AS NVARCHAR(150)) AS ProviderReference,
                    CASE WHEN n.DeliveryStatus = N'Failed' THEN n.Message ELSE NULL END AS FailureReason,
                    n.CreatedAt,
                    n.SentDate AS LastAttemptAt,
                    n.NextRetryAt
                FROM dbo.Notifications n
                LEFT JOIN dbo.Users u
                       ON u.Id = n.UserId AND u.TenantId = n.TenantId AND u.IsDeleted = 0
                WHERE n.IsDeleted = 0 AND n.TenantId = @TenantId

                UNION ALL

                SELECT
                    N'Guardian' AS Pipeline,
                    d.Id,
                    d.TenantId,
                    CAST(NULL AS NVARCHAR(80)) AS EventType,
                    CAST(NULL AS NVARCHAR(200)) AS Title,
                    d.Channel,
                    d.Status,
                    d.Recipient,
                    d.AttemptCount,
                    d.ProviderReference,
                    CASE WHEN d.Status = N'Failed' THEN d.ResponsePayload ELSE NULL END AS FailureReason,
                    d.CreatedAt,
                    d.LastAttemptAt,
                    d.NextRetryAt
                FROM dbo.NotificationDeliveries d
                WHERE d.IsDeleted = 0 AND d.TenantId = @TenantId
            )
            SELECT COUNT(1) FROM unified x WHERE 1 = 1 {filters};

            WITH unified AS (
                SELECT
                    N'Erp' AS Pipeline,
                    CAST(n.Id AS BIGINT) AS Id,
                    n.TenantId,
                    n.TemplateKey AS EventType,
                    n.Title,
                    ISNULL(n.Channel, N'InApp') AS Channel,
                    CAST(
                        CASE
                            WHEN n.DeliveryStatus IS NOT NULL THEN n.DeliveryStatus
                            WHEN n.IsSent = 1 THEN N'Sent'
                            ELSE N'Pending'
                        END
                    AS NVARCHAR(32)) AS Status,
                    -- An SMS to a vehicle's Owner Phone has no user: show the number's last three digits.
                    CAST(COALESCE(u.Email,
                        CASE WHEN n.RecipientPhone IS NOT NULL
                             THEN N'Owner phone ***' + RIGHT(n.RecipientPhone, 3) END) AS NVARCHAR(200)) AS Recipient,
                    CAST(NULL AS INT) AS AttemptCount,
                    CAST(NULL AS NVARCHAR(150)) AS ProviderReference,
                    CASE WHEN n.DeliveryStatus = N'Failed' THEN n.Message ELSE NULL END AS FailureReason,
                    n.CreatedAt,
                    n.SentDate AS LastAttemptAt,
                    n.NextRetryAt
                FROM dbo.Notifications n
                LEFT JOIN dbo.Users u
                       ON u.Id = n.UserId AND u.TenantId = n.TenantId AND u.IsDeleted = 0
                WHERE n.IsDeleted = 0 AND n.TenantId = @TenantId

                UNION ALL

                SELECT
                    N'Guardian' AS Pipeline,
                    d.Id,
                    d.TenantId,
                    CAST(NULL AS NVARCHAR(80)) AS EventType,
                    CAST(NULL AS NVARCHAR(200)) AS Title,
                    d.Channel,
                    d.Status,
                    d.Recipient,
                    d.AttemptCount,
                    d.ProviderReference,
                    CASE WHEN d.Status = N'Failed' THEN d.ResponsePayload ELSE NULL END AS FailureReason,
                    d.CreatedAt,
                    d.LastAttemptAt,
                    d.NextRetryAt
                FROM dbo.NotificationDeliveries d
                WHERE d.IsDeleted = 0 AND d.TenantId = @TenantId
            )
            SELECT Pipeline, Id, TenantId, EventType, Title, Channel, Status, Recipient,
                   AttemptCount, ProviderReference, FailureReason, CreatedAt, LastAttemptAt, NextRetryAt
            FROM unified x
            WHERE 1 = 1 {filters}
            ORDER BY CreatedAt DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;

        parameters.Add("TenantId", query.TenantId);
        parameters.Add("Offset", (page - 1) * pageSize);
        parameters.Add("PageSize", pageSize);

        using var multi = await connection.QueryMultipleAsync(new CommandDefinition(
            sql, parameters, cancellationToken: cancellationToken));

        var total = await multi.ReadSingleAsync<int>();
        var rows = (await multi.ReadAsync<NotificationHistoryRow>()).ToList();

        return new NotificationHistoryPage(rows, page, pageSize, total);
    }

    public async Task<NotificationSuppressionPage> GetSuppressionsAsync(
        NotificationHistoryQuery query, CancellationToken cancellationToken = default)
    {
        if (query.TenantId <= 0)
            return new NotificationSuppressionPage([], query.Page, query.PageSize, 0);

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);

        using var connection = dbFactory.CreateConnection();

        var where = "WHERE (TenantId = @TenantId OR TenantId IS NULL) AND Decision IN (N'Suppress', N'Correlate', N'Skip')";
        var parameters = new DynamicParameters();
        parameters.Add("TenantId", query.TenantId);

        if (query.FromDate is DateTime from)
        {
            where += " AND CreatedAt >= @FromDate";
            parameters.Add("FromDate", from);
        }
        if (query.ToDate is DateTime to)
        {
            where += " AND CreatedAt < @ToDate";
            parameters.Add("ToDate", to);
        }
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            where += " AND Decision = @Decision";
            parameters.Add("Decision", query.Status.Trim());
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            where += " AND (EventType LIKE @Search OR Reason LIKE @Search)";
            parameters.Add("Search", $"%{query.Search.Trim()}%");
        }

        parameters.Add("Offset", (page - 1) * pageSize);
        parameters.Add("PageSize", pageSize);

        var sql = $"""
            IF OBJECT_ID('dbo.AiDecisionAudit', 'U') IS NULL
            BEGIN
                SELECT 0;
                SELECT TOP(0) CAST(0 AS BIGINT) AS Id, CAST(NULL AS INT) AS TenantId,
                       CAST('' AS NVARCHAR(80)) AS EventType,
                       CAST(NULL AS NVARCHAR(60)) AS ReferenceType,
                       CAST(NULL AS INT) AS ReferenceId,
                       CAST('' AS NVARCHAR(40)) AS Decision,
                       CAST(NULL AS NVARCHAR(500)) AS Reason,
                       CAST(0 AS INT) AS Priority,
                       CAST(NULL AS NVARCHAR(400)) AS ChannelsJson,
                       CAST(NULL AS NVARCHAR(200)) AS CooldownKey,
                       GETUTCDATE() AS CreatedAt
                WHERE 1 = 0;
                RETURN;
            END

            SELECT COUNT(1) FROM dbo.AiDecisionAudit {where};
            SELECT Id, TenantId, EventType, ReferenceType, ReferenceId, Decision, Reason,
                   Priority, ChannelsJson, CooldownKey, CreatedAt
            FROM dbo.AiDecisionAudit
            {where}
            ORDER BY CreatedAt DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;

        using var multi = await connection.QueryMultipleAsync(new CommandDefinition(
            sql, parameters, cancellationToken: cancellationToken));

        var total = await multi.ReadSingleAsync<int>();
        var rows = (await multi.ReadAsync<NotificationSuppressionRow>()).ToList();

        return new NotificationSuppressionPage(rows, page, pageSize, total);
    }

    /// <summary>
    /// Builds the extra WHERE clauses for channel / status / date / search. The CTE's
    /// outer alias is stable so we always qualify columns to avoid the "ambiguous between
    /// CTE and underlying table" errors you'd otherwise get when filters touch columns
    /// of the UNION.
    /// </summary>
    private static string BuildFilters(NotificationHistoryQuery query, string prefix, out DynamicParameters parameters)
    {
        parameters = new DynamicParameters();
        var sb = new System.Text.StringBuilder();

        if (query.FromDate is DateTime from)
        {
            sb.Append($" AND {prefix}.CreatedAt >= @FromDate");
            parameters.Add("FromDate", from);
        }
        if (query.ToDate is DateTime to)
        {
            sb.Append($" AND {prefix}.CreatedAt < @ToDate");
            parameters.Add("ToDate", to);
        }
        if (!string.IsNullOrWhiteSpace(query.Channel))
        {
            sb.Append($" AND {prefix}.Channel = @Channel");
            parameters.Add("Channel", query.Channel.Trim());
        }
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            sb.Append($" AND {prefix}.Status = @Status");
            parameters.Add("Status", query.Status.Trim());
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            sb.Append($" AND ({prefix}.Title LIKE @Search OR {prefix}.EventType LIKE @Search OR {prefix}.Recipient LIKE @Search)");
            parameters.Add("Search", $"%{query.Search.Trim()}%");
        }
        return sb.ToString();
    }
}
