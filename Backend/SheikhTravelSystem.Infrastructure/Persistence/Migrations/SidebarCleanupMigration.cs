using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Sidebar review cleanup (one-time):
/// - hides links that duplicate another link or a page tab
///   (Fleet Operations → Electric fleet, Access Control → Roles / Permissions,
///   Vehicle Rental → Rental Rates / Availability). The pages stay reachable;
/// - points Platform → Workspaces at Platform.Tenants.Manage: the page edits global
///   workspace definitions and picks any company, so it is a platform-operator tool;
/// - gives Access Control its own icon (it shared admin_panel_settings with Administration).
/// </summary>
public static class SidebarCleanupMigration
{
    public const string AccessControlIcon = "shield_person";

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformMenus'
                ) AND EXISTS (
                    SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformModules'
                ) THEN 1 ELSE 0 END
                """,
                cancellationToken: cancellationToken)) != 1)
        {
            logger.LogInformation("SidebarCleanupMigration skipped (PlatformMenus/PlatformModules missing).");
            return;
        }

        var hidden = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE pm SET pm.IsActive = 0, pm.Visible = 0, pm.UpdatedAt = SYSUTCDATETIME()
            FROM PlatformMenus pm
            INNER JOIN PlatformModules m ON m.Id = pm.ModuleId
            WHERE (m.ModuleKey = @TravelFleetOps AND pm.Route = N'/fleet/ev')
               OR (m.ModuleKey = N'access_control' AND pm.Route IN (
                        N'/platform/access-control?tab=roles',
                        N'/platform/access-control?tab=permissions'))
               OR pm.Route IN (N'/rental/rates', N'/rental/availability');
            """,
            new { TravelFleetOps = TravelFleetOperationsMenuMigration.PlatformModuleKey },
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE PlatformMenus
            SET PermissionCode = @Permission, UpdatedAt = SYSUTCDATETIME()
            WHERE Route = N'/platform/workspace-management';
            """,
            new { Permission = PlatformPermissions.TenantsManage },
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE PlatformModules SET Icon = @Icon WHERE ModuleKey = N'access_control';
            """,
            new { Icon = AccessControlIcon },
            cancellationToken: cancellationToken));

        logger.LogInformation(
            "SidebarCleanupMigration applied ({Hidden} duplicate links hidden; Workspaces is platform-only; Access Control icon changed).",
            hidden);
    }
}
