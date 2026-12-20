namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>
/// Persistence for tenant queries and branding. SQL lives in Infrastructure.
/// </summary>
public interface ITenantRepository
{
    Task<TenantBrandingRow?> GetBrandingAsync(int tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Upserts company contact / locale fields on TenantBranding within the caller's transaction.
    /// Returns the old values (null when no TenantBranding row existed).
    /// Throws <see cref="Exceptions.NotFoundException"/> when the tenant is missing.
    /// </summary>
    Task<TenantBrandingOld?> UpdateBrandingAsync(
        System.Data.IDbConnection connection,
        System.Data.IDbTransaction transaction,
        int tenantId,
        string? website,
        string? supportEmail,
        string? country,
        string? currencyCode,
        string? timeZone,
        CancellationToken cancellationToken = default);

    Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken = default);
}

public sealed record TenantBrandingRow(
    int Id,
    string Name,
    string Slug,
    string? TimeZone = null);

/// <summary>The old TenantBranding values before an update. Never a nullable tuple (Dapper bug).</summary>
public sealed class TenantBrandingOld
{
    public string? Website { get; init; }
    public string? SupportEmail { get; init; }
    public string? Country { get; init; }
    public string? CurrencyCode { get; init; }
    public string? TimeZone { get; init; }
}
