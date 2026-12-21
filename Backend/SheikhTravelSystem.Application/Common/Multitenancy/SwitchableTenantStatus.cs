namespace SheikhTravelSystem.Application.Common.Multitenancy;

/// <summary>
/// Console switcher status for SG-11 (includes suspended / expired / deactivated).
/// </summary>
public static class SwitchableTenantStatus
{
    public const string Active = "Active";
    public const string Suspended = "Suspended";
    public const string Expired = "Expired";
    public const string Deactivated = "Deactivated";

    /// <summary>
    /// Priority: Deactivated (!IsActive, switched off by SheikhGo staff) → subscription Suspended →
    /// subscription or tenant Expired → Active.
    /// Tenants.Status 'Suspended' is only the stored word for IsActive = 0, so it is not read as billing.
    /// PastDue/Cancelled without IsActive=0 remain selectable as Active for renew/inspect.
    /// </summary>
    public static string Resolve(bool isActive, string? tenantStatus, string? subscriptionStatus)
    {
        if (!isActive)
            return Deactivated;

        if (Eq(subscriptionStatus, Suspended))
            return Suspended;

        if (Eq(tenantStatus, Expired) || Eq(subscriptionStatus, Expired))
            return Expired;

        return Active;
    }

    private static bool Eq(string? value, string expected) =>
        string.Equals(value?.Trim(), expected, StringComparison.OrdinalIgnoreCase);
}
