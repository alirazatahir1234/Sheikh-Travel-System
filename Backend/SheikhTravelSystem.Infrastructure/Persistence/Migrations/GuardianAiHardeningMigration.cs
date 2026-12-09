using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Guardian AI Wave 2 hardening schema:
/// - Automatic parking geofence columns on VehicleSecurityProfiles
/// - Customer notification preferences, quiet hours, language, and voice-call consent table
/// - Case-grouping columns on SecurityAlerts (EventCount, LastEventAt, LastEscalatedScore, UpdatedAt)
/// - Revocable live-share columns on TheftIncidents
/// - Default SecurityRule for parking geofence exit
/// </summary>
public static class GuardianAiHardeningMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'ParkingGeofenceEnabled') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles
                        ADD ParkingGeofenceEnabled BIT NOT NULL CONSTRAINT DF_VehicleSecurityProfiles_ParkingGeo DEFAULT (1);
                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'ParkingRadiusMeters') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles
                        ADD ParkingRadiusMeters INT NOT NULL CONSTRAINT DF_VehicleSecurityProfiles_ParkingRadius DEFAULT (100);
                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'ArmedLatitude') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles ADD ArmedLatitude FLOAT NULL;
                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'ArmedLongitude') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles ADD ArmedLongitude FLOAT NULL;
                IF COL_LENGTH('dbo.VehicleSecurityProfiles', 'ArmedAt') IS NULL
                    ALTER TABLE dbo.VehicleSecurityProfiles ADD ArmedAt DATETIME2 NULL;
            END

            IF OBJECT_ID('dbo.SecurityAlerts', 'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('dbo.SecurityAlerts', 'EventCount') IS NULL
                    ALTER TABLE dbo.SecurityAlerts
                        ADD EventCount INT NOT NULL CONSTRAINT DF_SecurityAlerts_EventCount DEFAULT (1);
                IF COL_LENGTH('dbo.SecurityAlerts', 'LastEventAt') IS NULL
                    ALTER TABLE dbo.SecurityAlerts ADD LastEventAt DATETIME2 NULL;
                IF COL_LENGTH('dbo.SecurityAlerts', 'LastEscalatedScore') IS NULL
                    ALTER TABLE dbo.SecurityAlerts
                        ADD LastEscalatedScore INT NOT NULL CONSTRAINT DF_SecurityAlerts_LastEscalatedScore DEFAULT (0);
                IF COL_LENGTH('dbo.SecurityAlerts', 'UpdatedAt') IS NULL
                    ALTER TABLE dbo.SecurityAlerts ADD UpdatedAt DATETIME2 NULL;
            END

            IF OBJECT_ID('dbo.TheftIncidents', 'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('dbo.TheftIncidents', 'LiveShareRevokedAt') IS NULL
                    ALTER TABLE dbo.TheftIncidents ADD LiveShareRevokedAt DATETIME2 NULL;
                IF COL_LENGTH('dbo.TheftIncidents', 'LiveShareRevokedBy') IS NULL
                    ALTER TABLE dbo.TheftIncidents ADD LiveShareRevokedBy NVARCHAR(200) NULL;
            END

            IF OBJECT_ID('dbo.GuardianNotificationPreferences', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.GuardianNotificationPreferences (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GuardianNotificationPreferences PRIMARY KEY,
                    TenantId INT NOT NULL,
                    UserId INT NULL,
                    VehicleId INT NULL,
                    AllowPush BIT NOT NULL CONSTRAINT DF_GuardianPrefs_Push DEFAULT (1),
                    AllowSms BIT NOT NULL CONSTRAINT DF_GuardianPrefs_Sms DEFAULT (1),
                    AllowWhatsApp BIT NOT NULL CONSTRAINT DF_GuardianPrefs_WhatsApp DEFAULT (1),
                    AllowVoiceCall BIT NOT NULL CONSTRAINT DF_GuardianPrefs_Voice DEFAULT (1),
                    QuietHoursStartHour INT NULL,
                    QuietHoursEndHour INT NULL,
                    BypassQuietHoursForCritical BIT NOT NULL CONSTRAINT DF_GuardianPrefs_BypassCrit DEFAULT (1),
                    PreferredLanguage NVARCHAR(16) NOT NULL CONSTRAINT DF_GuardianPrefs_Lang DEFAULT (N'en'),
                    VoiceCallConsentGranted BIT NOT NULL CONSTRAINT DF_GuardianPrefs_VoiceConsent DEFAULT (0),
                    VoiceCallConsentAt DATETIME2 NULL,
                    VoiceCallConsentSource NVARCHAR(100) NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_GuardianPrefs_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    UpdatedAt DATETIME2 NULL,
                    IsDeleted BIT NOT NULL CONSTRAINT DF_GuardianPrefs_IsDeleted DEFAULT (0)
                );

                CREATE INDEX IX_GuardianPrefs_Tenant_User_Vehicle
                    ON dbo.GuardianNotificationPreferences (TenantId, UserId, VehicleId)
                    WHERE IsDeleted = 0;
            END
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.SecurityRules', 'U') IS NOT NULL
               AND NOT EXISTS (
                    SELECT 1 FROM dbo.SecurityRules
                    WHERE RuleKey = N'guardian_parking_exit' AND TenantId IS NULL AND IsDeleted = 0)
            INSERT INTO dbo.SecurityRules
                (TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled)
            VALUES
                (NULL, NULL, N'guardian_parking_exit', N'Moved Outside Armed Parking Zone',
                 N'parking_geofence_exit', N'High', 55, 10, 1);
            """, cancellationToken: cancellationToken));

        logger.LogInformation("GuardianAiHardeningMigration applied successfully.");
    }
}
