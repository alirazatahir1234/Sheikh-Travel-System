namespace SheikhTravelSystem.Application.Common.Security;

/// <summary>
/// One source of truth for the platform role-code strings used by:
/// <list type="bullet">
///   <item>NotificationRecipientResolver.PlatformCodesFor — picks users to notify.</item>
///   <item>NotificationHub.IsDispatcherOrAdmin — decides who auto-joins the dispatcher SignalR group.</item>
/// </list>
/// Before this class the two lists had drifted — a user could be in the dispatcher group
/// SignalR broadcasts land on but be missing from the recipient resolver (or the other way
/// around), producing silent "where did the notification go?" bugs.
/// Every tenant is seeded with TENANT_ADMIN, OWNER and FLEET_MANAGER by
/// TenantProvisioningService, so all three MUST count as admin here.
/// </summary>
public static class PlatformRoleCodes
{
    /// <summary>Super-admin + tenant-admin level users who should see ops-wide notifications.</summary>
    public static readonly IReadOnlyList<string> Admin =
    [
        "SUPER_ADMIN",
        "TENANT_ADMIN",
        "OWNER",
        "FLEET_MANAGER",
        "DRIVER_MANAGER"
    ];

    /// <summary>Dispatch desk / GPS ops users.</summary>
    public static readonly IReadOnlyList<string> Dispatcher =
    [
        "DISPATCHER",
        "GPS_OPERATOR"
    ];

    /// <summary>Drivers.</summary>
    public static readonly IReadOnlyList<string> Driver = ["DRIVER"];

    /// <summary>Accounting / finance team.</summary>
    public static readonly IReadOnlyList<string> Accountant = ["ACCOUNTANT"];

    /// <summary>
    /// The union used by SignalR hub auto-join for the dispatcher group.
    /// Matches Admin + Dispatcher so anyone who can act on alerts gets the real-time push.
    /// </summary>
    public static readonly IReadOnlySet<string> DispatcherGroupMembership =
        new HashSet<string>(Admin.Concat(Dispatcher), StringComparer.OrdinalIgnoreCase);
}
