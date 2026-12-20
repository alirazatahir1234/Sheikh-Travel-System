using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Upserts AuditEventDefinitions for company management (H2-rest) and plan audit (P3) keys,
/// so they have proper display names on live. Without this, the first use of a key would insert
/// the raw key string inside the caller's transaction, which risks duplicates under concurrency.
/// Idempotent: a second run updates only DisplayName/Category/Severity/Description.
/// </summary>
public static class CompanyAuditEventDefinitionsMigration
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

            foreach (var (eventKey, display, category, severity, description, sort) in new[]
            {
                ("platform.tenant.provision", "Company added", "Platform", "Warning",
                    "A new company was provisioned by SheikhGo staff.", 400),
                ("platform.tenant.update", "Company renamed or plan label changed", "Platform", "Information",
                    "Company display name or plan label was updated.", 401),
                ("platform.tenant.branding_update", "Company contact and locale changed", "Platform", "Information",
                    "Company contact details, country, currency or time zone were updated.", 402),
                ("platform.tenant.activate", "Company switched on", "Platform", "Warning",
                    "Company was switched on by SheikhGo staff.", 410),
                ("platform.tenant.deactivate", "Company switched off", "Platform", "Critical",
                    "Company was switched off by SheikhGo staff.", 411),
                ("platform.tenant.admin_password_reset", "Company administrator password reset", "Security", "Critical",
                    "A company administrator's password was reset by SheikhGo staff.", 412),
                // P3: plan audit keys
                ("billing.plan.archive", "Plan archived", "Billing", "Warning",
                    "A subscription plan was archived and is no longer available to new companies.", 420),
                ("billing.plan.restore", "Plan restored", "Billing", "Warning",
                    "A subscription plan was restored and is available again.", 421),
                ("billing.plan.draft_delete", "Plan draft deleted", "Billing", "Information",
                    "An unpublished plan draft was deleted.", 422),
            })
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    IF EXISTS (SELECT 1 FROM AuditEventDefinitions WHERE EventKey = @EventKey)
                        UPDATE AuditEventDefinitions SET
                            DisplayName = @DisplayName,
                            Category = @Category,
                            Severity = @Severity,
                            Description = COALESCE(Description, @Description),
                            SortOrder = @SortOrder,
                            Visible = 1,
                            IsActive = 1,
                            IsSystem = 1,
                            UpdatedAt = SYSUTCDATETIME()
                        WHERE EventKey = @EventKey;
                    ELSE
                        INSERT INTO AuditEventDefinitions (
                            EventKey, DisplayName, Category, Severity, Description,
                            SortOrder, Visible, IsActive, IsSystem)
                        VALUES (
                            @EventKey, @DisplayName, @Category, @Severity, @Description,
                            @SortOrder, 1, 1, 1);
                    """,
                    new
                    {
                        EventKey = eventKey,
                        DisplayName = display,
                        Category = category,
                        Severity = severity,
                        Description = description,
                        SortOrder = sort
                    },
                    transaction: tx,
                    cancellationToken: cancellationToken));
            }

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        logger.LogInformation(
            "CompanyAuditEventDefinitionsMigration applied: 9 definitions upserted (company management + plan audit).");
    }
}
