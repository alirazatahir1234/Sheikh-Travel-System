using System.Data;
using Azure.Storage.Blobs;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Infrastructure.Services.Tenants;

/// <summary>
/// Previews and runs the permanent delete of an archived company (plan from <see cref="TenantPurgePlanner"/>).
/// Rows go in batches, each batch its own short transaction, so millions of GPS rows neither lock the
/// database nor time out. Every step can run again, so a stopped delete simply carries on.
/// </summary>
public sealed class TenantPurgeService(
    IDbConnectionFactory dbFactory,
    IServiceProvider services,
    TenantPurgeSignal signal,
    ILogger<TenantPurgeService> logger) : ITenantPurgeService
{
    public const int BatchSize = 5000;
    private const int CommandTimeoutSeconds = 300;

    public void Wake() => signal.Wake();

    public async Task<TenantPurgePreviewDto> PreviewAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var status = await LoadStatusAsync(connection, tenantId, cancellationToken)
                     ?? throw new InvalidOperationException($"Company {tenantId} does not exist.");
        var plan = await LoadPlanAsync(connection, cancellationToken);
        var p = new { TenantId = tenantId };

        var deleted = new List<TenantPurgeTableDto>();
        foreach (var step in plan.DeleteOrder)
        {
            var rows = await Scalar(connection, $"SELECT COUNT_BIG(*) FROM {step.QuotedTable} WHERE {step.Where}", p, cancellationToken);
            if (rows > 0) deleted.Add(new TenantPurgeTableDto(Name(step.TableKey), rows));
        }

        var kept = new List<TenantPurgeTableDto>();
        foreach (var key in plan.KeptTenantTables)
        {
            var rows = await Scalar(connection, $"SELECT COUNT_BIG(*) FROM {QuoteKey(key)} WHERE [TenantId] = @TenantId", p, cancellationToken);
            if (rows > 0) kept.Add(new TenantPurgeTableDto(Name(key), rows));
        }

        var cleared = new List<TenantPurgeTableDto>();
        foreach (var clear in plan.Clears)
        {
            var rows = await Scalar(connection, $"SELECT COUNT_BIG(*) FROM {clear.QuotedTable} WHERE {clear.Where}", p, cancellationToken);
            if (rows > 0) cleared.Add(new TenantPurgeTableDto(clear.Reason, rows));
        }

        var blockers = await FindBlockersAsync(connection, plan, tenantId, cancellationToken);
        var protectedReason = TenantDeletionRules.WhyProtected(tenantId, await LoadProtectionAsync(connection, tenantId, cancellationToken));

        return new TenantPurgePreviewDto(
            tenantId, status.Name, status.State,
            deleted.Sum(d => d.Rows),
            deleted.OrderByDescending(d => d.Rows).ToList(),
            kept.OrderByDescending(k => k.Rows).ToList(),
            cleared,
            blockers,
            protectedReason,
            status.PurgeError);
    }

    /// <summary>Runs a requested delete to the end. Throws on failure; the worker records the error.</summary>
    public async Task<long> PurgeAsync(int tenantId, CancellationToken cancellationToken)
    {
        if (tenantId == PlatformTenant.Id)
            throw new InvalidOperationException("The platform company cannot be deleted.");

        using var connection = dbFactory.CreateConnection();
        var status = await LoadStatusAsync(connection, tenantId, cancellationToken);
        if (status?.State is not TenantDeletionState.Deleting)
            throw new InvalidOperationException($"Company {tenantId} is not waiting for a permanent delete.");

        var plan = await LoadPlanAsync(connection, cancellationToken);
        var blockers = await FindBlockersAsync(connection, plan, tenantId, cancellationToken);
        if (blockers.Count > 0)
            throw new InvalidOperationException("The delete cannot run: " + string.Join(" ", blockers));

        var p = new { TenantId = tenantId };
        foreach (var clear in plan.Clears)
        {
            await Batched(connection,
                $"UPDATE TOP ({BatchSize}) {clear.QuotedTable} SET {TenantPurgePlanner.Col(clear.Column)} = NULL WHERE {clear.Where}",
                p, cancellationToken);
        }

        long total = 0;
        foreach (var step in plan.DeleteOrder)
        {
            var removed = await Batched(connection, $"DELETE TOP ({BatchSize}) FROM {step.QuotedTable} WHERE {step.Where}", p, cancellationToken);
            if (removed > 0) logger.LogInformation("Company {TenantId} delete: {Rows} rows from {Table}", tenantId, removed, step.TableKey);
            total += removed;
        }

        await DeleteFilesAsync(tenantId, cancellationToken);

        // The record stays (the audit log points at it) as a tombstone; the sign-in address is freed.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE Tenants
            SET Status = N'Deleted', IsActive = 0, Slug = CONCAT(N'deleted-', Id),
                PurgedAt = SYSUTCDATETIME(), PurgedByUserId = PurgeRequestedByUserId, PurgeError = NULL,
                UpdatedAt = GETUTCDATE()
            WHERE Id = @TenantId AND Id <> 1 AND DeletedAt IS NOT NULL;

            -- Branding now lives in TenantBranding (already deleted above); older databases still carry it here.
            IF COL_LENGTH('Tenants', 'LogoUrl') IS NOT NULL
                EXEC sp_executesql N'UPDATE Tenants SET LogoUrl = NULL WHERE Id = @Id', N'@Id INT', @Id = @TenantId;
            IF COL_LENGTH('Tenants', 'PrimaryColor') IS NOT NULL
                EXEC sp_executesql N'UPDATE Tenants SET PrimaryColor = NULL WHERE Id = @Id', N'@Id INT', @Id = @TenantId;
            IF COL_LENGTH('Tenants', 'EnabledModulesJson') IS NOT NULL
                EXEC sp_executesql N'UPDATE Tenants SET EnabledModulesJson = NULL WHERE Id = @Id', N'@Id INT', @Id = @TenantId;
            """, p, commandTimeout: CommandTimeoutSeconds, cancellationToken: cancellationToken));

        return total;
    }

    private static async Task<List<string>> FindBlockersAsync(
        IDbConnection connection, TenantPurgePlan plan, int tenantId, CancellationToken ct)
    {
        var blockers = new List<string>(plan.StructuralBlockers);
        foreach (var check in plan.Checks)
        {
            var rows = await Scalar(connection, check.CountSql, new { TenantId = tenantId }, ct);
            if (rows > 0) blockers.Add($"{rows:N0} {check.Message}");
        }
        return blockers;
    }

    private async Task DeleteFilesAsync(int tenantId, CancellationToken ct)
    {
        // Only on Azure; local development storage is left alone.
        var blobs = services.GetService<BlobServiceClient>();
        if (blobs is null) return;

        var prefix = $"tenant-{tenantId}/";
        await foreach (var container in blobs.GetBlobContainersAsync(cancellationToken: ct))
        {
            var client = blobs.GetBlobContainerClient(container.Name);
            var count = 0;
            await foreach (var blob in client.GetBlobsAsync(prefix: prefix, cancellationToken: ct))
            {
                await client.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: ct);
                count++;
            }
            if (count > 0) logger.LogInformation("Company {TenantId} delete: {Count} files from {Container}", tenantId, count, container.Name);
        }
    }

    private static async Task<long> Batched(IDbConnection connection, string sql, object args, CancellationToken ct)
    {
        long total = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var n = await connection.ExecuteAsync(new CommandDefinition(sql, args, commandTimeout: CommandTimeoutSeconds, cancellationToken: ct));
            total += n;
            if (n < BatchSize) return total;
        }
    }

    private static Task<long> Scalar(IDbConnection connection, string sql, object args, CancellationToken ct) =>
        connection.ExecuteScalarAsync<long>(new CommandDefinition(sql, args, commandTimeout: CommandTimeoutSeconds, cancellationToken: ct));

    private static Task<TenantDeletionStatusRow?> LoadStatusAsync(IDbConnection connection, int tenantId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<TenantDeletionStatusRow>(new CommandDefinition(
            "SELECT Id, Name, DeletedAt, PurgeRequestedAt, PurgedAt, PurgeError FROM Tenants WHERE Id = @TenantId",
            new { TenantId = tenantId }, cancellationToken: ct));

    private static Task<TenantDeletionProtectionFacts> LoadProtectionAsync(IDbConnection connection, int tenantId, CancellationToken ct) =>
        connection.QuerySingleAsync<TenantDeletionProtectionFacts>(new CommandDefinition("""
            SELECT
                (SELECT TOP 1 s.Status FROM TenantSubscriptions s WHERE s.TenantId = @TenantId) AS SubscriptionStatus,
                CAST(ISNULL((SELECT TOP 1 CASE WHEN ISNULL(s.MonthlyAmount, 0) > 0 THEN s.MonthlyAmount ELSE ISNULL(s.UnitPrice, 0) END
                             FROM TenantSubscriptions s WHERE s.TenantId = @TenantId), 0) AS DECIMAL(18, 2)) AS SubscriptionAmount,
                (SELECT COUNT(*) FROM TenantInvoices i WHERE i.TenantId = @TenantId AND i.Kind = N'Invoice'
                   AND i.Status IN (N'Open', N'PartiallyPaid') AND i.Amount - i.AmountPaid > 0) AS UnpaidInvoiceCount,
                CAST(ISNULL((SELECT SUM(i.Amount - i.AmountPaid) FROM TenantInvoices i WHERE i.TenantId = @TenantId AND i.Kind = N'Invoice'
                   AND i.Status IN (N'Open', N'PartiallyPaid') AND i.Amount - i.AmountPaid > 0), 0) AS DECIMAL(18, 2)) AS UnpaidBalance,
                (SELECT TOP 1 i.CurrencyCode FROM TenantInvoices i WHERE i.TenantId = @TenantId AND i.Kind = N'Invoice'
                   AND i.Status IN (N'Open', N'PartiallyPaid') AND i.Amount - i.AmountPaid > 0) AS CurrencyCode
            """, new { TenantId = tenantId }, cancellationToken: ct));

    private static async Task<TenantPurgePlan> LoadPlanAsync(IDbConnection connection, CancellationToken ct)
    {
        var tables = (await connection.QueryAsync<PurgeTableInfo>(new CommandDefinition("""
            SELECT s.name AS [Schema], t.name AS [Name],
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = t.object_id AND c.name = N'TenantId')
                             THEN 1 ELSE 0 END AS bit) AS HasTenantId,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.triggers tr
                                          JOIN sys.trigger_events te ON te.object_id = tr.object_id
                                          WHERE tr.parent_id = t.object_id AND te.type_desc = N'DELETE')
                             THEN 1 ELSE 0 END AS bit) AS HasDeleteTrigger
            FROM sys.tables t
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE t.is_ms_shipped = 0
            """, cancellationToken: ct))).ToList();

        var fks = (await connection.QueryAsync<PurgeForeignKey>(new CommandDefinition("""
            SELECT fk.name AS [Name],
                   OBJECT_SCHEMA_NAME(fk.parent_object_id) AS ChildSchema, OBJECT_NAME(fk.parent_object_id) AS ChildTable,
                   pc.name AS ChildColumn, pc.is_nullable AS ChildNullable,
                   OBJECT_SCHEMA_NAME(fk.referenced_object_id) AS ParentSchema, OBJECT_NAME(fk.referenced_object_id) AS ParentTable,
                   rc.name AS ParentColumn,
                   (SELECT COUNT(*) FROM sys.foreign_key_columns x WHERE x.constraint_object_id = fk.object_id) AS ColumnCount
            FROM sys.foreign_keys fk
            JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id AND fkc.constraint_column_id = 1
            JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
            JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
            WHERE fk.is_disabled = 0
            """, cancellationToken: ct))).ToList();

        return TenantPurgePlanner.Build(tables, fks);
    }

    private static string Name(string key) => key[(key.IndexOf('.') + 1)..];

    private static string QuoteKey(string key) => TenantPurgePlanner.Quote(key[..key.IndexOf('.')], Name(key));
}

/// <summary>Lets a purge request wake the worker immediately.</summary>
public sealed class TenantPurgeSignal
{
    private readonly SemaphoreSlim _semaphore = new(0, 1);

    public void Wake()
    {
        try { _semaphore.Release(); }
        catch (SemaphoreFullException) { /* already awake */ }
    }

    public Task WaitAsync(TimeSpan timeout, CancellationToken ct) => _semaphore.WaitAsync(timeout, ct);
}

/// <summary>
/// Picks up companies marked for permanent delete and runs them one at a time. Survives an API restart:
/// the request is a column on <c>Tenants</c>, so an unfinished delete carries on at the next start.
/// </summary>
public sealed class TenantPurgeWorker(
    IServiceProvider services,
    IDbConnectionFactory dbFactory,
    TenantPurgeSignal signal,
    ILogger<TenantPurgeWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunPendingAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Company delete worker pass failed."); }

            try { await signal.WaitAsync(PollInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task RunPendingAsync(CancellationToken ct)
    {
        List<PendingPurge> pending;
        using (var connection = dbFactory.CreateConnection())
        {
            pending = (await connection.QueryAsync<PendingPurge>(new CommandDefinition("""
                SELECT Id, PurgeRequestedByUserId FROM Tenants
                WHERE PurgeRequestedAt IS NOT NULL AND PurgedAt IS NULL AND PurgeError IS NULL
                  AND DeletedAt IS NOT NULL AND Id <> 1
                ORDER BY PurgeRequestedAt
                """, cancellationToken: ct))).ToList();
        }

        foreach (var (tenantId, userId) in pending)
        {
            ct.ThrowIfCancellationRequested();
            using var scope = services.CreateScope();
            var purge = scope.ServiceProvider.GetRequiredService<TenantPurgeService>();
            var audit = scope.ServiceProvider.GetRequiredService<IAuditEngine>();
            try
            {
                logger.LogWarning("Permanent delete of company {TenantId} started.", tenantId);
                var rows = await purge.PurgeAsync(tenantId, ct);
                logger.LogWarning("Permanent delete of company {TenantId} finished: {Rows} rows.", tenantId, rows);
                await RecordAsync(audit, new AuditEventWrite(
                    EventKey: AuditEventKeys.TenantPurged, EntityType: "Tenant", EntityId: tenantId, Action: "Purged",
                    NewValues: $$"""{"rowsDeleted":{{rows}}}""", Message: $"Company {tenantId} permanently deleted ({rows} rows).",
                    TenantId: tenantId, TargetTenantId: tenantId, UserId: userId), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Permanent delete of company {TenantId} failed.", tenantId);
                var message = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                using (var connection = dbFactory.CreateConnection())
                {
                    await connection.ExecuteAsync(new CommandDefinition(
                        "UPDATE Tenants SET PurgeError = @Message WHERE Id = @Id AND PurgedAt IS NULL",
                        new { Id = tenantId, Message = message }, cancellationToken: ct));
                }
                await RecordAsync(audit, new AuditEventWrite(
                    EventKey: AuditEventKeys.TenantPurgeFailed, EntityType: "Tenant", EntityId: tenantId, Action: "PurgeFailed",
                    Success: false, Message: message, TenantId: tenantId, TargetTenantId: tenantId, UserId: userId), ct);
            }
        }
    }

    /// <summary>The delete itself is already done or recorded on the company; a failed audit write must not undo that.</summary>
    private async Task RecordAsync(IAuditEngine audit, AuditEventWrite write, CancellationToken ct)
    {
        try { await audit.RecordAsync(write, ct); }
        catch (Exception ex) { logger.LogError(ex, "Audit write {EventKey} for company {TenantId} failed.", write.EventKey, write.EntityId); }
    }

    private sealed record PendingPurge(int Id, int? PurgeRequestedByUserId);
}
