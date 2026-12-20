using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Phase 1 SMS gateway: tracks provider message id and send time so a later DLR callback
/// can transition a NotificationQueue row from Sent to Delivered/Failed, and adds a
/// tenant-scoped provider override table (ProviderKey + SenderId + a Key Vault secret
/// reference — API keys are never stored here).
/// </summary>
public static class SmsGatewayDlrAndTenantProviderMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'GpsAlerts.NotificationQueue', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH(N'GpsAlerts.NotificationQueue', N'ProviderMessageId') IS NULL
                    ALTER TABLE GpsAlerts.NotificationQueue ADD ProviderMessageId NVARCHAR(100) NULL;
                IF COL_LENGTH(N'GpsAlerts.NotificationQueue', N'SentAtUtc') IS NULL
                    ALTER TABLE GpsAlerts.NotificationQueue ADD SentAtUtc DATETIME2 NULL;
                IF COL_LENGTH(N'GpsAlerts.NotificationQueue', N'ProviderName') IS NULL
                    ALTER TABLE GpsAlerts.NotificationQueue ADD ProviderName NVARCHAR(50) NULL;
            END
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'GpsAlerts.NotificationQueue', N'U') IS NOT NULL
               AND NOT EXISTS (
                   SELECT 1 FROM sys.indexes
                   WHERE name = N'IX_GpsAlerts_Queue_ProviderMessageId'
                     AND object_id = OBJECT_ID(N'GpsAlerts.NotificationQueue'))
            BEGIN
                CREATE INDEX IX_GpsAlerts_Queue_ProviderMessageId
                    ON GpsAlerts.NotificationQueue (ProviderMessageId)
                    WHERE ProviderMessageId IS NOT NULL;
            END
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'GpsAlerts.TenantSmsProviders', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.TenantSmsProviders (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_TenantSmsProviders PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ProviderKey NVARCHAR(40) NOT NULL,
                    SenderId NVARCHAR(40) NULL,
                    -- SecretRef is a Key Vault URI or user-secrets key name. API keys are NEVER stored here.
                    SecretRef NVARCHAR(300) NULL,
                    IsActive BIT NOT NULL CONSTRAINT DF_GpsAlerts_TSP_Active DEFAULT (1),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_TSP_Created DEFAULT (SYSUTCDATETIME()),
                    UpdatedAt DATETIME2 NULL,
                    UpdatedBy INT NULL,
                    CONSTRAINT FK_GpsAlerts_TSP_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT UQ_GpsAlerts_TSP_Tenant UNIQUE (TenantId)
                );
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation("SmsGatewayDlrAndTenantProviderMigration applied.");
    }
}
