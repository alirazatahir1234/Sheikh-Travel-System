using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// SEC2 — copies non-default values from the legacy TenantSecuritySettings table into the
/// new TenantSecurityPolicies key-value store so Security Center shows what each company
/// had before the migration.
///
/// Mapping (legacy column → policy key):
///   IsMfaRequired         → compliance.mfa_required
///   SessionTimeoutMinutes → session.idle_timeout_minutes
///   IsGdprEnabled         → compliance.gdpr_logging
///   IsAuditLoggingEnabled → audit.level  (true→Always, false→Errors)
///   IsVatEnabled          → compliance.vat_enabled
///
/// Skipped by design: PasswordExpiryDays (startup seeder resets it every restart).
///
/// Only inserts where no row exists yet — never overwrites a manual Security Center change.
/// </summary>
public static class TenantSecurityPolicyLegacyBackfillMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory, ILogger logger, CancellationToken ct)
    {
        using var connection = dbFactory.CreateConnection();
        connection.Open();
        using var tx = connection.BeginTransaction();

        // Guard: only run if TenantSecuritySettings exists
        var tableExists = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN OBJECT_ID('TenantSecuritySettings', 'U') IS NOT NULL THEN 1 ELSE 0 END
            """, transaction: tx, cancellationToken: ct));

        if (tableExists == 0)
        {
            logger.LogInformation("TenantSecurityPolicyLegacyBackfillMigration: TenantSecuritySettings table not found, skipping.");
            tx.Commit();
            return;
        }

        // Backfill each mapping. INSERT only where no TenantSecurityPolicies row exists yet.
        // Each statement handles one column→key mapping.

        // IsMfaRequired → compliance.mfa_required
        var mfaCount = await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO TenantSecurityPolicies (TenantId, PolicyKey, PolicyValue, UpdatedBy, UpdatedDate)
            SELECT s.TenantId,
                   'compliance.mfa_required',
                   CASE WHEN s.IsMfaRequired = 1 THEN 'true' ELSE 'false' END,
                   'migration',
                   GETUTCDATE()
            FROM TenantSecuritySettings s
            WHERE NOT EXISTS (
                SELECT 1 FROM TenantSecurityPolicies p
                WHERE p.TenantId = s.TenantId AND p.PolicyKey = 'compliance.mfa_required'
            )
            """, transaction: tx, cancellationToken: ct));

        // SessionTimeoutMinutes → session.idle_timeout_minutes
        var sessionCount = await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO TenantSecurityPolicies (TenantId, PolicyKey, PolicyValue, UpdatedBy, UpdatedDate)
            SELECT s.TenantId,
                   'session.idle_timeout_minutes',
                   CAST(ISNULL(s.SessionTimeoutMinutes, 30) AS NVARCHAR(10)),
                   'migration',
                   GETUTCDATE()
            FROM TenantSecuritySettings s
            WHERE NOT EXISTS (
                SELECT 1 FROM TenantSecurityPolicies p
                WHERE p.TenantId = s.TenantId AND p.PolicyKey = 'session.idle_timeout_minutes'
            )
            """, transaction: tx, cancellationToken: ct));

        // IsGdprEnabled → compliance.gdpr_logging
        var gdprCount = await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO TenantSecurityPolicies (TenantId, PolicyKey, PolicyValue, UpdatedBy, UpdatedDate)
            SELECT s.TenantId,
                   'compliance.gdpr_logging',
                   CASE WHEN s.IsGdprEnabled = 1 THEN 'true' ELSE 'false' END,
                   'migration',
                   GETUTCDATE()
            FROM TenantSecuritySettings s
            WHERE NOT EXISTS (
                SELECT 1 FROM TenantSecurityPolicies p
                WHERE p.TenantId = s.TenantId AND p.PolicyKey = 'compliance.gdpr_logging'
            )
            """, transaction: tx, cancellationToken: ct));

        // IsAuditLoggingEnabled → audit.level (true→Always, false→Errors)
        var auditCount = await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO TenantSecurityPolicies (TenantId, PolicyKey, PolicyValue, UpdatedBy, UpdatedDate)
            SELECT s.TenantId,
                   'audit.level',
                   CASE WHEN s.IsAuditLoggingEnabled = 1 THEN 'Always' ELSE 'Errors' END,
                   'migration',
                   GETUTCDATE()
            FROM TenantSecuritySettings s
            WHERE NOT EXISTS (
                SELECT 1 FROM TenantSecurityPolicies p
                WHERE p.TenantId = s.TenantId AND p.PolicyKey = 'audit.level'
            )
            """, transaction: tx, cancellationToken: ct));

        // IsVatEnabled → compliance.vat_enabled
        var vatCount = await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO TenantSecurityPolicies (TenantId, PolicyKey, PolicyValue, UpdatedBy, UpdatedDate)
            SELECT s.TenantId,
                   'compliance.vat_enabled',
                   CASE WHEN s.IsVatEnabled = 1 THEN 'true' ELSE 'false' END,
                   'migration',
                   GETUTCDATE()
            FROM TenantSecuritySettings s
            WHERE NOT EXISTS (
                SELECT 1 FROM TenantSecurityPolicies p
                WHERE p.TenantId = s.TenantId AND p.PolicyKey = 'compliance.vat_enabled'
            )
            """, transaction: tx, cancellationToken: ct));

        tx.Commit();

        logger.LogInformation(
            "TenantSecurityPolicyLegacyBackfillMigration: backfilled MFA={Mfa}, Session={Session}, GDPR={Gdpr}, Audit={Audit}, VAT={Vat} rows.",
            mfaCount, sessionCount, gdprCount, auditCount, vatCount);
    }
}
