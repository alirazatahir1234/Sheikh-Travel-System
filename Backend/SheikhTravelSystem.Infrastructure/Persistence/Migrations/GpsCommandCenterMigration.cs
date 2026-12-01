using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Command Center: lifecycle fields on GpsDeviceCommands (expiry, arming, note, source, bulk batch)
/// and per-company safety settings. Idempotent — safe to re-run.
/// </summary>
public static class GpsCommandCenterMigration
{
    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('GpsDeviceCommands', 'ExpiresAt') IS NULL
                ALTER TABLE GpsDeviceCommands ADD ExpiresAt DATETIME2 NULL;
            IF COL_LENGTH('GpsDeviceCommands', 'ArmedAt') IS NULL
                ALTER TABLE GpsDeviceCommands ADD ArmedAt DATETIME2 NULL;
            IF COL_LENGTH('GpsDeviceCommands', 'ArmedReason') IS NULL
                ALTER TABLE GpsDeviceCommands ADD ArmedReason NVARCHAR(200) NULL;
            IF COL_LENGTH('GpsDeviceCommands', 'Note') IS NULL
                ALTER TABLE GpsDeviceCommands ADD Note NVARCHAR(500) NULL;
            IF COL_LENGTH('GpsDeviceCommands', 'Source') IS NULL
                ALTER TABLE GpsDeviceCommands ADD Source NVARCHAR(30) NULL;
            IF COL_LENGTH('GpsDeviceCommands', 'BatchId') IS NULL
                ALTER TABLE GpsDeviceCommands ADD BatchId UNIQUEIDENTIFIER NULL;
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsDeviceCommands_StatusExpires')
                CREATE INDEX IX_GpsDeviceCommands_StatusExpires ON GpsDeviceCommands(Status, ExpiresAt) WHERE IsDeleted = 0;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsDeviceCommands_BatchId')
                CREATE INDEX IX_GpsDeviceCommands_BatchId ON GpsDeviceCommands(BatchId) WHERE BatchId IS NOT NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsDeviceCommands_TenantRequested')
                CREATE INDEX IX_GpsDeviceCommands_TenantRequested ON GpsDeviceCommands(TenantId, RequestedAt DESC) WHERE IsDeleted = 0;
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'GpsCommandCenterSettings')
            CREATE TABLE GpsCommandCenterSettings (
                TenantId INT NOT NULL CONSTRAINT PK_GpsCommandCenterSettings PRIMARY KEY,
                EngineCutoffMaxSpeedKmh DECIMAL(5,1) NOT NULL CONSTRAINT DF_GpsCmdSettings_Speed DEFAULT 10,
                MaxPositionAgeMinutes INT NOT NULL CONSTRAINT DF_GpsCmdSettings_PosAge DEFAULT 10,
                RequireApprovalForCritical BIT NOT NULL CONSTRAINT DF_GpsCmdSettings_Approval DEFAULT 1,
                CriticalExpiryMinutes INT NOT NULL CONSTRAINT DF_GpsCmdSettings_CritExpiry DEFAULT 10,
                ArmedMaxMinutes INT NOT NULL CONSTRAINT DF_GpsCmdSettings_ArmedMax DEFAULT 120,
                ApprovalTimeoutMinutes INT NOT NULL CONSTRAINT DF_GpsCmdSettings_ApprovalTimeout DEFAULT 60,
                UpdatedBy NVARCHAR(100) NULL,
                UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsCmdSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
            );
            """, cancellationToken: cancellationToken));

        logger.LogInformation("GpsCommandCenterMigration applied successfully.");
    }
}
