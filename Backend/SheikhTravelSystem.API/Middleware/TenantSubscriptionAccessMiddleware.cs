using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.API.Middleware;

/// <summary>
/// Gates every authenticated API call by the company's subscription.
/// <list type="bullet">
/// <item>Company switched off by an admin: 403 <c>tenant_deactivated</c>, as before.</item>
/// <item>Suspended, expired or pending (billing-only): only the billing routes, the entitlement
/// and the safety routes of the driver app answer; everything else is 402.</item>
/// <item>Terminated: 402 for everything but sign-in routes.</item>
/// </list>
/// Read-only (Restricted) is enforced one layer in, per command, by
/// <see cref="SubscriptionEntitlementBehavior{TRequest,TResponse}"/>. Platform staff are exempt.
/// </summary>
public sealed class TenantSubscriptionAccessMiddleware(RequestDelegate next)
{
    public const string CodeTenantDeactivated = SubscriptionLoginGate.CodeTenantDeactivated;

    public async Task InvokeAsync(
        HttpContext context,
        ITenantContext tenantContext,
        IPlatformRepository platformRepository,
        IEntitlementService entitlements)
    {
        var path = context.Request.Path.Value ?? "";
        if (context.User.Identity?.IsAuthenticated != true
            || IsExemptPath(path)
            || PlatformPermissionClaims.HasPlatformScopeExemption(context.User))
        {
            await next(context);
            return;
        }

        var tenantId = tenantContext.TenantId ?? 0;
        if (tenantId <= 0)
        {
            await next(context);
            return;
        }

        var access = await platformRepository.GetTenantSubscriptionAccessAsync(tenantId, context.RequestAborted);
        if (access is null)
        {
            await next(context);
            return;
        }

        if (!access.Value.TenantIsActive)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                message = "This company account is deactivated. Contact SheikhGo billing to restore access.",
                code = CodeTenantDeactivated
            });
            return;
        }

        Entitlements entitlement;
        try
        {
            entitlement = await entitlements.GetAsync(tenantId, context.RequestAborted);
        }
        catch (NotFoundException)
        {
            await next(context);
            return;
        }

        if (!entitlement.IsBlocked || IsAllowedWhileBlocked(path, entitlement))
        {
            await next(context);
            return;
        }

        var isBillingUser = context.User.HasClaim("permission", SubscriptionPermissions.TenantBillingView);
        var (code, title, detail) = entitlement.Access == AccessLevel.None
            ? (SubscriptionBlockCodes.Suspended, "This company's account is closed", "Contact SheikhGo billing.")
            : isBillingUser
                ? (SubscriptionBlockCodes.BillingScopeOnly, "Your company's account is paused",
                    "Only billing is available until the account is restored. Your vehicles are still being tracked.")
                : (SubscriptionBlockCodes.Suspended, "Your company's account is paused",
                    "Ask your administrator to contact SheikhGo billing.");
        await SubscriptionProblem.WriteAsync(context, code, title, entitlement.Status, entitlement.SuspendsOn, detail);
    }

    private static bool IsExemptPath(string path)
    {
        // Auth + health + public website must remain reachable.
        if (path.StartsWith("/health", StringComparison.OrdinalIgnoreCase))
            return true;
        if (path.StartsWith("/api/auth", StringComparison.OrdinalIgnoreCase))
            return true;
        if (path.StartsWith("/api/website", StringComparison.OrdinalIgnoreCase))
            return true;
        // Ending a support session must work even for a blocked company.
        if (path.StartsWith("/api/impersonation", StringComparison.OrdinalIgnoreCase))
            return true;
        // Platform admin APIs remain available to platform-scope operators (checked above).
        // Non-admin users hitting /api/platform still go through the gate.
        if (path.StartsWith("/hubs/", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    /// <summary>What still answers while a company has billing-only access.</summary>
    private static bool IsAllowedWhileBlocked(string path, Entitlements entitlement)
    {
        // Signing out must always be able to stop pushes to this phone.
        if (path.Equals("/api/ai/device-tokens/unregister", StringComparison.OrdinalIgnoreCase)) return true;

        if (entitlement.Access == AccessLevel.None) return false;

        // The company's own billing: plan, invoices, the entitlement the clients read.
        if (path.StartsWith("/api/me/", StringComparison.OrdinalIgnoreCase)) return true;

        // Safety first: the driver app keeps its SOS button, and location sharing continues for
        // as long as GPS data is still taken in.
        if (path.StartsWith("/api/driver-app/sos", StringComparison.OrdinalIgnoreCase)) return true;
        if (entitlement.GpsIntakeOn
            && (path.Equals("/api/driver-app/trips/location", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/api/driver-app/location/batch", StringComparison.OrdinalIgnoreCase)))
            return true;

        return false;
    }
}
