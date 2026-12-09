using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Guardian AI automatic alerting:
/// per-vehicle owner (user + phone) on VehicleSecurityProfiles, the alert text and target user on
/// NotificationDeliveries (retries no longer resend the provider's error), a persisted monitor
/// watermark, and default rules for towing and GPS signal loss.
/// </summary>
public static class GuardianAiAlertingMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'OwnerUserId') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles ADD OwnerUserId INT NULL;
                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'OwnerPhone') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles ADD OwnerPhone NVARCHAR(20) NULL;
            END

            IF OBJECT_ID('dbo.NotificationDeliveries', 'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('dbo.NotificationDeliveries', 'Message') IS NULL
                    ALTER TABLE dbo.NotificationDeliveries ADD Message NVARCHAR(1000) NULL;
                IF COL_LENGTH('dbo.NotificationDeliveries', 'RecipientUserId') IS NULL
                    ALTER TABLE dbo.NotificationDeliveries ADD RecipientUserId INT NULL;
            END

            IF OBJECT_ID('dbo.GuardianMonitorState', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.GuardianMonitorState (
                    Name NVARCHAR(64) NOT NULL PRIMARY KEY,
                    LastValue BIGINT NOT NULL,
                    UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                );
            END
            """, cancellationToken: cancellationToken));

        // Separate batch: the columns added above must exist before an index can use them.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.NotificationDeliveries', 'U') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.indexes
                               WHERE name = 'IX_NotificationDeliveries_Alert_Level'
                                 AND object_id = OBJECT_ID('dbo.NotificationDeliveries'))
                CREATE INDEX IX_NotificationDeliveries_Alert_Level
                    ON dbo.NotificationDeliveries (SecurityAlertId, EscalationLevel)
                    WHERE IsDeleted = 0;
            """, cancellationToken: cancellationToken));

        var rules = new (string RuleKey, string Name, string EventType, string Severity, int RiskPoints, int Cooldown)[]
        {
            ("guardian_towing", "Unexpected Vehicle Towing", "towing", "High", 50, 10),
            ("guardian_gps_signal_loss", "GPS Signal Loss", "gps_signal_loss", "Medium", 30, 15)
        };

        foreach (var r in rules)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF OBJECT_ID('dbo.SecurityRules', 'U') IS NOT NULL
                   AND NOT EXISTS (
                        SELECT 1 FROM dbo.SecurityRules
                        WHERE RuleKey = @RuleKey AND TenantId IS NULL AND IsDeleted = 0)
                INSERT INTO dbo.SecurityRules
                    (TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled)
                VALUES
                    (NULL, NULL, @RuleKey, @Name, @EventType, @Severity, @RiskPoints, @Cooldown, 1);
                """,
                new { r.RuleKey, r.Name, r.EventType, r.Severity, r.RiskPoints, r.Cooldown },
                cancellationToken: cancellationToken));
        }

        // The owner is the person Guardian alerts first, so OWNER needs to see alerts, confirm
        // "this was me" (acknowledge), arm vehicles and report theft. Immobilize stays SUPER_ADMIN-only.
        var hasRbac = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN OBJECT_ID('dbo.Permissions', 'U') IS NOT NULL
                         AND OBJECT_ID('dbo.Roles', 'U') IS NOT NULL
                         AND OBJECT_ID('dbo.RolePermissions', 'U') IS NOT NULL
                THEN 1 ELSE 0 END
            """, cancellationToken: cancellationToken)) == 1;
        if (hasRbac)
        {
            await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
                connection, "OWNER", GuardianPermissions.All, cancellationToken);
        }

        logger.LogInformation("GuardianAiAlertingMigration applied successfully.");
    }
}
