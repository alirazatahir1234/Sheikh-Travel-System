using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence;

public sealed class TenantLookupService(IDbConnectionFactory dbFactory) : ITenantLookupService
{
    public async Task<int?> GetTenantIdBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int?>(
            new CommandDefinition(
                "SELECT Id FROM Tenants WHERE Slug = @Slug AND IsActive = 1",
                new { Slug = slug },
                cancellationToken: cancellationToken));
    }

    public async Task<int?> GetTenantIdByUserIdAsync(int userId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int?>(
            new CommandDefinition(
                "SELECT TenantId FROM Users WHERE Id = @UserId AND IsDeleted = 0",
                new { UserId = userId },
                cancellationToken: cancellationToken));
    }

    public async Task<bool> IsSwitchableTenantAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0) return false;

        using var connection = dbFactory.CreateConnection();
        var found = await connection.ExecuteScalarAsync<int?>(
            new CommandDefinition(
                // SG-06: deactivated stays switchable so a Super Admin can reactivate it; suspension
                // is a separate branch. Tenants has no IsDeleted column: filtering on it threw, the
                // middleware fails closed on SqlException, and every request carrying X-Tenant-Id
                // answered 403 (live, 2026-12-14). Company delete adds DeletedAt; filter on that
                // column when it lands, never on a column the live schema does not have.
                """
                SELECT TOP 1 1
                FROM Tenants
                WHERE Id = @TenantId
                """,
                new { TenantId = tenantId },
                cancellationToken: cancellationToken));
        return found == 1;
    }
}
