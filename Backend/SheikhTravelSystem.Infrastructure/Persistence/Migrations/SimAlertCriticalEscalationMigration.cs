using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Phase 2 critical-event escalation: stamps GpsAlerts.DeviceEventLogs when the escalation sweep
/// has already fired a server-voice fallback for a Critical event, so it is not fired twice.
/// </summary>
public static class SimAlertCriticalEscalationMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'GpsAlerts.DeviceEventLogs', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH(N'GpsAlerts.DeviceEventLogs', N'EscalatedAtUtc') IS NULL
                    ALTER TABLE GpsAlerts.DeviceEventLogs ADD EscalatedAtUtc DATETIME2 NULL;
                IF COL_LENGTH(N'GpsAlerts.DeviceEventLogs', N'EscalationReason') IS NULL
                    ALTER TABLE GpsAlerts.DeviceEventLogs ADD EscalationReason NVARCHAR(200) NULL;
            END
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'GpsAlerts.DeviceEventLogs', N'U') IS NOT NULL
               AND NOT EXISTS (
                   SELECT 1 FROM sys.indexes
                   WHERE name = N'IX_GpsAlerts_EventLogs_CriticalSweep'
                     AND object_id = OBJECT_ID(N'GpsAlerts.DeviceEventLogs'))
            BEGIN
                CREATE INDEX IX_GpsAlerts_EventLogs_CriticalSweep
                    ON GpsAlerts.DeviceEventLogs (Priority, EventTimestampUtc)
                    WHERE Priority = N'Critical' AND IsDuplicate = 0 AND EscalatedAtUtc IS NULL;
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation("SimAlertCriticalEscalationMigration applied.");
    }
}
