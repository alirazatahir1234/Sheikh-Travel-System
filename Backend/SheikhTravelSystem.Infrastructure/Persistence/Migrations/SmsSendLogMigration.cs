using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// SmsSendLog: one row per SMS handed to the gateway (or held back by a cap), for every pipeline
/// that sends SMS. It backs the per-company daily cap, the per-number hourly cap and the
/// "used today" figure. The phone number itself is not stored: a hash to recognise it and the
/// last three digits to show it.
/// </summary>
public static class SmsSendLogMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.SmsSendLog', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SmsSendLog (
                    Id               BIGINT IDENTITY(1,1) NOT NULL,
                    TenantId         INT            NOT NULL,
                    UserId           INT            NULL,
                    NotificationId   INT            NULL,
                    Source           NVARCHAR(32)   NOT NULL,
                    PhoneHash        CHAR(64)       NOT NULL,
                    PhoneMasked      NVARCHAR(16)   NOT NULL,
                    Provider         NVARCHAR(32)   NULL,
                    GatewayMessageId NVARCHAR(128)  NULL,
                    Status           NVARCHAR(20)   NOT NULL,
                    Reason           NVARCHAR(300)  NULL,
                    Segments         INT            NOT NULL CONSTRAINT DF_SmsSendLog_Segments DEFAULT 1,
                    CreatedAt        DATETIME2      NOT NULL CONSTRAINT DF_SmsSendLog_CreatedAt DEFAULT SYSUTCDATETIME(),
                    CONSTRAINT PK_SmsSendLog PRIMARY KEY (Id),
                    CONSTRAINT FK_SmsSendLog_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
            END

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SmsSendLog_Tenant_Created'
                           AND object_id = OBJECT_ID('dbo.SmsSendLog'))
                CREATE INDEX IX_SmsSendLog_Tenant_Created ON dbo.SmsSendLog (TenantId, CreatedAt) INCLUDE (Status, Source, UserId);

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SmsSendLog_Tenant_Phone_Created'
                           AND object_id = OBJECT_ID('dbo.SmsSendLog'))
                CREATE INDEX IX_SmsSendLog_Tenant_Phone_Created ON dbo.SmsSendLog (TenantId, PhoneHash, CreatedAt) INCLUDE (Status);
            """, cancellationToken: cancellationToken));

        logger.LogInformation("SmsSendLogMigration applied successfully.");
    }
}
