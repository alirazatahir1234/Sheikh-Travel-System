using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Permanent delete of an archived company: state columns on <c>Tenants</c>, the
/// <c>Platform.Tenants.Delete</c> permission for SUPER_ADMIN, and the archive / delete audit event keys.
/// Adds only; drops nothing.
/// </summary>
public static class TenantPurgeMigration
{
    private static readonly string[] AuditKeys =
    [
        AuditEventKeys.TenantArchive,
        AuditEventKeys.TenantRestore,
        AuditEventKeys.TenantPurgeRequested,
        AuditEventKeys.TenantPurged,
        AuditEventKeys.TenantPurgeFailed
    ];

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('Tenants', 'PurgeRequestedAt') IS NULL
                ALTER TABLE Tenants ADD PurgeRequestedAt DATETIME2 NULL;
            IF COL_LENGTH('Tenants', 'PurgeRequestedByUserId') IS NULL
                ALTER TABLE Tenants ADD PurgeRequestedByUserId INT NULL;
            IF COL_LENGTH('Tenants', 'PurgedAt') IS NULL
                ALTER TABLE Tenants ADD PurgedAt DATETIME2 NULL;
            IF COL_LENGTH('Tenants', 'PurgedByUserId') IS NULL
                ALTER TABLE Tenants ADD PurgedByUserId INT NULL;
            IF COL_LENGTH('Tenants', 'PurgeError') IS NULL
                ALTER TABLE Tenants ADD PurgeError NVARCHAR(1000) NULL;
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Permissions')
            AND NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
            INSERT INTO Permissions (ModuleName, PermissionCode, Description)
            VALUES (N'Platform', @Code, N'Permanently delete an archived company''s data');
            """,
            new { Code = PlatformPermissions.TenantsDelete },
            cancellationToken: cancellationToken));

        // Platform-scope permission: it only works on a platform-tenant token whatever role holds it.
        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, tenantId: PlatformTenant.Id, "SUPER_ADMIN",
            [PlatformPermissions.TenantsDelete], cancellationToken);

        foreach (var seed in AuditEventRegistrySeed.All.Where(s => AuditKeys.Contains(s.EventKey)))
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'AuditEventDefinitions')
                    RETURN;
                IF EXISTS (SELECT 1 FROM AuditEventDefinitions WHERE EventKey = @EventKey)
                    UPDATE AuditEventDefinitions SET
                        DisplayName = @DisplayName, Category = @Category, Severity = @Severity,
                        Description = COALESCE(Description, @Description), SortOrder = @SortOrder,
                        Visible = @Visible, IsActive = 1, IsSystem = 1, UpdatedAt = SYSUTCDATETIME()
                    WHERE EventKey = @EventKey;
                ELSE
                    INSERT INTO AuditEventDefinitions (
                        EventKey, DisplayName, Category, Severity, Description, SortOrder, Visible, IsActive, IsSystem)
                    VALUES (@EventKey, @DisplayName, @Category, @Severity, @Description, @SortOrder, @Visible, 1, 1);
                """,
                new { seed.EventKey, seed.DisplayName, seed.Category, seed.Severity, seed.Description, seed.SortOrder, seed.Visible },
                cancellationToken: cancellationToken));
        }

        logger.LogInformation("TenantPurgeMigration applied.");
    }
}
