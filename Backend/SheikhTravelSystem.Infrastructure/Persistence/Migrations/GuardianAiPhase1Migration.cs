using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Phase 1 Core Security Foundation for SheikhGo Guardian AI:
/// VehicleSecurityProfiles, SecurityRules, SecurityEvents, SecurityAlerts, DeviceTamperEvents,
/// default security rules, RBAC permissions, and Guardian AI sidebar menu entry.
/// </summary>
public static class GuardianAiPhase1Migration
{
    public const string MenuRoute = "/guardian-ai";
    public const string MenuName = "Guardian AI";

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await CreateTablesAsync(connection, cancellationToken);
        await SeedDefaultRulesAsync(connection, cancellationToken);
        await SeedPermissionsAndMenuAsync(connection, cancellationToken);

        logger.LogInformation("GuardianAiPhase1Migration applied successfully.");
    }

    private static async Task CreateTablesAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.VehicleSecurityProfiles (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    IsArmed BIT NOT NULL DEFAULT 0,
                    ArmMode NVARCHAR(32) NOT NULL DEFAULT N'Manual',
                    AuthorizedStartHour INT NULL,
                    AuthorizedEndHour INT NULL,
                    AlertOnUnauthorizedIgnition BIT NOT NULL DEFAULT 1,
                    AlertOnUnauthorizedMovement BIT NOT NULL DEFAULT 1,
                    AlertOnPowerCut BIT NOT NULL DEFAULT 1,
                    AlertOnGeofenceExit BIT NOT NULL DEFAULT 1,
                    AlertOnOffline BIT NOT NULL DEFAULT 1,
                    AlertOnTamper BIT NOT NULL DEFAULT 1,
                    CurrentSecurityStatus NVARCHAR(32) NOT NULL DEFAULT N'Protected',
                    LastRiskScore INT NOT NULL DEFAULT 0,
                    LastEvaluatedAt DATETIME2 NULL,
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE UNIQUE INDEX UX_VehicleSecurityProfiles_Vehicle
                    ON dbo.VehicleSecurityProfiles (VehicleId)
                    WHERE IsDeleted = 0;
                CREATE INDEX IX_VehicleSecurityProfiles_Tenant
                    ON dbo.VehicleSecurityProfiles (TenantId, CurrentSecurityStatus)
                    WHERE IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.SecurityRules', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SecurityRules (
                    Id INT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NULL,
                    VehicleId INT NULL,
                    RuleKey NVARCHAR(64) NOT NULL,
                    Name NVARCHAR(128) NOT NULL,
                    EventType NVARCHAR(64) NOT NULL,
                    Severity NVARCHAR(32) NOT NULL DEFAULT N'Medium',
                    RiskPoints INT NOT NULL DEFAULT 30,
                    CooldownMinutes INT NOT NULL DEFAULT 5,
                    IsEnabled BIT NOT NULL DEFAULT 1,
                    ConfigJson NVARCHAR(MAX) NULL,
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE INDEX IX_SecurityRules_Lookup
                    ON dbo.SecurityRules (EventType, TenantId, IsEnabled)
                    WHERE IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.SecurityEvents', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SecurityEvents (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    GpsDeviceId INT NULL,
                    EventType NVARCHAR(64) NOT NULL,
                    Severity NVARCHAR(32) NOT NULL DEFAULT N'Medium',
                    RiskPoints INT NOT NULL DEFAULT 0,
                    Latitude FLOAT NULL,
                    Longitude FLOAT NULL,
                    Speed DECIMAL(10,2) NULL,
                    Message NVARCHAR(500) NULL,
                    MetadataJson NVARCHAR(MAX) NULL,
                    OccurredAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE INDEX IX_SecurityEvents_Vehicle_Time
                    ON dbo.SecurityEvents (TenantId, VehicleId, OccurredAt DESC)
                    WHERE IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.SecurityAlerts', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SecurityAlerts (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    SecurityEventId BIGINT NULL,
                    RiskScore INT NOT NULL,
                    RiskLevel NVARCHAR(32) NOT NULL,
                    Title NVARCHAR(200) NOT NULL,
                    Message NVARCHAR(1000) NOT NULL,
                    Status NVARCHAR(32) NOT NULL DEFAULT N'Active',
                    AcknowledgedAt DATETIME2 NULL,
                    AcknowledgedBy NVARCHAR(200) NULL,
                    ResolvedAt DATETIME2 NULL,
                    ResolvedBy NVARCHAR(200) NULL,
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE INDEX IX_SecurityAlerts_Tenant_Status
                    ON dbo.SecurityAlerts (TenantId, Status, CreatedAt DESC)
                    WHERE IsDeleted = 0;
            END

            IF OBJECT_ID('dbo.DeviceTamperEvents', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.DeviceTamperEvents (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    GpsDeviceId INT NULL,
                    TamperType NVARCHAR(64) NOT NULL,
                    Severity NVARCHAR(32) NOT NULL DEFAULT N'High',
                    Details NVARCHAR(500) NULL,
                    Latitude FLOAT NULL,
                    Longitude FLOAT NULL,
                    OccurredAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    ResolvedAt DATETIME2 NULL,
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE INDEX IX_DeviceTamperEvents_Tenant_Time
                    ON dbo.DeviceTamperEvents (TenantId, OccurredAt DESC)
                    WHERE IsDeleted = 0;
            END
            """, cancellationToken: ct));
    }

    private static async Task SeedDefaultRulesAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        var defaults = new (string RuleKey, string Name, string EventType, string Severity, int RiskPoints, int Cooldown)[]
        {
            ("guardian_unauthorized_ignition", "Unauthorized Ignition ON", "unauthorized_ignition", "High", 40, 5),
            ("guardian_unauthorized_movement", "Unauthorized Vehicle Movement", "unauthorized_movement", "High", 45, 5),
            ("guardian_geofence_exit", "Geofence Security Exit", "geofence_exit", "Medium", 35, 10),
            ("guardian_night_movement", "Unexpected Night Movement", "night_movement", "High", 40, 10),
            ("guardian_power_cut", "Main Power Disconnection", "power_disconnection", "High", 55, 5),
            ("guardian_device_offline", "Device Offline / Signal Loss", "device_offline", "Medium", 25, 15),
            ("guardian_device_tamper", "Device Tampering", "device_tamper", "Critical", 65, 5),
            ("guardian_low_backup_battery", "Backup Battery Low", "low_backup_battery", "Low", 20, 30)
        };

        foreach (var r in defaults)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (
                    SELECT 1 FROM dbo.SecurityRules
                    WHERE RuleKey = @RuleKey AND TenantId IS NULL AND IsDeleted = 0)
                INSERT INTO dbo.SecurityRules
                    (TenantId, VehicleId, RuleKey, Name, EventType, Severity, RiskPoints, CooldownMinutes, IsEnabled)
                VALUES
                    (NULL, NULL, @RuleKey, @Name, @EventType, @Severity, @RiskPoints, @Cooldown, 1);
                """,
                new { r.RuleKey, r.Name, r.EventType, r.Severity, r.RiskPoints, r.Cooldown },
                cancellationToken: ct));
        }
    }

    private static async Task SeedPermissionsAndMenuAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        var hasRbac = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Permissions')
                         AND EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Roles')
                         AND EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'RolePermissions')
                THEN 1 ELSE 0 END
            """, cancellationToken: ct)) == 1;

        if (!hasRbac)
            return;

        var perms = new (string Code, string DisplayName, string Description, string Action)[]
        {
            (GuardianPermissions.View, "Guardian AI View", "View SheikhGo Guardian AI security overview, alerts, and tamper events", "View"),
            (GuardianPermissions.Manage, "Guardian AI Manage", "Configure vehicle security profiles, arming schedules, and rules", "Manage"),
            (GuardianPermissions.Acknowledge, "Guardian AI Acknowledge", "Acknowledge and resolve Guardian AI security alerts", "Acknowledge")
        };

        foreach (var p in perms)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
                INSERT INTO Permissions (ModuleName, PermissionCode, Description)
                VALUES (N'GPS', @Code, @Description);

                IF COL_LENGTH('Permissions', 'ModuleKey') IS NOT NULL
                UPDATE Permissions
                SET DisplayName = @DisplayName,
                    Category = N'Security',
                    Action = @Action,
                    ModuleKey = N'GPS',
                    Visible = 1
                WHERE PermissionCode = @Code;
                """,
                new { p.Code, p.DisplayName, p.Description, p.Action },
                cancellationToken: ct));
        }

        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, PlatformTenant.Id, PlatformRoles.SuperAdmin, GuardianPermissions.All, ct);

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "TENANT_ADMIN", GuardianPermissions.All, ct);

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "GPS_OPERATOR", [GuardianPermissions.View, GuardianPermissions.Acknowledge], ct);

        var hasMenus = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformMenus')
                         AND EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformModules')
                THEN 1 ELSE 0 END
            """, cancellationToken: ct)) == 1;

        if (hasMenus)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                DECLARE @ModuleId INT = (
                    SELECT TOP 1 Id FROM PlatformModules
                    WHERE ModuleKey IN (N'fleet-admin', N'administration') AND Visible = 1
                    ORDER BY CASE WHEN ModuleKey = N'fleet-admin' THEN 0 ELSE 1 END
                );

                IF @ModuleId IS NOT NULL
                BEGIN
                    UPDATE PlatformMenus
                    SET PermissionCode = @Perm,
                        Icon = N'security',
                        IsActive = 1,
                        Visible = 1,
                        ModuleKey = N'GPS',
                        UpdatedAt = SYSUTCDATETIME()
                    WHERE Route = @Route;

                    IF @@ROWCOUNT = 0
                    INSERT INTO PlatformMenus (
                        ModuleId, ParentId, Name, Route, Icon, PermissionCode, SortOrder, IsActive,
                        DisplayName, Description, Category, Visible, FeatureKey, ModuleKey,
                        IsMobileSupported, UpdatedAt)
                    VALUES (
                        @ModuleId, NULL, @Name, @Route, N'security', @Perm, 26, 1,
                        @Name, N'Proactive vehicle security, anti-theft risk scoring, and alerts', N'Security', 1,
                        N'gps-tracking', N'GPS', 0, SYSUTCDATETIME());
                END
                """,
                new { Name = MenuName, Route = MenuRoute, Perm = GuardianPermissions.View },
                cancellationToken: ct));
        }
    }
}
