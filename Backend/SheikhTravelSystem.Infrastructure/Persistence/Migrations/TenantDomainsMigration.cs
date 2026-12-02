using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Custom sign-in domains per company. Tenant-owned (TenantId); hostnames unique platform-wide.
/// Additive and idempotent.
/// </summary>
public static class TenantDomainsMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.TenantDomains', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.TenantDomains (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_TenantDomains PRIMARY KEY,
                    TenantId INT NOT NULL CONSTRAINT FK_TenantDomains_Tenants REFERENCES dbo.Tenants(Id),
                    Hostname NVARCHAR(253) NOT NULL,
                    Status NVARCHAR(20) NOT NULL CONSTRAINT DF_TenantDomains_Status DEFAULT (N'Pending'),
                    VerificationToken NVARCHAR(64) NOT NULL,
                    IsPrimary BIT NOT NULL CONSTRAINT DF_TenantDomains_IsPrimary DEFAULT (0),
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_TenantDomains_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    CreatedByUserId INT NULL,
                    VerifiedAtUtc DATETIME2 NULL,
                    LastCheckedAtUtc DATETIME2 NULL,
                    LastCheckError NVARCHAR(400) NULL
                );
            END;

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_TenantDomains_Hostname')
                CREATE UNIQUE NONCLUSTERED INDEX UX_TenantDomains_Hostname ON dbo.TenantDomains (Hostname);

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TenantDomains_TenantId')
                CREATE NONCLUSTERED INDEX IX_TenantDomains_TenantId ON dbo.TenantDomains (TenantId);
            """, cancellationToken: cancellationToken));

        logger.LogInformation("Tenant domains migration completed.");
    }
}
