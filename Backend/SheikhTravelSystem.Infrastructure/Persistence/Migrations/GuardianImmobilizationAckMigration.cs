using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Guardian AI immobilization device acknowledgement:
/// index for the ACK-timeout and position-confirmation lookups on ImmobilizationCommands
/// (Status + ExecutedAt, filtered to live rows). No column changes.
/// </summary>
public static class GuardianImmobilizationAckMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.ImmobilizationCommands', 'U') IS NOT NULL
               AND NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = 'IX_ImmobilizationCommands_Status_ExecutedAt'
                      AND object_id = OBJECT_ID('dbo.ImmobilizationCommands'))
            BEGIN
                CREATE INDEX IX_ImmobilizationCommands_Status_ExecutedAt
                    ON dbo.ImmobilizationCommands (Status, ExecutedAt)
                    INCLUDE (TenantId, VehicleId, CommandType)
                    WHERE IsDeleted = 0;
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation("GuardianImmobilizationAckMigration applied.");
    }
}
