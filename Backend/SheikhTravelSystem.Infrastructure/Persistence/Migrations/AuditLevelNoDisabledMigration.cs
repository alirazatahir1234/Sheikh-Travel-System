using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Normalizes all audit.level policy values: 'Disabled' becomes 'Always', casing is canonicalized.
/// Writes one AuditEvents row per company whose level actually changed (not just casing fixes).
/// Updates the SecurityPolicyDefinitions description and default.
/// Idempotent: a second run changes nothing.
/// </summary>
public static class AuditLevelNoDisabledMigration
{
    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();

        try
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "SET XACT_ABORT ON;", transaction: tx, cancellationToken: cancellationToken));

            // 1) Update the SecurityPolicyDefinitions description and ensure DefaultValue is valid.
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE SecurityPolicyDefinitions
                SET Description = N'Always | Errors | Critical. Security events are always recorded.',
                    DefaultValue = CASE
                        WHEN DefaultValue COLLATE Latin1_General_BIN2 IN (N'Always', N'Errors', N'Critical')
                        THEN DefaultValue
                        ELSE N'Always'
                    END,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE PolicyKey = N'audit.level';
                """, transaction: tx, cancellationToken: cancellationToken));

            // 2) Ensure the security.policy.update definition exists (FK guard).
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (SELECT 1 FROM AuditEventDefinitions WHERE EventKey = N'security.policy.update')
                    INSERT INTO AuditEventDefinitions (
                        EventKey, DisplayName, Category, Severity, Description,
                        SortOrder, Visible, IsActive, IsSystem)
                    VALUES (
                        N'security.policy.update', N'Security policy changed', N'Security', N'Warning',
                        N'A company security policy was changed.',
                        350, 1, 1, 1);
                """, transaction: tx, cancellationToken: cancellationToken));

            // 3) Normalize all audit.level values. Use binary collation to catch case mismatches.
            //    NULL rows mean "use the default" and are left alone.
            //    Capture the old values for audit rows.
            var changed = await connection.QueryAsync<(int TenantId, string OldValue, string NewValue)>(new CommandDefinition("""
                DECLARE @Changes TABLE (TenantId INT, OldValue NVARCHAR(100), NewValue NVARCHAR(100));

                UPDATE tsp
                SET PolicyValue = CASE LOWER(LTRIM(RTRIM(tsp.PolicyValue)))
                        WHEN 'always' THEN N'Always'
                        WHEN 'errors' THEN N'Errors'
                        WHEN 'critical' THEN N'Critical'
                        ELSE N'Always'
                    END,
                    UpdatedDate = SYSUTCDATETIME()
                OUTPUT INSERTED.TenantId, DELETED.PolicyValue, INSERTED.PolicyValue INTO @Changes
                FROM TenantSecurityPolicies tsp
                WHERE tsp.PolicyKey = N'audit.level'
                  AND tsp.PolicyValue IS NOT NULL
                  AND tsp.PolicyValue COLLATE Latin1_General_BIN2 NOT IN (N'Always', N'Errors', N'Critical');

                SELECT TenantId, OldValue, NewValue FROM @Changes;
                """, transaction: tx, cancellationToken: cancellationToken));

            var changedList = changed.ToList();

            // 4) Write one audit row per company whose level was truly changed
            //    (not just a casing fix like 'always' -> 'Always').
            foreach (var row in changedList)
            {
                var oldNormalized = row.OldValue?.Trim().ToLowerInvariant() ?? "";
                // Skip if only casing changed (e.g. 'critical' -> 'Critical')
                if (oldNormalized is "always" or "errors" or "critical")
                    continue;

                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO AuditEvents (
                        TenantId, TargetTenantId, EventKey, EntityType, EntityId,
                        Action, OldValues, NewValues, Success, Message, CreatedOn)
                    VALUES (
                        @TenantId, @TenantId, N'security.policy.update', N'SecurityPolicy', @TenantId,
                        N'Update',
                        N'{"audit.level":"' + STRING_ESCAPE(@OldValue, 'json') + N'"}',
                        N'{"audit.level":"' + STRING_ESCAPE(@NewValue, 'json') + N'"}',
                        1,
                        N'Audit level raised by the system: Disabled is no longer allowed',
                        SYSUTCDATETIME());
                    """, new { row.TenantId, row.OldValue, row.NewValue },
                    transaction: tx, cancellationToken: cancellationToken));
            }

            tx.Commit();

            if (changedList.Count > 0)
            {
                var ids = string.Join(", ", changedList.Select(c => c.TenantId));
                logger.LogInformation(
                    "AuditLevelNoDisabledMigration: normalized {Count} companies: [{Ids}]",
                    changedList.Count, ids);
            }
            else
            {
                logger.LogInformation("AuditLevelNoDisabledMigration: no changes needed.");
            }
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }
}
