namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>
/// Custom sign-in domains of a company (TenantDomains). Every method except
/// <see cref="HostnameExistsAsync"/> and <see cref="ResolveVerifiedHostAsync"/> is tenant-filtered.
/// </summary>
public interface ITenantDomainRepository
{
    Task<IReadOnlyList<TenantDomainRow>> ListAsync(int tenantId, CancellationToken cancellationToken = default);

    Task<TenantDomainRow?> GetAsync(int tenantId, int id, CancellationToken cancellationToken = default);

    Task<int> CountAsync(int tenantId, CancellationToken cancellationToken = default);

    Task<int> AddAsync(int tenantId, string hostname, string verificationToken, int? createdByUserId, CancellationToken cancellationToken = default);

    /// <summary>PLATFORM-SCOPE: hostnames are unique across all companies.</summary>
    Task<bool> HostnameExistsAsync(string hostname, CancellationToken cancellationToken = default);

    Task RecordCheckAsync(int tenantId, int id, bool verified, string? error, CancellationToken cancellationToken = default);

    /// <summary>Makes a verified domain the company's primary one (clears the others). False when not found / not verified.</summary>
    Task<bool> SetPrimaryAsync(int tenantId, int id, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(int tenantId, int id, CancellationToken cancellationToken = default);

    /// <summary>PLATFORM-SCOPE (anonymous sign-in): verified domain of an active company, else null.</summary>
    Task<ResolvedTenantHost?> ResolveVerifiedHostAsync(string hostname, CancellationToken cancellationToken = default);
}

public sealed record TenantDomainRow(
    int Id,
    int TenantId,
    string Hostname,
    string Status,
    string VerificationToken,
    bool IsPrimary,
    DateTime CreatedAt,
    DateTime? VerifiedAtUtc,
    DateTime? LastCheckedAtUtc,
    string? LastCheckError);

public sealed record ResolvedTenantHost(int TenantId, string Slug, string Name);
