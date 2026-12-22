using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// One row per company and day for the daily failure email. Adds a table; changes nothing else. Idempotent.
/// </summary>
public static class GeofencePhase2Migration
{
    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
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
