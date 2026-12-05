using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Ensures <c>Gps.DeviceManage</c> is seeded in <c>Permissions</c>, granted to
/// <c>SUPER_ADMIN</c> (platform tenant), <c>TENANT_ADMIN</c>, and <c>GPS_OPERATOR</c>,
/// and ensures the <c>Tracker Configuration</c> (<c>/gps-tracking/devices</c>) sidebar
/// menu item is present in <c>PlatformMenus</c> so Super Admin / GPS Operators can open it.
/// </summary>
public static class SyncGpsDeviceManageAndMenuMigration
{
    public const string MenuRoute = "/gps-tracking/devices";
    public const string MenuName = "Tracker Configuration";

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Permissions'
                ) AND EXISTS (
                    SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Roles'
                ) AND EXISTS (
                    SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'RolePermissions'
                ) THEN 1 ELSE 0 END
                """,
                cancellationToken: cancellationToken)) != 1)
        {
            logger.LogInformation("SyncGpsDeviceManageAndMenuMigration skipped (RBAC tables missing).");
            return;
        }

        // 1) Ensure Gps.DeviceManage exists in Permissions
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
            INSERT INTO Permissions (ModuleName, PermissionCode, Description)
            VALUES (N'GPS', @Code, N'Register, update, delete, install, uninstall, and transfer GPS trackers');
            """,
            new { Code = GpsPermissions.DeviceManage },
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('Permissions', 'ModuleKey') IS NOT NULL
            BEGIN
                UPDATE Permissions
                SET DisplayName = COALESCE(NULLIF(LTRIM(RTRIM(DisplayName)), ''), N'Gps Device Manage'),
                    Category = COALESCE(NULLIF(LTRIM(RTRIM(Category)), ''), N'Fleet'),
                    Action = COALESCE(NULLIF(LTRIM(RTRIM(Action)), ''), N'Manage'),
                    ModuleKey = N'GPS',
                    Visible = 1
                WHERE PermissionCode = @Code;
            END
            """,
            new { Code = GpsPermissions.DeviceManage },
            cancellationToken: cancellationToken));

        // 2) Grant Gps.DeviceManage to SUPER_ADMIN (platform tenant), TENANT_ADMIN, and GPS_OPERATOR
        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection,
            PlatformTenant.Id,
            PlatformRoles.SuperAdmin,
            [GpsPermissions.DeviceManage],
            cancellationToken);

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection,
            "TENANT_ADMIN",
            [GpsPermissions.DeviceManage],
            cancellationToken);

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection,
            "GPS_OPERATOR",
            [GpsPermissions.DeviceManage],
            cancellationToken);

        // 3) Ensure Tracker Configuration (/gps-tracking/devices) is present in PlatformMenus
        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformMenus'
                ) AND EXISTS (
                    SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformModules'
                ) THEN 1 ELSE 0 END
                """,
                cancellationToken: cancellationToken)) == 1)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                DECLARE @ModuleId INT = (
                    SELECT TOP 1 Id FROM PlatformModules
                    WHERE ModuleKey IN (N'fleet-admin', N'administration')
                      AND Visible = 1
                    ORDER BY CASE WHEN ModuleKey = N'fleet-admin' THEN 0 ELSE 1 END
                );

                IF @ModuleId IS NOT NULL
                BEGIN
                    UPDATE pm
                    SET pm.PermissionCode = @Perm,
                        pm.Icon = N'settings_input_antenna',
                        pm.IsActive = 1,
                        pm.Visible = 1,
                        pm.ModuleKey = N'GPS',
                        pm.UpdatedAt = SYSUTCDATETIME()
                    FROM PlatformMenus pm
                    WHERE pm.Route = @Route;

                    IF @@ROWCOUNT = 0
                    INSERT INTO PlatformMenus (
                        ModuleId, ParentId, Name, Route, Icon, PermissionCode, SortOrder, IsActive,
                        DisplayName, Description, Category, Visible, FeatureKey, ModuleKey,
                        IsMobileSupported, UpdatedAt)
                    VALUES (
                        @ModuleId, NULL, @Name, @Route, N'settings_input_antenna', @Perm, 25, 1,
                        @Name, N'Register, install, and configure GPS trackers', N'Fleet', 1,
                        N'gps-tracking', N'GPS', 0, SYSUTCDATETIME());
                END
                """,
                new
                {
                    Name = MenuName,
                    Route = MenuRoute,
                    Perm = GpsPermissions.DeviceManage
                },
                cancellationToken: cancellationToken));
        }

        logger.LogInformation(
            "SyncGpsDeviceManageAndMenuMigration applied ({Code} synced for SUPER_ADMIN/TENANT_ADMIN/GPS_OPERATOR; menu {Route} ensured).",
            GpsPermissions.DeviceManage, MenuRoute);
    }
}
