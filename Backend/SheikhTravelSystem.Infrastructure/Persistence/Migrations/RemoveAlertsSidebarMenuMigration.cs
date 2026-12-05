using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Hides the standalone Alerts sidebar module and menu item seeded by <see cref="AlertsMenuMigration"/>.
/// Alerts remain accessible via the Alerts tab inside Fleet Tracking (/gps-tracking/alerts)
/// and product entitlement (<c>ALERTS</c> in Modules/TenantModules) is unchanged.
/// </summary>
public static class RemoveAlertsSidebarMenuMigration
{
    public const string PlatformModuleKey = AlertsMenuMigration.PlatformModuleKey;
    public const string MenuRoute = AlertsMenuMigration.MenuRoute;

    internal const string HideAlertsMenuSql = """
        UPDATE pm
        SET pm.IsActive = 0,
            pm.Visible = 0,
            pm.UpdatedAt = SYSUTCDATETIME()
        FROM PlatformMenus pm
        LEFT JOIN PlatformModules mod ON mod.Id = pm.ModuleId
        WHERE pm.Route = @Route
           OR mod.ModuleKey = @ModuleKey;

        UPDATE PlatformModules
        SET Visible = 0
        WHERE ModuleKey = @ModuleKey;
        """;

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
            logger.LogInformation("RemoveAlertsSidebarMenuMigration skipped (PlatformMenus/PlatformModules missing).");
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(
            HideAlertsMenuSql,
            new { ModuleKey = PlatformModuleKey, Route = MenuRoute },
            cancellationToken: cancellationToken));

        logger.LogInformation(
            "RemoveAlertsSidebarMenuMigration applied (PlatformModules.{ModuleKey} and {Route} hidden from sidebar).",
            PlatformModuleKey, MenuRoute);
    }
}
