using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Security;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

/// <summary>
/// Who an alert goes to. <paramref name="DriverOnlyUserIds"/> are users who receive it only because they
/// drive the vehicle: they see it in the app, but an SMS about their own key turn is not sent to them.
/// </summary>
public sealed record ResolvedRecipients(IReadOnlyList<int> UserIds, IReadOnlySet<int> DriverOnlyUserIds)
{
    public static ResolvedRecipients Of(IReadOnlyList<int> userIds) => new(userIds, new HashSet<int>());
}

public sealed class NotificationRecipientResolver(IDbConnectionFactory dbFactory)
{
    public async Task<IReadOnlyList<int>> ResolveUserIdsAsync(
        NotificationDecisionRequest request,
        int tenantId,
        CancellationToken cancellationToken = default)
        => (await ResolveAsync(request, tenantId, cancellationToken)).UserIds;

    public async Task<ResolvedRecipients> ResolveAsync(
        NotificationDecisionRequest request,
        int tenantId,
        CancellationToken cancellationToken = default)
    {
        if (request.TargetUserId is int directUserId)
            return ResolvedRecipients.Of([directUserId]);

        if (request.TargetUserIds is { Count: > 0 } targets)
            return ResolvedRecipients.Of(targets.Distinct().ToList());

        if (request.Broadcast)
        {
            if (!NotificationRecipientPolicy.AllowsBroadcast(request.EventType))
                return ResolvedRecipients.Of([]);

            using var broadcastConnection = dbFactory.CreateConnection();
            return ResolvedRecipients.Of((await broadcastConnection.QueryAsync<int>(new CommandDefinition("""
                SELECT Id FROM Users
                WHERE IsDeleted = 0 AND IsActive = 1 AND TenantId = @TenantId
                """,
                new { TenantId = tenantId },
                cancellationToken: cancellationToken))).ToList());
        }

        var roles = NotificationRecipientPolicy.RolesFor(request.EventType);
        var userIds = new HashSet<int>();

        using var connection = dbFactory.CreateConnection();
        foreach (var role in roles)
        {
            // Legacy Users.Role column (enum).
            var legacyUsers = await connection.QueryAsync<int>(new CommandDefinition("""
                SELECT Id FROM Users
                WHERE IsDeleted = 0 AND IsActive = 1 AND TenantId = @TenantId AND Role = @Role
                """,
                new { TenantId = tenantId, Role = (int)role },
                cancellationToken: cancellationToken));

            foreach (var id in legacyUsers)
                userIds.Add(id);

            // Platform RBAC (UserRoles → Roles.Code). Many ERP operators are TENANT_ADMIN /
            // FLEET_MANAGER via UserRoles while still needing booking/trip inbox items.
            var codes = PlatformCodesFor(role);
            if (codes.Count == 0)
                continue;

            var rbacUsers = await connection.QueryAsync<int>(new CommandDefinition("""
                SELECT DISTINCT u.Id
                FROM Users u
                INNER JOIN UserRoles ur ON ur.UserId = u.Id
                INNER JOIN Roles r ON r.Id = ur.RoleId AND r.TenantId = u.TenantId
                WHERE u.IsDeleted = 0 AND u.IsActive = 1 AND u.TenantId = @TenantId
                  AND r.IsActive = 1 AND r.Code IN @Codes
                """,
                new { TenantId = tenantId, Codes = codes },
                cancellationToken: cancellationToken));

            foreach (var id in rbacUsers)
                userIds.Add(id);
        }

        var driverOnly = new HashSet<int>();
        var contextual = await ResolveContextualUserIdsAsync(connection, request, tenantId, cancellationToken);

        // The owner of the vehicle (its security profile) is told about every alert on that vehicle.
        var ownerVehicleId = request.VehicleId
            ?? (IsVehicleContextEvent(request.EventType) ? request.ReferenceId : null);
        var ownerUserId = ownerVehicleId is int vehicleId
            ? await QueryVehicleOwnerUserIdAsync(connection, vehicleId, tenantId, cancellationToken)
            : null;

        foreach (var contextualUserId in contextual)
        {
            // Reached only as the driver: not through a role, and not as the owner.
            if (IsVehicleContextEvent(request.EventType)
                && !userIds.Contains(contextualUserId)
                && contextualUserId != ownerUserId)
            {
                driverOnly.Add(contextualUserId);
            }

            userIds.Add(contextualUserId);
        }

        if (ownerUserId is int owner)
        {
            userIds.Add(owner);
            driverOnly.Remove(owner);
        }

        return new ResolvedRecipients(userIds.ToList(), driverOnly);
    }

