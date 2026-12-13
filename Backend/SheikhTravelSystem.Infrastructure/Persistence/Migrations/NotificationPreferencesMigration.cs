using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Per-tenant notification preferences — one row per (TenantId, EventCode). Lets a tenant
/// turn SMS, Push or Web off for a specific event type without disabling the whole module,
/// and apply a daily quiet-hours window to SMS (push and web continue). Critical security
/// events (sos, unauthorized_ignition, towing, tamper, power disconnection) default to
/// CriticalOverride = 1 so quiet hours never silence a theft alert.
///
/// The table is named TenantNotificationEventPreferences because dbo.NotificationPreferences
/// already exists (per-user channel switches, NotificationCenterV2Migration) with other columns.
///
/// Rows missing from this table mean "no preference set — fall back to AiCooldownRules /
/// request-declared channels", so the migration is a schema-only add. Pattern follows
/// FatigueTenantSettings + the just-shipped GuardianAiSettings (release 2026-12-09).
/// </summary>
public static class NotificationPreferencesMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.TenantNotificationEventPreferences', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.TenantNotificationEventPreferences (
                    TenantId              INT          NOT NULL,
                    EventCode             NVARCHAR(64) NOT NULL,
                    SmsEnabled            BIT          NOT NULL DEFAULT 1,
                    PushEnabled           BIT          NOT NULL DEFAULT 1,
                    WebEnabled            BIT          NOT NULL DEFAULT 1,
                    QuietHoursStartHour   INT          NULL,
                    QuietHoursEndHour     INT          NULL,
                    CriticalOverride      BIT          NOT NULL DEFAULT 1,
                    UpdatedAt             DATETIME2    NOT NULL DEFAULT SYSUTCDATETIME(),
                    UpdatedBy             NVARCHAR(128) NULL,
                    CONSTRAINT PK_TenantNotificationEventPreferences PRIMARY KEY (TenantId, EventCode),
                    CONSTRAINT FK_TenantNotificationEventPreferences_Tenants
                        FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT CK_TenantNotificationEventPreferences_QuietStart
                        CHECK (QuietHoursStartHour IS NULL OR (QuietHoursStartHour BETWEEN 0 AND 23)),
                    CONSTRAINT CK_TenantNotificationEventPreferences_QuietEnd
                        CHECK (QuietHoursEndHour IS NULL OR (QuietHoursEndHour BETWEEN 0 AND 23))
                );
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation("NotificationPreferencesMigration applied successfully.");
    }
}
