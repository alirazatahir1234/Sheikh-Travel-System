using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// GpsAlerts.OptOutNumbers — tenant-scoped opt-out list for SIM alert SMS/Call recipients.
/// Any UpsertContact call whose NormalizedPhone matches a row here is rejected.
/// </summary>
public static class GpsSimAlertOptOutMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'GpsAlerts.OptOutNumbers', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.OptOutNumbers (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_OptOutNumbers PRIMARY KEY,
                    TenantId INT NOT NULL,
                    NormalizedPhone NVARCHAR(32) NOT NULL,
                    Reason NVARCHAR(256) NULL,
                    OptedOutAtUtc DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_OptOutNumbers_OptedOutAtUtc DEFAULT (SYSUTCDATETIME()),
                    OptedOutByUserId INT NULL,
                    CONSTRAINT UX_GpsAlerts_OptOutNumbers_Tenant_Phone UNIQUE (TenantId, NormalizedPhone)
                );
                CREATE INDEX IX_GpsAlerts_OptOutNumbers_Phone
                    ON GpsAlerts.OptOutNumbers (NormalizedPhone);
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation("GpsSimAlertOptOutMigration applied.");
    }
}
