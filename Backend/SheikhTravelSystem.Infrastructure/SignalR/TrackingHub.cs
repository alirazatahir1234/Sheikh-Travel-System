using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.CustomerPortal;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.SignalR;

/// <summary>
/// Live GPS / SOS hub. Groups are tenant-scoped (same pattern as <see cref="NotificationHub"/>)
/// so dispatchers never receive another tenant's positions. Authorized platform operators
/// (<see cref="PlatformPermissionClaims.CanSwitchTenant"/>) also join the platform dispatchers
/// group so cross-company live maps receive real-time movement updates.
/// A portal customer may join only the group of their own booking, inside <see cref="PortalTrackingWindow"/>.
/// </summary>
[Authorize]
public class TrackingHub(IDbConnectionFactory dbFactory, ICustomerPortalRepository portalRepository) : Hub
{
    public const string PlatformDispatchersGroup = "platform:dispatchers";
    public static string DispatcherGroup(int tenantId) => $"tenant_{tenantId}:dispatchers";
    public static string VehicleGroup(int tenantId, int vehicleId) => $"tenant_{tenantId}:vehicle_{vehicleId}";
    public static string BookingGroup(int tenantId, int bookingId) => $"tenant_{tenantId}:booking_{bookingId}";

    public override Task OnConnectedAsync()
    {
        TrackingHubMetrics.Increment();
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        TrackingHubMetrics.Decrement();
        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>
    /// Client-pushed fake positions are not allowed. Authoritative fixes come from
    /// <see cref="Services.LocationBroadcastService"/> after server-side ingest.
    /// </summary>
    public Task SendLocationUpdate(int vehicleId, double latitude, double longitude, decimal speed)
        => throw new HubException("Client location broadcast is not allowed.");

    public async Task JoinDispatcherGroup()
    {
        if (!TryGetTenantId(out var tenantId))
            throw new HubException("Tenant required to join dispatcher group.");
        if (PortalUserContext.IsPortalCustomer(Context.User))
            throw new HubException("Not authorized to join the dispatcher group.");

        await Groups.AddToGroupAsync(Context.ConnectionId, DispatcherGroup(tenantId));

        if (PlatformPermissionClaims.CanSwitchTenant(Context.User))
            await Groups.AddToGroupAsync(Context.ConnectionId, PlatformDispatchersGroup);
    }

    public async Task LeaveDispatcherGroup()
    {
        if (!TryGetTenantId(out var tenantId))
            return;

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, DispatcherGroup(tenantId));

        if (PlatformPermissionClaims.CanSwitchTenant(Context.User))
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, PlatformDispatchersGroup);
    }

    /// <summary>
    /// SG-06: a Super Admin switching to another company joins that company's dispatcher group.
    /// Optionally leaves the previous company's group in one round-trip.
    /// </summary>
    public async Task JoinCompanyDispatchers(int tenantId, int? leaveTenantId)
    {
        if (!PlatformPermissionClaims.CanSwitchTenant(Context.User))
            throw new HubException("Only platform operators can switch company dispatchers.");
        if (tenantId <= 0)
            throw new HubException("Tenant ID is required.");

        if (leaveTenantId is > 0 && leaveTenantId.Value != tenantId)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, DispatcherGroup(leaveTenantId.Value));

        await Groups.AddToGroupAsync(Context.ConnectionId, DispatcherGroup(tenantId));
    }

    public async Task JoinVehicleGroup(int vehicleId)
    {
        if (!TryGetTenantId(out var tenantId))
            throw new HubException("Tenant required to join vehicle group.");
        if (PortalUserContext.IsPortalCustomer(Context.User))
            throw new HubException("Not authorized to join this vehicle group.");

        var vehicleTenantId = tenantId;
        if (PlatformPermissionClaims.CanSwitchTenant(Context.User))
        {
            var resolvedTenantId = await ResolveVehicleTenantIdAsync(vehicleId);
            if (resolvedTenantId is null or <= 0)
                throw new HubException("Not authorized to join this vehicle group.");
            vehicleTenantId = resolvedTenantId.Value;
        }
        else if (!await VehicleBelongsToTenantAsync(vehicleId, tenantId))
        {
            throw new HubException("Not authorized to join this vehicle group.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, VehicleGroup(vehicleTenantId, vehicleId));
    }

    public async Task LeaveVehicleGroup(int vehicleId)
    {
        if (!TryGetTenantId(out var tenantId))
            return;

        if (PlatformPermissionClaims.CanSwitchTenant(Context.User))
        {
            var resolvedTenantId = await ResolveVehicleTenantIdAsync(vehicleId);
            if (resolvedTenantId is int tid and > 0)
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, VehicleGroup(tid, vehicleId));
                return;
            }
        }

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, VehicleGroup(tenantId, vehicleId));
    }

    public async Task JoinBookingGroup(int bookingId)
    {
        if (!TryGetTenantId(out var tenantId))
            throw new HubException("Tenant required to join booking group.");

        var allowed = PortalUserContext.IsPortalCustomer(Context.User)
            ? await PortalCustomerMayTrackAsync(bookingId, tenantId)
            : await BookingBelongsToTenantAsync(bookingId, tenantId);
        if (!allowed)
            throw new HubException("Not authorized to join this booking group.");

        await Groups.AddToGroupAsync(Context.ConnectionId, BookingGroup(tenantId, bookingId));
    }

    public async Task LeaveBookingGroup(int bookingId)
    {
        if (!TryGetTenantId(out var tenantId))
            return;

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, BookingGroup(tenantId, bookingId));
    }

    private bool TryGetTenantId(out int tenantId)
    {
        tenantId = 0;
        var claim = Context.User?.FindFirst("tenantId")?.Value
                    ?? Context.User?.FindFirst("tenant_id")?.Value;
        return int.TryParse(claim, out tenantId) && tenantId > 0;
    }

    /// <summary>The same rule as the portal's tracking page: the customer's own booking, around its pickup.</summary>
    private async Task<bool> PortalCustomerMayTrackAsync(int bookingId, int tenantId)
    {
        var phone = PortalUserContext.GetPhone(Context.User);
        if (string.IsNullOrWhiteSpace(phone)
            || !await portalRepository.CustomerOwnsBookingAsync(
                tenantId, bookingId, phone, PortalUserContext.GetCustomerId(Context.User), Context.ConnectionAborted))
            return false;

        var booking = await portalRepository.GetBookingStatusVehicleAsync(tenantId, bookingId, Context.ConnectionAborted);
        return booking is { } b
            && PortalTrackingWindow.IsOpen((BookingStatus)b.Status, b.PickupTime, DateTime.UtcNow);
    }

    private async Task<int?> ResolveVehicleTenantIdAsync(int vehicleId)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT TenantId FROM Vehicles WHERE Id = @VehicleId AND IsDeleted = 0",
            new { VehicleId = vehicleId }));
    }

    private async Task<bool> VehicleBelongsToTenantAsync(int vehicleId, int tenantId)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT CASE WHEN EXISTS(
                SELECT 1 FROM Vehicles
                WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0
            ) THEN 1 ELSE 0 END
            """,
            new { VehicleId = vehicleId, TenantId = tenantId }));
    }

    private async Task<bool> BookingBelongsToTenantAsync(int bookingId, int tenantId)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT CASE WHEN EXISTS(
                SELECT 1 FROM Bookings
                WHERE Id = @BookingId AND TenantId = @TenantId AND IsDeleted = 0
            ) THEN 1 ELSE 0 END
            """,
            new { BookingId = bookingId, TenantId = tenantId }));
    }
}
