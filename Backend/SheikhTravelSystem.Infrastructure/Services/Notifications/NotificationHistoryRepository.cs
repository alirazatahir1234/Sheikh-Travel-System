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
///    else "Pending"; a pending row with a retry time is "RetryScheduled". FailureReason is
///    what the last attempt answered (NotificationDeliveryLogs), and AttemptCount its attempts.
///  * NotificationDeliveries (Guardian pipeline): "RetryPending" is "RetryScheduled", the rest already
///    matches. FailureReason = ResponsePayload (gateway text).
/// FailureReason is null for anything that went out.
/// Both tables have CreatedAt; results sort newest first.
/// </summary>
public sealed class NotificationHistoryRepository(IDbConnectionFactory dbFactory) : INotificationHistoryRepository
{
    private const int MaxPageSize = 200;

    /// <summary>Statuses that mean the message went out; they carry no reason.</summary>
    private const string SentStatuses = "N'Sent', N'Delivered', N'Acknowledged', N'Read'";

    /// <summary>Both pipelines in one column set, for the company in @TenantId.</summary>
    private const string UnifiedCte = $"""
            WITH erp AS (
                SELECT n.*,
                    CASE
                        WHEN n.DeliveryStatus = N'Pending' AND n.NextRetryAt IS NOT NULL AND n.RetryCount > 0 THEN N'RetryScheduled'
                        WHEN n.DeliveryStatus IS NOT NULL THEN n.DeliveryStatus
                        WHEN n.IsSent = 1 THEN N'Sent'
                        ELSE N'Pending'
                    END AS NormalStatus
                FROM dbo.Notifications n
                WHERE n.IsDeleted = 0 AND n.TenantId = @TenantId
            ),
            unified AS (
                SELECT
                    N'Erp' AS Pipeline,
                    CAST(n.Id AS BIGINT) AS Id,
                    n.TenantId,
                    n.TemplateKey AS EventType,
                    n.Title,
                    ISNULL(n.Channel, N'InApp') AS Channel,
                    CAST(n.NormalStatus AS NVARCHAR(32)) AS Status,
                    -- An SMS to a vehicle's Owner Phone has no user: show the number's last three digits.
                    CAST(COALESCE(u.Email,
                        CASE WHEN n.RecipientPhone IS NOT NULL
                             THEN N'Owner phone ***' + RIGHT(n.RecipientPhone, 3) END) AS NVARCHAR(200)) AS Recipient,
                    (SELECT NULLIF(COUNT(*), 0) FROM dbo.NotificationDeliveryLogs c
                     WHERE c.NotificationId = n.Id AND c.TenantId = @TenantId) AS AttemptCount,
                    CAST(NULL AS NVARCHAR(150)) AS ProviderReference,
                    CASE WHEN n.NormalStatus NOT IN ({SentStatuses}) THEN
                        (SELECT TOP 1 l.Response FROM dbo.NotificationDeliveryLogs l
                         WHERE l.NotificationId = n.Id AND l.TenantId = @TenantId
                         ORDER BY l.CreatedAt DESC, l.Id DESC) END AS FailureReason,
                    n.CreatedAt,
                    COALESCE((SELECT MAX(t.CreatedAt) FROM dbo.NotificationDeliveryLogs t
                              WHERE t.NotificationId = n.Id AND t.TenantId = @TenantId), n.SentDate) AS LastAttemptAt,
                    n.NextRetryAt
                FROM erp n
                LEFT JOIN dbo.Users u
                       ON u.Id = n.UserId AND u.TenantId = n.TenantId AND u.IsDeleted = 0

                UNION ALL

                SELECT
                    N'Guardian' AS Pipeline,
                    d.Id,
                    d.TenantId,
                    CAST(NULL AS NVARCHAR(80)) AS EventType,
                    CAST(NULL AS NVARCHAR(200)) AS Title,
                    d.Channel,
                    CASE WHEN d.Status = N'RetryPending' THEN N'RetryScheduled' ELSE d.Status END AS Status,
                    d.Recipient,
                    d.AttemptCount,
                    d.ProviderReference,
                    CASE WHEN d.Status NOT IN ({SentStatuses}) THEN d.ResponsePayload END AS FailureReason,
                    d.CreatedAt,
                    d.LastAttemptAt,
                    d.NextRetryAt
                FROM dbo.NotificationDeliveries d
                WHERE d.IsDeleted = 0 AND d.TenantId = @TenantId
            )
        """;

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
            {UnifiedCte}
            SELECT COUNT(1) FROM unified x WHERE 1 = 1 {filters};

