using System.Security.Claims;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Multitenancy;

namespace SheikhTravelSystem.API.Middleware;

public class TenantResolutionMiddleware(RequestDelegate next, ILogger<TenantResolutionMiddleware> logger)
{
    public const string TenantIdHeader = "X-Tenant-Id";
    public const string TenantSlugHeader = "X-Tenant-Slug";
    /// <summary>HttpContext.Items flag: the ERP sent "All companies" (read-only) scope.</summary>
    public const string AllCompaniesScopeItem = "SheikhGo.AllCompaniesScope";

    public async Task InvokeAsync(
        HttpContext context,
        ITenantContext tenantContext,
        ITenantLookupService tenantLookup,
        IConfiguration configuration)
    {
        int? jwtTenantId = null;
        int? headerTenantId = null;
        string? slug = null;

        var tenantClaim = context.User.FindFirst("tenant_id")?.Value;
        if (int.TryParse(tenantClaim, out var fromJwt))
            jwtTenantId = fromJwt;

        if (context.Request.Headers.TryGetValue(TenantIdHeader, out var tidHeader)
            && int.TryParse(tidHeader.FirstOrDefault(), out var fromHeader))
        {
            headerTenantId = fromHeader;
        }

        if (context.Request.Headers.TryGetValue(TenantSlugHeader, out var slugHeader)
            && !string.IsNullOrWhiteSpace(slugHeader.FirstOrDefault()))
        {
            slug = slugHeader.FirstOrDefault()!.Trim().ToLowerInvariant();
        }

        if (string.IsNullOrEmpty(slug) && context.Request.Query.TryGetValue("tenant", out var tenantQuery))
        {
            slug = tenantQuery.FirstOrDefault()?.Trim().ToLowerInvariant();
        }

        var isAuthenticated = context.User.Identity?.IsAuthenticated == true;
        // Default false: production must not silently bind anonymous callers to tenant 1.
        // Development/Local overlays may set MultiTenancy:AllowAnonymousDefaultTenant=true.
        var allowAnonymousDefault = configuration.GetValue("MultiTenancy:AllowAnonymousDefaultTenant", false);

        int? slugResolvedTenantId = null;
        if (!string.IsNullOrEmpty(slug))
        {
            try
            {
                slugResolvedTenantId = await tenantLookup.GetTenantIdBySlugAsync(slug, context.RequestAborted);
            }
            catch (Microsoft.Data.SqlClient.SqlException) when (
                allowAnonymousDefault
                && !isAuthenticated
                && string.Equals(slug, "default", StringComparison.OrdinalIgnoreCase))
            {
                // Unauthenticated slug lookup should not 500 when SQL is down and default is allowed.
                slugResolvedTenantId = TenantResolutionPolicy.AnonymousDefaultTenantId;
            }
        }

        // Preserve existing authenticated fallback when JWT lacks tenant_id.
        if (isAuthenticated && !jwtTenantId.HasValue)
        {
            var userIdClaim = context.User.FindFirst("userId")?.Value
                ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (int.TryParse(userIdClaim, out var userId))
            {
                try
                {
                    jwtTenantId = await tenantLookup.GetTenantIdByUserIdAsync(userId, context.RequestAborted);
                }
                catch (Microsoft.Data.SqlClient.SqlException)
                {
                    // Fall through — handler may return a clearer error.
                }
            }
        }

        var canSwitchTenant = PlatformPermissionClaims.CanSwitchTenant(context.User);
        bool? headerTenantAllowed = null;
        if (canSwitchTenant && headerTenantId.HasValue)
        {
            try
            {
                headerTenantAllowed = await tenantLookup.IsSwitchableTenantAsync(
                    headerTenantId.Value, context.RequestAborted);
            }
            catch (Microsoft.Data.SqlClient.SqlException ex)
            {
                // Fail closed for act-as: unknown DB state must not grant a foreign tenant.
                // Log it: a schema mismatch here turns every request into a 403 with no trace.
                logger.LogError(ex,
                    "Switchable-tenant check failed for HeaderTenantId={HeaderTenantId}; rejecting the request.",
                    headerTenantId.Value);
                headerTenantAllowed = false;
            }
        }

        var allowCrossTenantBypass = canSwitchTenant
            && context.GetEndpoint()?.Metadata.GetMetadata<AllowCrossTenantBypassAttribute>() is not null;

        var decision = TenantResolutionPolicy.Decide(
            jwtTenantId,
            headerTenantId,
            slugResolvedTenantId,
            slug,
            isAuthenticated,
            canSwitchTenant,
            allowAnonymousDefault,
            allowCrossTenantBypass,
            headerTenantAllowed);

        if (decision.Reject)
        {
            logger.LogWarning(
                "Tenant resolution rejected. Path={Path} UserId={UserId} JwtTenantId={JwtTenantId} HeaderTenantId={HeaderTenantId} Reason={Reason}",
                context.Request.Path.Value,
                GetUserId(context.User),
                jwtTenantId,
                headerTenantId,
                decision.RejectReason);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { message = "Forbidden" });
            return;
        }

        // SG-06: "All companies" is read-only — refuse company writes instead of letting them
        // fall through to the operator's own JWT company.
        context.Request.Headers.TryGetValue(AllCompaniesWritePolicy.ScopeHeader, out var scopeHeader);
        var allCompaniesScope = canSwitchTenant
            && !headerTenantId.HasValue
            && AllCompaniesWritePolicy.IsAllScope(scopeHeader.FirstOrDefault());
        if (allCompaniesScope)
            context.Items[AllCompaniesScopeItem] = true;

        if (AllCompaniesWritePolicy.ShouldRejectWrite(
                canSwitchTenant,
                scopeHeader.FirstOrDefault(),
                headerTenantId,
                context.Request.Method,
                context.Request.Path.Value))
        {
            logger.LogInformation(
                "All-companies write refused. Path={Path} Method={Method} UserId={UserId}",
                context.Request.Path.Value,
                context.Request.Method,
                GetUserId(context.User));
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsJsonAsync(new
            {
                success = false,
                code = AllCompaniesWritePolicy.ErrorCode,
                message = AllCompaniesWritePolicy.ErrorMessage
            });
            return;
        }

        if (decision.TenantId.HasValue)
            tenantContext.SetTenant(decision.TenantId.Value, decision.Slug);

        if (decision.CrossTenantBypass)
            tenantContext.SetCrossTenantBypass(true);

        if (!string.IsNullOrEmpty(decision.WarnReason))
        {
            logger.LogWarning(
                "Tenant resolution warning. Path={Path} UserId={UserId} JwtTenantId={JwtTenantId} HeaderTenantId={HeaderTenantId} ResolvedTenantId={ResolvedTenantId} Warn={Warn}",
                context.Request.Path.Value,
                GetUserId(context.User),
                jwtTenantId,
                headerTenantId,
                decision.TenantId,
                decision.WarnReason);
        }

        await next(context);
    }

    private static string? GetUserId(ClaimsPrincipal user) =>
        user.FindFirst("userId")?.Value
        ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
}
