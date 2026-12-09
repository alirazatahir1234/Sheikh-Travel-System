using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Guardian AI automatic arming:
/// - New ArmingMode / AutoArmDelayMinutes / AutoArmAt / LastAuthorizedDriverId / LastAuthorizedAt
///   columns on VehicleSecurityProfiles (opt-in — existing rows stay Manual).
/// - New GuardianAiSettings tenant table with AutoArmEnabled flag (default OFF).
/// Idempotent.
/// </summary>
public static class GuardianAutoArmingMigration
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
                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'ArmingMode') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles
                        ADD ArmingMode NVARCHAR(16) NOT NULL
                            CONSTRAINT DF_VehicleSecurityProfiles_ArmingMode DEFAULT (N'ManualDisarmed');

                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'AutoArmDelayMinutes') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles
                        ADD AutoArmDelayMinutes INT NOT NULL
                            CONSTRAINT DF_VehicleSecurityProfiles_AutoArmDelay DEFAULT (10);

                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'AutoArmAt') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles ADD AutoArmAt DATETIME2 NULL;

                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'LastAuthorizedDriverId') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles ADD LastAuthorizedDriverId INT NULL;

                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'LastAuthorizedAt') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles ADD LastAuthorizedAt DATETIME2 NULL;
            END

            IF OBJECT_ID('dbo.GuardianAiSettings', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.GuardianAiSettings (
                    TenantId                   INT NOT NULL PRIMARY KEY,
                    AutoArmEnabled             BIT NOT NULL DEFAULT 0,
                    DefaultAutoArmDelayMinutes INT NOT NULL DEFAULT 10,
                    UpdatedAt                  DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    UpdatedBy                  NVARCHAR(128) NULL,
                    CONSTRAINT FK_GuardianAiSettings_Tenants
                        FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
            END
            """, cancellationToken: cancellationToken));

        // Second batch: the ArmingMode column must exist before the backfill reads it.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL
               AND COL_LENGTH('dbo.VehicleSecurityProfiles', 'ArmingMode') IS NOT NULL
            BEGIN
                -- Rows currently armed = ManualArmed; everything else = ManualDisarmed (default).
                -- Automatic mode is never set by migration; admins opt in per vehicle.
                UPDATE dbo.VehicleSecurityProfiles
                SET ArmingMode = N'ManualArmed'
                WHERE IsDeleted = 0
                  AND IsArmed = 1
                  AND ArmingMode = N'ManualDisarmed';
            END

            IF OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL
               AND COL_LENGTH('dbo.VehicleSecurityProfiles', 'AutoArmAt') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM sys.indexes
                               WHERE name = 'IX_VehicleSecurityProfiles_AutoArmAt'
                                 AND object_id = OBJECT_ID('dbo.VehicleSecurityProfiles'))
                CREATE INDEX IX_VehicleSecurityProfiles_AutoArmAt
                    ON dbo.VehicleSecurityProfiles (TenantId, AutoArmAt)
                    WHERE IsDeleted = 0 AND AutoArmAt IS NOT NULL;
            """, cancellationToken: cancellationToken));

        logger.LogInformation("GuardianAutoArmingMigration applied successfully.");
    }
}
