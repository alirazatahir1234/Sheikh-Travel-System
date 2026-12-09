using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Infrastructure.SignalR;

public interface IGuardianRealtimePublisher
{
    Task PublishAsync(int tenantId, string eventName, object payload, CancellationToken cancellationToken = default);
}

[Authorize]
public class GuardianHub : Hub
{
    public static string TenantGroup(int tenantId) => $"guardian:tenant_{tenantId}";
    public const string PlatformGroup = "guardian:platform";

    public override async Task OnConnectedAsync()
    {
        var isSuperAdmin = Context.User?.IsInRole(PlatformRoles.SuperAdmin) == true;
        var hasGuardianView = isSuperAdmin
            || Context.User?.Claims.Any(c =>
                (c.Type == "permission" || c.Type == "permissions")
                && string.Equals(c.Value, GuardianPermissions.View, StringComparison.OrdinalIgnoreCase)) == true;

        if (!hasGuardianView)
        {
            Context.Abort();
            return;
        }

        var claim = Context.User?.FindFirst("tenantId")?.Value
                    ?? Context.User?.FindFirst("tenant_id")?.Value;
        if (int.TryParse(claim, out var tenantId) && tenantId > 0)
            await Groups.AddToGroupAsync(Context.ConnectionId, TenantGroup(tenantId));

        if (isSuperAdmin)
            await Groups.AddToGroupAsync(Context.ConnectionId, PlatformGroup);

        await base.OnConnectedAsync();
    }
}

public sealed class GuardianRealtimePublisher(IHubContext<GuardianHub> hub) : IGuardianRealtimePublisher
{
    public async Task PublishAsync(int tenantId, string eventName, object payload, CancellationToken cancellationToken = default)
    {
        await hub.Clients.Group(GuardianHub.TenantGroup(tenantId))
            .SendAsync(eventName, payload, cancellationToken);
        await hub.Clients.Group(GuardianHub.PlatformGroup)
            .SendAsync(eventName, payload, cancellationToken);
    }
}