    private static bool IsVehicleContextEvent(string eventType) =>
        eventType.Equals("ignition_on", StringComparison.OrdinalIgnoreCase)
        || eventType.Equals("ignition_off", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The "Owner Phone" typed on the vehicle's security profile, as typed. It may belong to nobody with a
    /// login, so the alert SMS is sent to the number itself.
    /// </summary>
    public async Task<string?> ResolveVehicleOwnerPhoneAsync(
        int vehicleId, int tenantId, CancellationToken cancellationToken = default)
    {
        if (vehicleId <= 0 || tenantId <= 0)
            return null;

        using var connection = dbFactory.CreateConnection();
        if (!await HasSecurityProfilesAsync(connection, cancellationToken))
            return null;

        var phone = await connection.ExecuteScalarAsync<string?>(new CommandDefinition("""
            SELECT TOP 1 vsp.OwnerPhone
            FROM dbo.VehicleSecurityProfiles vsp
            WHERE vsp.TenantId = @TenantId AND vsp.VehicleId = @VehicleId AND vsp.IsDeleted = 0
            """,
            new { TenantId = tenantId, VehicleId = vehicleId },
            cancellationToken: cancellationToken));

        return string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
    }

    /// <summary>
    /// Profile phone per user (this company's users only), for telling whether two recipients share one number.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, string>> GetUserPhonesAsync(
        IReadOnlyCollection<int> userIds, int tenantId, CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0 || tenantId <= 0)
            return new Dictionary<int, string>();

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<(int Id, string Phone)>(new CommandDefinition("""
            SELECT Id, Phone FROM Users
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id IN @Ids AND Phone IS NOT NULL AND Phone <> ''
            """,
            new { TenantId = tenantId, Ids = userIds },
            cancellationToken: cancellationToken));
        return rows.ToDictionary(r => r.Id, r => r.Phone);
    }

    private static async Task<int?> QueryVehicleOwnerUserIdAsync(
        System.Data.IDbConnection connection, int vehicleId, int tenantId, CancellationToken cancellationToken)
    {
        if (!await HasSecurityProfilesAsync(connection, cancellationToken))
            return null;

        return await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
            SELECT TOP 1 vsp.OwnerUserId
            FROM dbo.VehicleSecurityProfiles vsp
            INNER JOIN Users u ON u.Id = vsp.OwnerUserId AND u.TenantId = vsp.TenantId
                              AND u.IsActive = 1 AND u.IsDeleted = 0
            WHERE vsp.TenantId = @TenantId AND vsp.VehicleId = @VehicleId AND vsp.IsDeleted = 0
            """,
            new { TenantId = tenantId, VehicleId = vehicleId },
            cancellationToken: cancellationToken));
    }

    private static async Task<bool> HasSecurityProfilesAsync(
        System.Data.IDbConnection connection, CancellationToken cancellationToken) =>
        await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID('dbo.VehicleSecurityProfiles', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            cancellationToken: cancellationToken)) == 1;

    // Shared with NotificationHub.IsDispatcherOrAdmin via PlatformRoleCodes so the two lists
    // never drift again. OWNER was previously missing here even though every tenant is seeded
    // with an OWNER role — tenants whose admins only held OWNER silently received nothing.
    private static IReadOnlyList<string> PlatformCodesFor(UserRole role) => role switch
    {
        UserRole.Admin => PlatformRoleCodes.Admin,
        UserRole.Dispatcher => PlatformRoleCodes.Dispatcher,
        UserRole.Driver => PlatformRoleCodes.Driver,
        UserRole.Accountant => PlatformRoleCodes.Accountant,
        _ => []
    };

    private static async Task<IReadOnlyList<int>> ResolveContextualUserIdsAsync(
        System.Data.IDbConnection connection,
        NotificationDecisionRequest request,
        int tenantId,
        CancellationToken cancellationToken)
    {
        if (request.ReferenceId is not int referenceId)
            return [];

        return request.EventType.ToLowerInvariant() switch
        {
            // Ops roles resolved above; also include the booking's assigned driver (Drivers.UserId)
            // so sheikh-driver inbox sees the job when ERP creates a booking with DriverId set.
            "booking_created" => await QueryBookingDriverUserIds(
                connection, referenceId, tenantId, cancellationToken),

            "payment_received" => [],

            // trip_created stays ops-only (role policy); assigned driver is notified via trip_driver_assigned.
            "trip_driver_assigned" or "trip_started" or "trip_completed" or "trip_delayed"
                or "trip_cancelled" or "trip_updated" or "trip_driver_arriving" => await QueryTripContextUserIds(
                    connection, referenceId, tenantId, cancellationToken),

            "driver_fatigue_prompt" => await QueryFatigueEventDriverUserIds(
                connection, referenceId, tenantId, cancellationToken),

            // Ignition events: NotificationRecipientPolicy sends them to ops roles. On top of that
            // the vehicle's currently-assigned driver and its security-profile owner should see
            // every ignition event for the car they're actually responsible for. Both lookups
            // return empty for a vehicle that isn't tracked or doesn't have a current driver, so
            // ops-only tenants are unaffected.
            "ignition_on" or "ignition_off" => await QueryVehicleContextUserIds(
                connection, referenceId, tenantId, cancellationToken),

            _ => []
        };
    }

    private static async Task<IReadOnlyList<int>> QueryVehicleContextUserIds(
        System.Data.IDbConnection connection,
        int vehicleId,
        int tenantId,
        CancellationToken cancellationToken)
    {
        // Union of three sources for a given vehicle, each tenant-scoped:
        //   1) Driver with an active Trip on this vehicle (Status in Started/AtPickup/Enroute)
        //   2) Driver with an active or scheduled AssignmentHistory row on this vehicle
        //   3) OwnerUserId stamped on the vehicle's VehicleSecurityProfiles row
        // Any row may be missing; COALESCE + UNION keeps the set clean.
        var rows = await connection.QueryAsync<int?>(new CommandDefinition("""
            SELECT DISTINCT UserId FROM (
                SELECT d.UserId
                  FROM dbo.Trips t
                  INNER JOIN dbo.Drivers d ON d.Id = t.DriverId AND d.TenantId = t.TenantId AND d.IsDeleted = 0
                 WHERE t.TenantId = @TenantId
                   AND t.VehicleId = @VehicleId
                   AND t.IsDeleted = 0
                   AND t.DriverId IS NOT NULL
                   AND t.Status IN (5, 6, 7)
                UNION
                SELECT d.UserId
                  FROM dbo.AssignmentHistory ah
                  INNER JOIN dbo.Drivers d ON d.Id = ah.DriverId AND d.TenantId = ah.TenantId AND d.IsDeleted = 0
                 WHERE ah.TenantId = @TenantId
                   AND ah.VehicleId = @VehicleId
                   AND ah.IsDeleted = 0
                   AND ah.Status IN (N'Active', N'Scheduled')
                UNION
                SELECT vsp.OwnerUserId
                  FROM dbo.VehicleSecurityProfiles vsp
                 WHERE vsp.TenantId = @TenantId
                   AND vsp.VehicleId = @VehicleId
                   AND vsp.IsDeleted = 0
                   AND vsp.OwnerUserId IS NOT NULL
            ) AS x
            WHERE UserId IS NOT NULL;
            """,
            new { TenantId = tenantId, VehicleId = vehicleId },
            cancellationToken: cancellationToken));

        return rows.Where(r => r.HasValue).Select(r => r!.Value).ToList();
    }

    private static async Task<IReadOnlyList<int>> QueryBookingDriverUserIds(
        System.Data.IDbConnection connection,
        int bookingId,
        int tenantId,
        CancellationToken cancellationToken)
    {
        var rows = await connection.QueryAsync<int?>(new CommandDefinition("""
            SELECT DISTINCT d.UserId
            FROM Bookings b
            INNER JOIN Drivers d ON d.Id = b.DriverId
            WHERE b.Id = @BookingId AND b.TenantId = @TenantId
              AND b.IsDeleted = 0 AND d.UserId IS NOT NULL
            """,
            new { BookingId = bookingId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        return rows.Where(x => x is int id && id > 0).Select(x => x!.Value).ToList();
    }

    private static async Task<IReadOnlyList<int>> QueryFatigueEventDriverUserIds(
        System.Data.IDbConnection connection,
        int fatigueEventId,
        int tenantId,
        CancellationToken cancellationToken)
    {
        var rows = await connection.QueryAsync<int?>(new CommandDefinition("""
            SELECT d.UserId
            FROM DriverFatigueEvents e
            INNER JOIN Drivers d ON d.Id = e.DriverId
            WHERE e.Id = @Id AND e.TenantId = @TenantId AND d.UserId IS NOT NULL
            """,
            new { Id = fatigueEventId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        return rows.Where(x => x is int id && id > 0).Select(x => x!.Value).ToList();
    }

    private static async Task<IReadOnlyList<int>> QueryTripContextUserIds(
        System.Data.IDbConnection connection,
        int tripId,
        int tenantId,
        CancellationToken cancellationToken)
    {
        var rows = await connection.QueryAsync<int?>(new CommandDefinition("""
            SELECT DISTINCT d.UserId
            FROM Trips t
            LEFT JOIN Drivers d ON d.Id = t.DriverId
            WHERE t.Id = @TripId AND t.TenantId = @TenantId AND d.UserId IS NOT NULL
            """,
            new { TripId = tripId, TenantId = tenantId },
            cancellationToken: cancellationToken));

        return rows.Where(x => x is int id && id > 0).Select(x => x!.Value).ToList();
    }
}
