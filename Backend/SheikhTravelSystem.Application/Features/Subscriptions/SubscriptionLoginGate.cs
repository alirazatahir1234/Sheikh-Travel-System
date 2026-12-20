using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// Whether a user may sign in or refresh, by the company's subscription. Full and read-only
/// access let everybody in; billing-only access lets in the people who can settle it (holders of
/// <see cref="SubscriptionPermissions.TenantBillingView"/>). Platform staff are never blocked.
/// </summary>
public static class SubscriptionLoginGate
{
    public const string CodeTenantDeactivated = "tenant_deactivated";

    /// <summary>What a user of a company switched off by SheikhGo staff (Tenants.IsActive = 0) reads.</summary>
    public const string SwitchedOffMessage =
        "This company has been switched off by SheikhGo. Contact SheikhGo support to switch it back on.";

    /// <summary>Null = may sign in. Otherwise the message and machine code to answer with.</summary>
    public static async Task<(string Message, string Code)?> CheckAsync(
        IPlatformRepository platformRepository,
        IEntitlementService entitlements,
        int tenantId,
        IReadOnlyCollection<string> permissions,
        CancellationToken ct)
    {
        // A permission check on a platform-tenant account, not a role name.
        if (tenantId == PlatformTenant.Id && permissions.Any(PlatformPermissions.IsPlatformScopePermission))
            return null;

        var gate = await platformRepository.GetTenantSubscriptionAccessAsync(tenantId, ct);
        if (gate is { TenantIsActive: false })
            return (SwitchedOffMessage, CodeTenantDeactivated);

        Entitlements entitlement;
        try
        {
            entitlement = await entitlements.GetAsync(tenantId, ct);
        }
        catch (NotFoundException)
        {
            return null;
        }

        var isBillingUser = permissions.Contains(SubscriptionPermissions.TenantBillingView, StringComparer.OrdinalIgnoreCase);
        if (entitlement.CanLogin(isBillingUser)) return null;

        return entitlement.Access == AccessLevel.None
            ? ("This company's SheikhGo account is closed. Contact SheikhGo billing.", SubscriptionBlockCodes.Suspended)
            : ("Your company's SheikhGo account is paused. Ask the account owner to sign in and settle the invoice.",
                SubscriptionBlockCodes.Suspended);
    }
}
