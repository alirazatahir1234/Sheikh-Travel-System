namespace SheikhTravelSystem.Application.Common.Interfaces;

public interface ITenantContext
{
    int? TenantId { get; }
    string? TenantSlug { get; }

    /// <summary>
    /// True only when an endpoint opted in via <c>AllowCrossTenantBypass</c> and the
    /// caller has platform DataRead with no X-Tenant-Id (SG-11). Default is never set.
    /// Legacy tenant-scoped handlers should still prefer <see cref="TenantId"/> when set.
    /// </summary>
    bool IsCrossTenantBypass { get; }

    void SetTenant(int tenantId, string? slug = null);

    /// <summary>
    /// Puts back a tenant captured earlier (null = none). Used by services that borrow the context inside a scope
    /// shared by many companies (e.g. the tracker sync), so the next company's work does not run as this one.
    /// </summary>
    void RestoreTenant(int? tenantId, string? slug)
    {
        if (tenantId is int id)
            SetTenant(id, slug);
    }

    /// <summary>Marks the request as platform cross-tenant (optional working tenant may still be set).</summary>
    void SetCrossTenantBypass(bool enabled);

    int GetRequiredTenantId();
}
