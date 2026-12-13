using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Guardian AI Wave 5 infrastructure & intelligence schema:
/// - VehicleBehaviorBaselines: per-vehicle rolling statistical driving hours, speed & parking clusters
/// - VehicleBackupTrackers: dual/backup anti-jamming secondary tracker binding & failover state
/// - TrackerFailoverLogs: audit trail of primary-to-backup failovers and suspected jamming events
/// - Default SecurityRules for statistical behavior anomalies and suspected GPS/GSM jamming
/// </summary>
public static class GuardianAiInfrastructureMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.VehicleBehaviorBaselines', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.VehicleBehaviorBaselines (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_VehicleBehaviorBaselines PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    SampleCount INT NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_Samples DEFAULT (0),
                    HourlyActivityJson NVARCHAR(512) NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_Hours DEFAULT (N'[]'),
                    UsualParkLatitude FLOAT NULL,
                    UsualParkLongitude FLOAT NULL,
                    UsualParkRadiusMeters INT NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_Radius DEFAULT (350),
                    AvgSpeedKmh FLOAT NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_AvgSpeed DEFAULT (0),
                    StdDevSpeedKmh FLOAT NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_StdSpeed DEFAULT (0),
                    MaxObservedSpeedKmh FLOAT NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_MaxSpeed DEFAULT (0),
                    AvgDailyDistanceKm FLOAT NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_AvgDist DEFAULT (0),
                    StdDevDailyDistanceKm FLOAT NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_StdDist DEFAULT (0),
                    LastTrainedAt DATETIME2 NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_Trained DEFAULT (SYSUTCDATETIME()),
                    UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_VehicleBehaviorBaselines_Updated DEFAULT (SYSUTCDATETIME())
                );

                CREATE UNIQUE INDEX UX_VehicleBehaviorBaselines_Tenant_Vehicle
                    ON dbo.VehicleBehaviorBaselines (TenantId, VehicleId);
            END

            IF OBJECT_ID('dbo.VehicleBackupTrackers', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.VehicleBackupTrackers (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_VehicleBackupTrackers PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    BackupImei NVARCHAR(64) NOT NULL,
                    BackupDeviceModel NVARCHAR(100) NULL,
                    BackupGpsDeviceId INT NULL,
                    IsActive BIT NOT NULL CONSTRAINT DF_VehicleBackupTrackers_Active DEFAULT (1),
                    FailoverThresholdMinutes INT NOT NULL CONSTRAINT DF_VehicleBackupTrackers_Threshold DEFAULT (5),
                    FailoverState NVARCHAR(32) NOT NULL CONSTRAINT DF_VehicleBackupTrackers_State DEFAULT (N'Standby'),
                    LastHeartbeatAt DATETIME2 NULL,
                    LastLatitude FLOAT NULL,
                    LastLongitude FLOAT NULL,
                    LastBatteryPercent INT NULL,
                    LastGsmSignal INT NULL,
                    UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_VehicleBackupTrackers_Updated DEFAULT (SYSUTCDATETIME()),
                    IsDeleted BIT NOT NULL CONSTRAINT DF_VehicleBackupTrackers_Deleted DEFAULT (0)
                );

                CREATE UNIQUE INDEX UX_VehicleBackupTrackers_Tenant_Vehicle
                    ON dbo.VehicleBackupTrackers (TenantId, VehicleId)
                    WHERE IsDeleted = 0;
                CREATE INDEX IX_VehicleBackupTrackers_Imei
                    ON dbo.VehicleBackupTrackers (BackupImei)
                    WHERE IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.TrackerFailoverLogs', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.TrackerFailoverLogs (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_TrackerFailoverLogs PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    PrimaryImei NVARCHAR(64) NULL,
                    BackupImei NVARCHAR(64) NOT NULL,
                    EventType NVARCHAR(48) NOT NULL,
                    Details NVARCHAR(500) NOT NULL,
                    BackupLatitude FLOAT NULL,
                    BackupLongitude FLOAT NULL,
                    OccurredAt DATETIME2 NOT NULL CONSTRAINT DF_TrackerFailoverLogs_Occurred DEFAULT (SYSUTCDATETIME())
                );

                CREATE INDEX IX_TrackerFailoverLogs_Tenant_Occurred
                    ON dbo.TrackerFailoverLogs (TenantId, OccurredAt DESC);
            END
            """, cancellationToken: cancellationToken));

        var rules = new (string RuleKey, string Name, string EventType, string Severity, int RiskPoints, int Cooldown)[]
        {
            ("guardian_behavior_anomaly", "Behavioral Driving / Parking Anomaly", "behavior_anomaly", "Medium", 45, 30),
            ("guardian_jamming_suspected", "Dual-Tracker Anti-Jamming Failover", "jamming_suspected", "Critical", 85, 10)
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

        logger.LogInformation("GuardianAiInfrastructureMigration applied successfully.");
    }
}