            {UnifiedCte}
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
        var rows = (await multi.ReadAsync<NotificationHistoryRow>())
            // The columns are UTC; without the kind the page would read them as local time.
            .Select(r => r with
            {
                CreatedAt = Utc(r.CreatedAt),
                LastAttemptAt = Utc(r.LastAttemptAt),
                NextRetryAt = Utc(r.NextRetryAt)
            })
            .ToList();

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
        var rows = (await multi.ReadAsync<NotificationSuppressionRow>())
            .Select(r => r with { CreatedAt = Utc(r.CreatedAt) })
            .ToList();

        return new NotificationSuppressionPage(rows, page, pageSize, total);
    }

    public async Task<NotificationDeliverySummary> GetSummaryAsync(
        int tenantId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0)
            return new NotificationDeliverySummary([], []);

        using var connection = dbFactory.CreateConnection();
        var groups = (await connection.QueryAsync<SummaryRow>(new CommandDefinition(
            $"""
            {UnifiedCte},
            classed AS (
                SELECT x.Channel,
                    CASE WHEN x.Status IN ({SentStatuses}) THEN N'sent'
                         WHEN x.Status = N'Failed' THEN N'failed'
                         WHEN x.Status IN (N'Pending', N'Processing', N'RetryScheduled') THEN N'waiting'
                         ELSE N'not_sent' END AS Outcome,
                    CASE WHEN x.Status IN ({SentStatuses}, N'Pending', N'Processing', N'RetryScheduled') THEN NULL
                         ELSE {DeliveryFailureReasons.ToSqlCase("x.FailureReason")} END AS Reason
                FROM unified x
                WHERE x.CreatedAt >= @From AND x.CreatedAt < @To
            )
            SELECT Channel, Outcome, Reason, COUNT(*) AS Total
            FROM classed
            GROUP BY Channel, Outcome, Reason;
            """,
            new { TenantId = tenantId, From = fromUtc, To = toUtc },
            cancellationToken: cancellationToken))).ToList();

        var channels = groups
            .GroupBy(g => g.Channel, StringComparer.OrdinalIgnoreCase)
            .Select(g => new NotificationChannelSummary(
                g.Key, SumOf(g, "sent"), SumOf(g, "failed"), SumOf(g, "not_sent"), SumOf(g, "waiting")))
            .OrderByDescending(c => c.Sent + c.Failed + c.NotSent + c.Waiting)
            .ToList();

        var reasons = groups
            .Where(g => g.Reason is not null)
            .GroupBy(g => g.Reason!)
            .Select(g => new NotificationReasonSummary(
                g.Key, DeliveryFailureReasons.LabelFor(g.Key), SumOf(g, "failed"), SumOf(g, "not_sent")))
            .OrderByDescending(r => r.Failed)
            .ThenByDescending(r => r.NotSent)
            .ToList();

        return new NotificationDeliverySummary(channels, reasons);

        static int SumOf(IEnumerable<SummaryRow> rows, string outcome) =>
            rows.Where(r => r.Outcome == outcome).Sum(r => r.Total);
    }

    private sealed record SummaryRow(string Channel, string Outcome, string? Reason, int Total);

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime? Utc(DateTime? value) => value is { } v ? Utc(v) : null;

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
        if (DeliveryFailureReasons.IsKnown(query.Reason))
        {
            sb.Append($" AND {prefix}.Status NOT IN ({SentStatuses}, N'Pending', N'Processing', N'RetryScheduled')");
            sb.Append($" AND {DeliveryFailureReasons.ToSqlCase(prefix + ".FailureReason")} = @Reason");
            parameters.Add("Reason", query.Reason);
        }
        return sb.ToString();
    }
}
