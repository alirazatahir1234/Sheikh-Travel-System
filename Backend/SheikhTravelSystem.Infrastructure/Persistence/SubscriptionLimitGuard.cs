using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Infrastructure.Persistence;

/// <summary>
/// The limit check of the subscription model for the create paths: users, drivers, vehicles,
/// GPS devices, branches. It holds a lock per company and limit while the caller inserts, so two
/// requests cannot both read "29 of 30" and both insert. Over the limit answers 402 LIMIT_REACHED.
/// A company without a managed subscription has no caps. Soft limits never block.
/// </summary>
public static class SubscriptionLimitGuard
{
    /// <summary>
    /// For a create path that inserts on its own connection without a transaction: opens the
    /// connection, takes the lock for this session, checks capacity. Dispose after the insert.
    /// </summary>
    public static async Task<IAsyncDisposable> AcquireAsync(
        IDbConnection connection, int tenantId, string limitKey, CancellationToken ct, int adding = 1)
    {
        if (connection.State != ConnectionState.Open) connection.Open();
        var resource = Resource(tenantId, limitKey);
        await LockAsync(connection, null, resource, "Session", ct);
        var held = new SessionLock(connection, resource);
        try
        {
            await CheckAsync(connection, null, tenantId, limitKey, adding, ct);
            return held;
        }
        catch
        {
            await held.DisposeAsync();
            throw;
        }
    }

    /// <summary>For a create path that already runs in a transaction: the lock lasts until it ends.</summary>
    public static async Task EnsureCapacityAsync(
        IDbConnection connection, IDbTransaction transaction, int tenantId, string limitKey, int adding, CancellationToken ct)
    {
        await LockAsync(connection, transaction, Resource(tenantId, limitKey), "Transaction", ct);
        await CheckAsync(connection, transaction, tenantId, limitKey, adding, ct);
    }

    private static string Resource(int tenantId, string limitKey) => $"sub-limit:{tenantId}:{limitKey.ToUpperInvariant()}";

    private static async Task LockAsync(IDbConnection connection, IDbTransaction? tx, string resource, string owner, CancellationToken ct)
    {
        var locked = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            DECLARE @rc INT;
            EXEC @rc = sp_getapplock @Resource = @Resource, @LockMode = N'Exclusive',
                                     @LockOwner = @Owner, @LockTimeout = 5000;
            SELECT @rc;
            """, new { Resource = resource, Owner = owner }, transaction: tx, cancellationToken: ct));
        if (locked < 0) throw new ConflictException("The system is busy checking this limit. Try again.");
    }

    private static async Task CheckAsync(
        IDbConnection connection, IDbTransaction? tx, int tenantId, string limitKey, int adding, CancellationToken ct)
    {
        var key = limitKey.ToUpperInvariant();
        var row = await connection.QuerySingleOrDefaultAsync<LimitRow>(new CommandDefinition("""
            SELECT
                s.Status,
                s.PlanVersionId,
                s.LicensedUnits,
                pl.LimitValue AS PlanLimit,
                CAST(COALESCE(pl.IsHard, 1) AS BIT) AS IsHard,
                CAST(CASE WHEN ov.Id IS NULL THEN 0 ELSE 1 END AS BIT) AS HasOverride,
                ov.Value AS OverrideValue,
                CASE @Key
                    WHEN N'USERS' THEN (SELECT COUNT(*) FROM Users u WHERE u.TenantId = s.TenantId AND u.IsDeleted = 0 AND u.IsActive = 1)
                    WHEN N'DRIVERS' THEN (SELECT COUNT(*) FROM Drivers d WHERE d.TenantId = s.TenantId AND d.IsDeleted = 0)
                    WHEN N'VEHICLES' THEN (SELECT COUNT(*) FROM Vehicles v WHERE v.TenantId = s.TenantId AND v.IsDeleted = 0)
                    WHEN N'GPS_DEVICES' THEN (SELECT COUNT(*) FROM GpsDevices g WHERE g.TenantId = s.TenantId AND g.IsDeleted = 0)
                    WHEN N'BRANCHES' THEN (SELECT COUNT(*) FROM Branches b WHERE b.TenantId = s.TenantId)
                    ELSE 0
                END AS Used
            FROM TenantSubscriptions s
            LEFT JOIN SubscriptionPlanVersionLimits pl ON pl.PlanVersionId = s.PlanVersionId AND pl.LimitKey = @Key
            OUTER APPLY (
                SELECT TOP 1 o.Id, o.Value
                FROM SubscriptionOverrides o
                WHERE o.TenantId = s.TenantId AND o.Kind = N'Limit' AND o.[Key] = @Key AND o.Status = N'Active'
                  AND o.StartsOn <= CAST(SYSUTCDATETIME() AS DATE)
                  AND (o.ExpiresOn IS NULL OR o.ExpiresOn >= CAST(SYSUTCDATETIME() AS DATE))
                ORDER BY o.Id DESC
            ) ov
            WHERE s.TenantId = @TenantId
            """, new { TenantId = tenantId, Key = key }, transaction: tx, cancellationToken: ct));

        if (row is null || row.PlanVersionId is null) return; // not a managed subscription: no caps

        int? limit = key is EntitlementResolver.LimitVehicles or EntitlementResolver.LimitGpsDevices
            ? row.LicensedUnits
            : row.IsHard ? EntitlementResolver.Limit(row.PlanLimit, row.HasOverride, row.OverrideValue) : null;

        if (!EntitlementResolver.WouldExceed(row.Used, adding, limit)) return;

        var label = SubscriptionLabels.Limit(key).ToLowerInvariant();
        throw new SubscriptionBlockedException(
            SubscriptionBlockCodes.LimitReached,
            $"Your plan allows {limit} {label} and all are in use",
            SubscriptionStatusText.ParseOr(row.Status, SubscriptionStatus.Active),
            detail: $"{row.Used} of {limit} {label} are in use. Ask SheikhGo to raise the limit on your subscription.");
    }

    private sealed class LimitRow
    {
        public string? Status { get; set; }
        public int? PlanVersionId { get; set; }
        public int? LicensedUnits { get; set; }
        public int? PlanLimit { get; set; }
        public bool IsHard { get; set; }
        public bool HasOverride { get; set; }
        public int? OverrideValue { get; set; }
        public int Used { get; set; }
    }

    private sealed class SessionLock(IDbConnection connection, string resource) : IAsyncDisposable
    {
        private bool _released;

        public async ValueTask DisposeAsync()
        {
            if (_released) return;
            _released = true;
            if (connection.State != ConnectionState.Open) return; // closing the session released it
            try
            {
                await connection.ExecuteAsync(
                    "EXEC sp_releaseapplock @Resource = @Resource, @LockOwner = N'Session';", new { Resource = resource });
            }
            catch (Exception)
            {
                // The lock goes with the session when the connection closes.
            }
        }
    }
}
