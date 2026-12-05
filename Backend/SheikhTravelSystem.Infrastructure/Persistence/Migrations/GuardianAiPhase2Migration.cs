using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Phase 2 Intelligent Alerting, Escalation &amp; Theft Incident Management for SheikhGo Guardian AI:
/// SecurityRiskAssessments, EmergencyContacts, NotificationDeliveries, SecurityOperators,
/// TheftIncidents, IncidentLocations, SecurityAuditLogs, and Guardian.IncidentManage permission.
/// </summary>
public static class GuardianAiPhase2Migration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await CreateTablesAsync(connection, cancellationToken);
        await SeedPermissionsAsync(connection, cancellationToken);

        logger.LogInformation("GuardianAiPhase2Migration applied successfully.");
    }

    private static async Task CreateTablesAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.SecurityRiskAssessments', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SecurityRiskAssessments (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    SecurityEventId BIGINT NULL,
                    RiskScore INT NOT NULL,
                    RiskLevel NVARCHAR(32) NOT NULL,
                    CorrelatedFactorsJson NVARCHAR(MAX) NULL,
                    AssessmentSummary NVARCHAR(500) NOT NULL,
                    AssessedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE INDEX IX_SecurityRiskAssessments_Tenant_Time
                    ON dbo.SecurityRiskAssessments (TenantId, AssessedAt DESC)
                    WHERE IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.EmergencyContacts', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.EmergencyContacts (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    Name NVARCHAR(150) NOT NULL,
                    Relationship NVARCHAR(64) NULL,
                    PhoneNumber NVARCHAR(40) NOT NULL,
                    WhatsAppNumber NVARCHAR(40) NULL,
                    Email NVARCHAR(200) NULL,
                    PriorityOrder INT NOT NULL DEFAULT 1,
                    ReceiveSms BIT NOT NULL DEFAULT 1,
                    ReceiveWhatsApp BIT NOT NULL DEFAULT 1,
                    ReceiveVoiceCall BIT NOT NULL DEFAULT 1,
                    IsActive BIT NOT NULL DEFAULT 1,
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE INDEX IX_EmergencyContacts_Vehicle
                    ON dbo.EmergencyContacts (TenantId, VehicleId, PriorityOrder)
                    WHERE IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.NotificationDeliveries', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.NotificationDeliveries (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    SecurityAlertId BIGINT NULL,
                    TheftIncidentId BIGINT NULL,
                    Channel NVARCHAR(32) NOT NULL,
                    EscalationLevel INT NOT NULL,
                    Recipient NVARCHAR(200) NOT NULL,
                    Status NVARCHAR(32) NOT NULL DEFAULT N'Pending',
                    AttemptCount INT NOT NULL DEFAULT 0,
                    ProviderReference NVARCHAR(150) NULL,
                    ResponsePayload NVARCHAR(MAX) NULL,
                    LastAttemptAt DATETIME2 NULL,
                    NextRetryAt DATETIME2 NULL,
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE INDEX IX_NotificationDeliveries_Tenant_Created
                    ON dbo.NotificationDeliveries (TenantId, CreatedAt DESC)
                    WHERE IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.SecurityOperators', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SecurityOperators (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    UserId INT NULL,
                    FullName NVARCHAR(150) NOT NULL,
                    Email NVARCHAR(200) NULL,
                    Phone NVARCHAR(40) NULL,
                    IsOnDuty BIT NOT NULL DEFAULT 1,
                    ActiveIncidentCount INT NOT NULL DEFAULT 0,
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
            END

            IF OBJECT_ID('dbo.TheftIncidents', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.TheftIncidents (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    IncidentNumber NVARCHAR(40) NOT NULL,
                    VehicleId INT NOT NULL,
                    ReportedByUserId INT NULL,
                    ReportedByName NVARCHAR(150) NULL,
                    DeviceImei NVARCHAR(32) NULL,
                    LastKnownLatitude FLOAT NULL,
                    LastKnownLongitude FLOAT NULL,
                    LastKnownAddress NVARCHAR(300) NULL,
                    ReportedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    Status NVARCHAR(32) NOT NULL DEFAULT N'Open',
                    AssignedOperatorId INT NULL,
                    AssignedOperatorName NVARCHAR(150) NULL,
                    LiveShareToken NVARCHAR(80) NULL,
                    LiveShareExpiresAt DATETIME2 NULL,
                    PoliceReportReference NVARCHAR(120) NULL,
                    RecoveryNotes NVARCHAR(1000) NULL,
                    ClosedAt DATETIME2 NULL,
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE UNIQUE INDEX UX_TheftIncidents_Number
                    ON dbo.TheftIncidents (IncidentNumber)
                    WHERE IsDeleted = 0;
                CREATE INDEX IX_TheftIncidents_Tenant_Status
                    ON dbo.TheftIncidents (TenantId, Status, ReportedAt DESC)
                    WHERE IsDeleted = 0;
                CREATE INDEX IX_TheftIncidents_ShareToken
                    ON dbo.TheftIncidents (LiveShareToken)
                    WHERE LiveShareToken IS NOT NULL AND IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.IncidentLocations', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.IncidentLocations (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    TheftIncidentId BIGINT NOT NULL,
                    Latitude FLOAT NOT NULL,
                    Longitude FLOAT NOT NULL,
                    Speed DECIMAL(10,2) NULL,
                    Heading DECIMAL(10,2) NULL,
                    Ignition BIT NULL,
                    RecordedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                );
                CREATE INDEX IX_IncidentLocations_Incident_Time
                    ON dbo.IncidentLocations (TheftIncidentId, RecordedAt DESC);
            END

            IF OBJECT_ID('dbo.SecurityAuditLogs', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SecurityAuditLogs (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NULL,
                    TheftIncidentId BIGINT NULL,
                    SecurityAlertId BIGINT NULL,
                    Action NVARCHAR(100) NOT NULL,
                    Actor NVARCHAR(200) NOT NULL,
                    Details NVARCHAR(1000) NULL,
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                );
                CREATE INDEX IX_SecurityAuditLogs_Tenant_Time
                    ON dbo.SecurityAuditLogs (TenantId, CreatedAt DESC);
            END
            """, cancellationToken: ct));
    }

    private static async Task SeedPermissionsAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        var hasRbac = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Permissions')
                         AND EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Roles')
                         AND EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'RolePermissions')
                THEN 1 ELSE 0 END
            """, cancellationToken: ct)) == 1;

        if (!hasRbac)
            return;

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
            INSERT INTO Permissions (ModuleName, PermissionCode, Description)
            VALUES (N'GPS', @Code, N'Report stolen vehicles, manage theft incidents, emergency contacts, and escalations');

            IF COL_LENGTH('Permissions', 'ModuleKey') IS NOT NULL
            UPDATE Permissions
            SET DisplayName = N'Guardian AI Incident Manage',
                Category = N'Security',
                Action = N'Manage',
                ModuleKey = N'GPS',
                Visible = 1
            WHERE PermissionCode = @Code;
            """,
            new { Code = GuardianPermissions.IncidentManage },
            cancellationToken: ct));

        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, PlatformTenant.Id, PlatformRoles.SuperAdmin, [GuardianPermissions.IncidentManage], ct);

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "TENANT_ADMIN", [GuardianPermissions.IncidentManage], ct);

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "GPS_OPERATOR", [GuardianPermissions.IncidentManage], ct);
    }
}
