using Dapper;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed class TenantRepository(IDbConnectionFactory dbFactory) : ITenantRepository
{
    public async Task<TenantBrandingRow?> GetBrandingAsync(
        int tenantId,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await connection.QuerySingleOrDefaultAsync<TenantBrandingRow>(
            new CommandDefinition("""
                SELECT t.Id, t.Name, t.Slug,
                       b.TimeZone AS TimeZone
                FROM Tenants t
                LEFT JOIN TenantBranding b ON b.TenantId = t.Id
                WHERE t.Id = @Id AND t.IsActive = 1
                """,
                new { Id = tenantId },
                cancellationToken: cancellationToken));

        return row is null || row.Id == 0 ? null : row;
    }

    public async Task<TenantBrandingOld?> UpdateBrandingAsync(
        System.Data.IDbConnection connection,
        System.Data.IDbTransaction transaction,
        int tenantId,
        string? website,
        string? supportEmail,
        string? country,
        string? currencyCode,
        string? timeZone,
        CancellationToken cancellationToken = default)
    {
        // Lock the company row first so rename, update and branding all wait on the same lock.
        var exists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS(SELECT 1 FROM Tenants WITH (UPDLOCK, ROWLOCK) WHERE Id = @Id) THEN 1 ELSE 0 END",
            new { Id = tenantId }, transaction: transaction, cancellationToken: cancellationToken));
        if (!exists) throw new NotFoundException("Tenant", tenantId);

        // Read old values (null when no row exists).
        var old = await connection.QuerySingleOrDefaultAsync<TenantBrandingOld>(new CommandDefinition(
            "SELECT Website, SupportEmail, Country, CurrencyCode, TimeZone FROM TenantBranding WHERE TenantId = @TenantId",
            new { TenantId = tenantId }, transaction: transaction, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF EXISTS (SELECT 1 FROM TenantBranding WHERE TenantId = @TenantId)
                UPDATE TenantBranding
                SET Website = @Website,
                    SupportEmail = @SupportEmail, Country = @Country, CurrencyCode = @CurrencyCode, TimeZone = @TimeZone
                WHERE TenantId = @TenantId;
            ELSE
                INSERT INTO TenantBranding (TenantId, Website, SupportEmail, Country, CurrencyCode, TimeZone)
                VALUES (@TenantId, @Website, @SupportEmail, @Country, @CurrencyCode, @TimeZone);
            """, new
        {
            TenantId = tenantId,
            Website = website,
            SupportEmail = supportEmail,
            Country = country,
            CurrencyCode = currencyCode,
            TimeZone = timeZone
        }, transaction: transaction, cancellationToken: cancellationToken));

        return old;
    }

    public async Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS(SELECT 1 FROM Tenants WHERE Slug = @Slug) THEN 1 ELSE 0 END",
            new { Slug = slug }, cancellationToken: cancellationToken));
    }
}
