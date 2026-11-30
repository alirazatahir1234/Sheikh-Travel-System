using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// "Act as" support sessions and the requests made in them. Both tables carry the viewed company's
/// TenantId. Additive and idempotent.
/// </summary>
public static class ImpersonationMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.ImpersonationSessions', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ImpersonationSessions (
                    Id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ImpersonationSessions PRIMARY KEY,
                    ActorUserId INT NOT NULL,
                    TenantId INT NOT NULL CONSTRAINT FK_ImpersonationSessions_Tenants REFERENCES dbo.Tenants(Id),
                    TargetUserId INT NOT NULL,
                    Reason NVARCHAR(300) NOT NULL,
                    StartedAtUtc DATETIME2 NOT NULL CONSTRAINT DF_ImpersonationSessions_Started DEFAULT (SYSUTCDATETIME()),
                    ExpiresAtUtc DATETIME2 NOT NULL,
                    EndedAtUtc DATETIME2 NULL,
                    EndReason NVARCHAR(20) NULL
                );
            END;

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ImpersonationSessions_Actor')
                CREATE NONCLUSTERED INDEX IX_ImpersonationSessions_Actor ON dbo.ImpersonationSessions (ActorUserId, EndedAtUtc);

            IF OBJECT_ID(N'dbo.ImpersonationRequests', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ImpersonationRequests (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ImpersonationRequests PRIMARY KEY,
                    SessionId UNIQUEIDENTIFIER NOT NULL
                        CONSTRAINT FK_ImpersonationRequests_Sessions REFERENCES dbo.ImpersonationSessions(Id),
                    TenantId INT NOT NULL,
                    Method NVARCHAR(10) NOT NULL,
                    Path NVARCHAR(300) NOT NULL,
                    AtUtc DATETIME2 NOT NULL CONSTRAINT DF_ImpersonationRequests_At DEFAULT (SYSUTCDATETIME())
                );
            END;

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ImpersonationRequests_Session')
                CREATE NONCLUSTERED INDEX IX_ImpersonationRequests_Session ON dbo.ImpersonationRequests (TenantId, SessionId, AtUtc);
            """, cancellationToken: cancellationToken));

        logger.LogInformation("Impersonation migration completed.");
    }
}
