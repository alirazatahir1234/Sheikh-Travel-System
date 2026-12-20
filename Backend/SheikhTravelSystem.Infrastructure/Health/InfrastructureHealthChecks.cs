using Dapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Infrastructure.Caching;
using SheikhTravelSystem.Infrastructure.SignalR;
using SheikhTravelSystem.Infrastructure.Traccar;

namespace SheikhTravelSystem.Infrastructure.Health;

public sealed class SqlHealthCheck(IDbConnectionFactory dbFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var connection = dbFactory.CreateConnection();
            await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("SELECT 1", cancellationToken: cancellationToken));
            return HealthCheckResult.Healthy("SQL Server reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("SQL Server unreachable.", ex);
        }
    }
}

public sealed class RedisHealthCheck(
    IOptions<CacheOptions> options,
    IServiceProvider services) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(options.Value.RedisConnectionString))
            return HealthCheckResult.Healthy("Redis not configured — using in-memory cache.");

        try
        {
            var cache = services.GetRequiredService<Microsoft.Extensions.Caching.Distributed.IDistributedCache>();
            var key = $"health:{Guid.NewGuid():N}";
            await cache.SetStringAsync(key, "ok", cancellationToken);
            var value = await cache.GetStringAsync(key, cancellationToken);
            cache.Remove(key);
            return value == "ok"
                ? HealthCheckResult.Healthy("Redis reachable.")
                : HealthCheckResult.Degraded("Redis read/write mismatch.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis unreachable.", ex);
        }
    }
}

public sealed class TraccarHealthCheck(
    ITraccarClient traccar,
    ITraccarSyncState syncState,
    IOptions<TraccarOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled)
            return HealthCheckResult.Healthy("Traccar integration disabled.");

        // Cap wait so /health never blocks probes for tens of seconds when Traccar hangs.
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var devices = await traccar.GetDevicesAsync(timeoutCts.Token);
            var snapshot = syncState.Snapshot(connected: true);
            var data = new Dictionary<string, object>
            {
                ["deviceCount"] = devices.Count,
                ["lastPositionSyncAt"] = snapshot.LastPositionSyncAt?.ToString("O") ?? "never",
                ["isRunning"] = snapshot.IsRunning
            };
            return HealthCheckResult.Healthy("Traccar reachable.", data);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Degraded("Traccar health check timed out.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded("Traccar unreachable.", ex);
        }
    }
}

public sealed class SignalRHealthCheck : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var data = new Dictionary<string, object>
        {
            ["hub"] = "/hubs/tracking",
            ["connectedClients"] = TrackingHubMetrics.ConnectedClients
        };
        return Task.FromResult(HealthCheckResult.Healthy("SignalR hub registered.", data));
    }
}

/// <summary>
/// SG-05: fails when no active platform-tenant user holds Platform.Tenants.Manage via RolePermissions.
/// No bypass — power must come from seeded RolePermissions.
/// </summary>
public sealed class PlatformOperatorPermissionsHealthCheck(
    IDbConnectionFactory dbFactory,
    ILogger<PlatformOperatorPermissionsHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var connection = dbFactory.CreateConnection();
            var ok = await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
                SELECT TOP 1 1
                FROM Users u
                INNER JOIN UserRoles ur ON ur.UserId = u.Id
                INNER JOIN Roles r ON r.Id = ur.RoleId
                    AND r.IsActive = 1
                    AND r.TenantId = @PlatformTenantId
                INNER JOIN RolePermissions rp ON rp.RoleId = r.Id
                INNER JOIN Permissions p ON p.Id = rp.PermissionId
                WHERE u.TenantId = @PlatformTenantId
                  AND u.IsActive = 1
                  AND u.IsDeleted = 0
                  AND p.PermissionCode = @Manage
                """,
                new
                {
                    PlatformTenantId = PlatformTenant.Id,
                    Manage = PlatformPermissions.TenantsManage
                },
                cancellationToken: cancellationToken));

            if (ok == 1)
                return HealthCheckResult.Healthy("Platform operator RolePermissions present.");

            logger.LogCritical(
                "SG-05 health check failed: no active user in TenantId={TenantId} holds {Permission} via RolePermissions. See Backend/docs/PLATFORM_OPERATOR_PERMISSIONS_RECOVERY.md.",
                PlatformTenant.Id,
                PlatformPermissions.TenantsManage);

            return HealthCheckResult.Unhealthy(
                $"No active platform-tenant user holds {PlatformPermissions.TenantsManage} via RolePermissions.");
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "SG-05 platform operator permissions health check threw.");
            return HealthCheckResult.Unhealthy("Platform operator permissions health check failed.", ex);
        }
    }
}

/// <summary>
/// Every invite and password-reset email builds its link from <c>Notifications:Email:PortalUrl</c>.
/// In Production that must be an https URL that is not localhost; otherwise the links point at a
/// developer's machine. Degraded (never Unhealthy) and shown only on <c>/health/detail</c>
/// (tag <see cref="DetailOnlyTag"/>): the plain <c>/health</c> must stay "Healthy" for deploy probes
/// and <c>/health/ready</c> must not turn 503 because of it. The API keeps running.
/// </summary>
public sealed class PortalUrlHealthCheck(
    IConfiguration configuration,
    IHostEnvironment environment) : IHealthCheck
{
    public const string ConfigKey = "Notifications:Email:PortalUrl";

    /// <summary>Checks with this tag are left out of <c>/health</c> and <c>/health/ready</c>.</summary>
    public const string DetailOnlyTag = "detail-only";

    /// <summary>The predicate <c>/health</c> and <c>/health/ready</c> use: every check but the detail-only ones.</summary>
    public static bool ExcludeDetailOnly(HealthCheckRegistration registration) =>
        !registration.Tags.Contains(DetailOnlyTag);

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var (healthy, description) = Evaluate(configuration[ConfigKey], environment.IsProduction());
        return Task.FromResult(healthy
            ? HealthCheckResult.Healthy(description)
            : HealthCheckResult.Degraded(description));
    }

    /// <summary>
    /// Healthy outside Production. In Production: Degraded when empty, not https, or localhost / 127.0.0.1.
    /// The description names only the scheme and host, never a path, query string or other setting.
    /// </summary>
    public static (bool Healthy, string Description) Evaluate(string? portalUrl, bool isProduction)
    {
        var value = portalUrl?.Trim();
        if (string.IsNullOrEmpty(value))
            return (!isProduction, "PortalUrl is not set.");

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            return (!isProduction, "PortalUrl is not an absolute URL.");

        var shown = $"PortalUrl is {uri.Scheme}://{uri.Host}";
        if (!isProduction)
            return (true, shown + ".");

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return (false, shown + "; it must be https in Production.");

        if (uri.IsLoopback
            || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Host, "127.0.0.1", StringComparison.Ordinal))
            return (false, shown + "; it must not be localhost in Production.");

        return (true, shown + ".");
    }
}
