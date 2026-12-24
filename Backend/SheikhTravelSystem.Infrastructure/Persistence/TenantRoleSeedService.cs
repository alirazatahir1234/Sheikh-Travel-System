using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence;

public class TenantRoleSeedService(IDbConnectionFactory dbFactory) : ITenantRoleSeedService
{
    public async Task SeedSystemRolePermissionsAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await TenantRolePermissionSeeder.SeedSystemRolePermissionsForTenantAsync(
            connection, tenantId, cancellationToken);
    }

    public async Task SeedSuperAdminPermissionsAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        if (tenantId != PlatformTenant.Id) return;

        using var connection = dbFactory.CreateConnection();
        var codes = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT PermissionCode FROM Permissions", cancellationToken: cancellationToken))).ToList();

        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, tenantId, "SUPER_ADMIN", codes, cancellationToken);
    }

    public async Task GrantModulePermissionsAsync(int tenantId, IReadOnlyCollection<string> moduleCodes, CancellationToken cancellationToken = default)
    {
        if (moduleCodes.Count == 0) return;

        using var connection = dbFactory.CreateConnection();
        await TenantRolePermissionSeeder.GrantModulePermissionsForTenantAsync(connection, tenantId, moduleCodes, cancellationToken);
    }

    public async Task<int> RevokePermissionsAsync(int tenantId, IReadOnlyCollection<string> permissionCodes, CancellationToken cancellationToken = default)
    {
        if (permissionCodes.Count == 0) return 0;

        using var connection = dbFactory.CreateConnection();
        return await TenantRolePermissionSeeder.RevokePermissionsForTenantAsync(connection, tenantId, permissionCodes, cancellationToken);
    }
}
