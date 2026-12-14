using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Security;

namespace SheikhTravelSystem.Infrastructure.SignalR;

[Authorize]
public class NotificationHub(IUserPresenceService presence) : Hub
{
    public static string UserGroup(int tenantId, int userId) => $"tenant_{tenantId}:user_{userId}";
    public static string DispatcherGroup(int tenantId) => $"tenant_{tenantId}:dispatchers";
    /// <summary>Every signed-in user of a company: used to tell clients their entitlement changed.</summary>
    public static string TenantGroup(int tenantId) => $"tenant_{tenantId}:all";

    public override async Task OnConnectedAsync()
    {
        var tenantId = 0;
        if (TryGetIdentity(out tenantId, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(tenantId, userId));
            await Groups.AddToGroupAsync(Context.ConnectionId, TenantGroup(tenantId));
            await presence.SetBrowserOnlineAsync(userId, true);
        }

        if (tenantId > 0 && IsDispatcherOrAdmin())
            await Groups.AddToGroupAsync(Context.ConnectionId, DispatcherGroup(tenantId));
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (TryGetIdentity(out _, out var userId))
            await presence.SetBrowserOnlineAsync(userId, false);

        await base.OnDisconnectedAsync(exception);
    }

    public async Task JoinUserGroup(int userId)
    {
        if (!TryGetIdentity(out var tenantId, out var callerUserId) || userId != callerUserId)
            throw new HubException("Not authorized to join this user group.");

        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(tenantId, callerUserId));
    }

    public async Task Heartbeat()
    {
        if (TryGetIdentity(out _, out var userId))
            await presence.SetBrowserOnlineAsync(userId, true);
    }

    /// <summary>
    /// SG-06: a Super Admin switching companies joins the new company's notification groups and
    /// leaves the old ones, so the inbox and badge follow the selected company.
    /// </summary>
    public async Task SwitchCompanyGroups(int tenantId, int? leaveTenantId)
    {
        if (!PlatformPermissionClaims.CanSwitchTenant(Context.User))
            throw new HubException("Only platform operators can switch company notifications.");
        if (!TryGetIdentity(out _, out var userId))
            throw new HubException("Identity required.");
        if (tenantId <= 0)
            throw new HubException("Tenant ID is required.");

        if (leaveTenantId is > 0 && leaveTenantId.Value != tenantId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, UserGroup(leaveTenantId.Value, userId));
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, TenantGroup(leaveTenantId.Value));
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, DispatcherGroup(leaveTenantId.Value));
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(tenantId, userId));
        await Groups.AddToGroupAsync(Context.ConnectionId, TenantGroup(tenantId));
        if (IsDispatcherOrAdmin())
            await Groups.AddToGroupAsync(Context.ConnectionId, DispatcherGroup(tenantId));
    }

    private bool TryGetIdentity(out int tenantId, out int userId)
    {
        tenantId = 0;
        userId = 0;
        var tenantClaim = Context.User?.FindFirst("tenantId")?.Value
                          ?? Context.User?.FindFirst("tenant_id")?.Value;
        var userClaim = Context.User?.FindFirst("userId")?.Value;
        return int.TryParse(tenantClaim, out tenantId) && int.TryParse(userClaim, out userId);
    }

    private bool IsDispatcherOrAdmin()
    {
        // Uses the SAME role-code list as NotificationRecipientResolver.PlatformCodesFor via
        // PlatformRoleCodes.DispatcherGroupMembership. Before this, the two lists had drifted
        // (this method accepted "Admin"/"Dispatcher"/"Operations" / "Owner" which the resolver
        // did not — and the resolver listed codes like "DRIVER_MANAGER" which this method did
        // not), so a user could join the dispatcher SignalR group yet never be picked as a
        // notification recipient (or vice versa). Shared constant = no drift.
        var roles = Context.User?.Claims
            .Where(c => c.Type == System.Security.Claims.ClaimTypes.Role)
            .Select(c => c.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];

        return roles.Overlaps(PlatformRoleCodes.DispatcherGroupMembership);
    }
}

public sealed class NotificationRealtimePublisher(
    IHubContext<NotificationHub> hub,
    ILogger<NotificationRealtimePublisher> logger) : INotificationRealtimePublisher
{
    public Task PublishToUserAsync(int userId, object payload, CancellationToken cancellationToken = default)
    {
        if (!TryGetTenantId(payload, nameof(PublishToUserAsync), out var tenantId))
            return Task.CompletedTask;
        return hub.Clients.Group(NotificationHub.UserGroup(tenantId, userId))
            .SendAsync("ReceiveNotification", payload, cancellationToken);
    }

    public Task PublishToDispatchersAsync(object payload, CancellationToken cancellationToken = default)
    {
        if (!TryGetTenantId(payload, nameof(PublishToDispatchersAsync), out var tenantId))
            return Task.CompletedTask;
        return hub.Clients.Group(NotificationHub.DispatcherGroup(tenantId))
            .SendAsync("ReceiveNotification", payload, cancellationToken);
    }

    /// <summary>
    /// Pulls <c>tenantId</c> off the anonymous payload object every publisher sends in.
    /// Previously this fell back to <c>return 1</c> when the property was missing, which meant
    /// any publisher that forgot <c>tenantId</c> silently fanned out to tenant 1's web clients.
    /// Now we drop the publish and log a warning so the bad caller is found in CI/dev instead
    /// of leaking cross-tenant data in production.
    /// </summary>
    internal bool TryGetTenantId(object payload, string caller, out int tenantId)
    {
        tenantId = 0;
        var prop = payload.GetType().GetProperty("tenantId");
        if (prop?.GetValue(payload) is int tid && tid > 0)
        {
            tenantId = tid;
            return true;
        }

        logger.LogWarning(
            "NotificationRealtimePublisher.{Caller}: payload has no positive 'tenantId' property; publish dropped to avoid cross-tenant leak. PayloadType={PayloadType}",
            caller,
            payload.GetType().FullName);
        return false;
    }
}
