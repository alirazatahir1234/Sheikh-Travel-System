using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;

namespace SheikhTravelSystem.Infrastructure.Authentication;

/// <summary>
/// The current request as the subscription code sees it. Platform staff are told apart by
/// permission claims on a platform-tenant token, never by a role name.
/// </summary>
public sealed class SubscriptionRequestContext(
    IHttpContextAccessor httpContextAccessor,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IPlatformScope platformScope) : ISubscriptionRequestContext
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public int? UserId => currentUser.UserId;

    public int TenantId => tenantContext.GetRequiredTenantId();

    public int? TokenTenantId => PlatformPermissionClaims.TryGetTokenTenantId(User, out var id) ? id : null;

    public bool IsPlatformStaff => PlatformPermissionClaims.HasPlatformScopeExemption(User);

    public bool IsTenantUserRequest =>
        User?.Identity?.IsAuthenticated == true && (tenantContext.TenantId ?? 0) > 0 && !IsPlatformStaff;

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public bool Has(string permission) => platformScope.HasPermission(permission);

    public SubscriptionActor Actor
    {
        get
        {
            var name = User?.FindFirst("name")?.Value
                       ?? User?.FindFirst(ClaimTypes.Name)?.Value
                       ?? User?.FindFirst("full_name")?.Value
                       ?? User?.FindFirst(ClaimTypes.Email)?.Value
                       ?? (UserId is { } id ? $"User {id}" : "Unknown");
            var ip = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
            return new SubscriptionActor(
                IsPlatformStaff ? SubscriptionActor.TypePlatform : SubscriptionActor.TypeTenant, UserId, name, ip);
        }
    }
}
