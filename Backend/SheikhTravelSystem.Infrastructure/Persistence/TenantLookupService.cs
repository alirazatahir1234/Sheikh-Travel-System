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
                // SG-06: a deleted (archived) company is no longer switchable. Deactivated stays viewable
                // so a Super Admin can reactivate it; suspension is a separate branch.
                // X1: use DeletedAt (always present) instead of the hotfix column IsDeleted.
                """
                SELECT TOP 1 1
                FROM Tenants
                WHERE Id = @TenantId AND DeletedAt IS NULL
                """,
                new { TenantId = tenantId },
                cancellationToken: cancellationToken));
        return found == 1;
    }
}
