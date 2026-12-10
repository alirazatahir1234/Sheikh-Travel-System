using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Guardian AI Wave 3 operational schema:
/// - Composite dispatch index on NotificationDeliveries
/// - Collision-proof SQL SEQUENCE for TheftIncidents.IncidentNumber
/// - GpsUnknownAlarmLogs table for verifying real Traccar/JIMI alarm strings in the field
/// - ImmobilizationCommands dual-auth (ApprovedAt) and device ack (DeviceResultText) columns
/// - Default SecurityRules for GPS spoofing and cellular loss anomalies
/// </summary>
public static class GuardianAiOperationsMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.NotificationDeliveries', 'U') IS NOT NULL
               AND NOT EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = 'IX_NotificationDeliveries_Dispatch'
                      AND object_id = OBJECT_ID('dbo.NotificationDeliveries'))
            BEGIN
                CREATE INDEX IX_NotificationDeliveries_Dispatch
                    ON dbo.NotificationDeliveries (Status, NextRetryAt, EscalationLevel, CreatedAt)
                    WHERE IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.Seq_GuardianIncidentNumber', 'SO') IS NULL
            BEGIN
                CREATE SEQUENCE dbo.Seq_GuardianIncidentNumber
                    AS BIGINT
                    START WITH 100001
                    INCREMENT BY 1
                    NO CYCLE;
            END

            IF OBJECT_ID('dbo.ImmobilizationCommands', 'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('dbo.ImmobilizationCommands', 'ApprovedAt') IS NULL
                    ALTER TABLE dbo.ImmobilizationCommands ADD ApprovedAt DATETIME2 NULL;
                IF COL_LENGTH('dbo.ImmobilizationCommands', 'DeviceResultText') IS NULL
                    ALTER TABLE dbo.ImmobilizationCommands ADD DeviceResultText NVARCHAR(500) NULL;
            END

            IF OBJECT_ID('dbo.GpsUnknownAlarmLogs', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.GpsUnknownAlarmLogs (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsUnknownAlarmLogs PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    GpsDeviceId INT NULL,
                    DeviceImei NVARCHAR(64) NULL,
                    DeviceModel NVARCHAR(100) NULL,
                    RawAlarm NVARCHAR(128) NOT NULL,
                    RawEventType NVARCHAR(64) NULL,
                    OccurrenceCount INT NOT NULL CONSTRAINT DF_GpsUnknownAlarmLogs_Count DEFAULT (1),
                    FirstSeenAt DATETIME2 NOT NULL CONSTRAINT DF_GpsUnknownAlarmLogs_First DEFAULT (SYSUTCDATETIME()),
                    LastSeenAt DATETIME2 NOT NULL CONSTRAINT DF_GpsUnknownAlarmLogs_Last DEFAULT (SYSUTCDATETIME())
                );

                CREATE UNIQUE INDEX UX_GpsUnknownAlarmLogs_Tenant_Device_Alarm
                    ON dbo.GpsUnknownAlarmLogs (TenantId, VehicleId, RawAlarm);
                CREATE INDEX IX_GpsUnknownAlarmLogs_LastSeen
                    ON dbo.GpsUnknownAlarmLogs (TenantId, LastSeenAt DESC);
            END
            """, cancellationToken: cancellationToken));

        var rules = new (string RuleKey, string Name, string EventType, string Severity, int RiskPoints, int Cooldown)[]
        {
            ("guardian_gps_spoofing", "GPS Spoofing / Impossible Jump", "gps_spoofing_anomaly", "Critical", 80, 10),
            ("guardian_cellular_loss", "Cellular Communication Loss", "cellular_loss", "Medium", 35, 15)
        };

        foreach (var r in rules)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF OBJECT_ID('dbo.SecurityRules', 'U') IS NOT NULL
                   AND NOT EXISTS (
                        SELECT 1 FROM dbo.SecurityRules
                        WHERE RuleKey = @RuleKey AND TenantId IS NULL AND IsDeleted = 0)
                INSERT INTO dbo.SecurityRules
                    (TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled)
                VALUES
                    (NULL, NULL, @RuleKey, @Name, @EventType, @Severity, @RiskPoints, @Cooldown, 1);
                """,
                new { r.RuleKey, r.Name, r.EventType, r.Severity, r.RiskPoints, r.Cooldown },
                cancellationToken: cancellationToken));
        }

        logger.LogInformation("GuardianAiOperationsMigration applied successfully.");
    }
}
