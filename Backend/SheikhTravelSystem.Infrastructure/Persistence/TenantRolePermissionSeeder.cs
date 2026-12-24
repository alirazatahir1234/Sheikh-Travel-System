using Dapper;

namespace SheikhTravelSystem.Infrastructure.Persistence;

/// <summary>
/// Shared SQL helpers for seeding RolePermissions — used by migrations and provisioning.
/// </summary>
internal static class TenantRolePermissionSeeder
{
    public static async Task AssignRolePermissionsForTenantAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        string roleCode,
        IEnumerable<string> permissionCodes,
        CancellationToken ct,
        System.Data.IDbTransaction? transaction = null)
    {
        foreach (var permCode in permissionCodes)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO RolePermissions (RoleId, PermissionId)
                SELECT r.Id, p.Id
                FROM Roles r
                INNER JOIN Permissions p ON p.PermissionCode = @PermCode
                WHERE r.TenantId = @TenantId AND r.Code = @RoleCode
                  AND NOT EXISTS (
                    SELECT 1 FROM RolePermissions rp WHERE rp.RoleId = r.Id AND rp.PermissionId = p.Id
                  );
                """, new { TenantId = tenantId, RoleCode = roleCode, PermCode = permCode },
                transaction: transaction,
                cancellationToken: ct));
        }
    }

    public static async Task SeedSystemRolePermissionsForTenantAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        CancellationToken ct,
        System.Data.IDbTransaction? transaction = null)
    {
        foreach (var (roleCode, permissions) in Application.Common.TenantRolePermissionTemplates.StandardRoles)
        {
            await AssignRolePermissionsForTenantAsync(
                connection, tenantId, roleCode, permissions, ct, transaction);
        }
    }

    /// <summary>
    /// Grants the permissions of the opt-in modules in <paramref name="moduleCodes"/> (per
    /// <see cref="Application.Common.ModulePermissionGrants"/>) to the tenant's administrator roles. Idempotent.
    /// </summary>
    public static async Task GrantModulePermissionsForTenantAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IEnumerable<string> moduleCodes,
        CancellationToken ct,
        System.Data.IDbTransaction? transaction = null)
    {
        var codes = Application.Common.ModulePermissionGrants.CodesFor(moduleCodes);
        if (codes.Count == 0) return;

        foreach (var roleCode in Application.Common.ModulePermissionGrants.Roles)
        {
            await AssignRolePermissionsForTenantAsync(connection, tenantId, roleCode, codes, ct, transaction);
        }
    }

    /// <summary>
    /// Removes <paramref name="permissionCodes"/> from every role of <paramref name="tenantId"/>.
    /// The platform tenant is never touched. Returns the number of role grants removed.
    /// </summary>
    public static async Task<int> RevokePermissionsForTenantAsync(
        System.Data.IDbConnection connection,
        int tenantId,
        IReadOnlyCollection<string> permissionCodes,
        CancellationToken ct,
        System.Data.IDbTransaction? transaction = null)
    {
        if (tenantId == Application.Common.PlatformTenant.Id || permissionCodes.Count == 0) return 0;

        return await connection.ExecuteAsync(new CommandDefinition("""
            DELETE rp
            FROM RolePermissions rp
            INNER JOIN Roles r ON r.Id = rp.RoleId
            INNER JOIN Permissions p ON p.Id = rp.PermissionId
            WHERE r.TenantId = @TenantId AND p.PermissionCode IN @Codes;
            """, new { TenantId = tenantId, Codes = permissionCodes },
            transaction: transaction,
            cancellationToken: ct));
    }

    public static async Task AssignRolePermissionsForAllTenantsAsync(
        System.Data.IDbConnection connection,
        string roleCode,
        IEnumerable<string> permissionCodes,
        CancellationToken ct)
    {
        foreach (var permCode in permissionCodes)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO RolePermissions (RoleId, PermissionId)
                SELECT r.Id, p.Id
                FROM Roles r
                CROSS JOIN Permissions p
                WHERE r.Code = @RoleCode AND p.PermissionCode = @PermCode
                  AND NOT EXISTS (
                    SELECT 1 FROM RolePermissions rp WHERE rp.RoleId = r.Id AND rp.PermissionId = p.Id
                  );
                """, new { RoleCode = roleCode, PermCode = permCode }, cancellationToken: ct));
        }
    }
}
