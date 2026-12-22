using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// A company's own geofence templates, and one row per company and day for the daily failure email.
/// Adds two tables; changes nothing else. Idempotent.
/// </summary>
public static class GeofencePhase2Migration
{
    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'dbo.GeofenceTemplates', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.GeofenceTemplates (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GeofenceTemplates PRIMARY KEY,
                    TenantId INT NOT NULL,
                    Name NVARCHAR(100) NOT NULL,
                    SettingsJson NVARCHAR(MAX) NOT NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_GeofenceTemplates_CreatedAt DEFAULT (GETUTCDATE()),
                    CreatedBy NVARCHAR(100) NULL,
                    UpdatedAt DATETIME2 NULL,
                    UpdatedBy NVARCHAR(100) NULL,
                    IsDeleted BIT NOT NULL CONSTRAINT DF_GeofenceTemplates_IsDeleted DEFAULT (0)
                );
                CREATE UNIQUE INDEX UX_GeofenceTemplates_TenantName ON dbo.GeofenceTemplates(TenantId, Name) WHERE IsDeleted = 0;
            END

            IF OBJECT_ID(N'dbo.NotificationDigestRuns', N'U') IS NULL
                CREATE TABLE dbo.NotificationDigestRuns (
                    TenantId INT NOT NULL,
                    LocalDate DATE NOT NULL,
                    Status NVARCHAR(20) NOT NULL,
                    Attempts INT NOT NULL,
                    LastAttemptAt DATETIME2 NOT NULL,
                    FailedCount INT NULL,
                    Recipients INT NULL,
                    CONSTRAINT PK_NotificationDigestRuns PRIMARY KEY (TenantId, LocalDate)
                );
            """, cancellationToken: cancellationToken));
        logger.LogInformation("GeofencePhase2Migration applied.");
    }
}
