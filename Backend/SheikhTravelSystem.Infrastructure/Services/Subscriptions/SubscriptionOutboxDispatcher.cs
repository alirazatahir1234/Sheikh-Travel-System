using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Infrastructure.Services.Subscriptions;

/// <summary>
/// Makes Traccar follow SheikhGo: a device is enabled in Traccar only while its licence is
/// Active and its tenant's GPS intake is on. Always through Traccar's REST API with the full
/// device object, never by editing its database.
/// <para>
/// Does nothing unless <see cref="SubscriptionManagementOptions.GpsIntakeEnforcement"/> is on.
/// </para>
/// </summary>
public interface ISubscriptionTraccarSync
{
    /// <summary>Brings every device of the tenant in line. Returns how many devices were changed in Traccar.</summary>
    Task<int> ApplyTenantAsync(int tenantId, CancellationToken ct = default);
}

public sealed class SubscriptionTraccarSync(
    ITraccarClient traccar,
    ISubscriptionRepository repository,
    IEntitlementService entitlements,
    IOptionsMonitor<SubscriptionManagementOptions> options,
    ILogger<SubscriptionTraccarSync> logger) : ISubscriptionTraccarSync
{
    public async Task<int> ApplyTenantAsync(int tenantId, CancellationToken ct = default)
    {
        if (!options.CurrentValue.GpsIntakeEnforcement) return 0;

        entitlements.Invalidate(tenantId);
        var entitlement = await entitlements.GetAsync(tenantId, ct);
        var links = await repository.GetDeviceLicenceLinksAsync(tenantId, ct);

        var changed = 0;
        foreach (var link in links)
        {
            if (link.TraccarDeviceId is not { } traccarDeviceId) continue;

            var shouldBeDisabled = !(entitlement.GpsIntakeOn && link.Status == "Active");
            if (link.TraccarDisabled == shouldBeDisabled) continue; // already told Traccar

            var device = await traccar.GetDeviceByIdAsync(traccarDeviceId, ct);
            if (device is null)
            {
                logger.LogWarning("Traccar device {TraccarDeviceId} of tenant {TenantId} was not found", traccarDeviceId, tenantId);
                continue;
            }

            if (device.Disabled != shouldBeDisabled)
            {
                var result = await traccar.UpdateDeviceAsync(new TraccarUpdateDevicePayload(
                    device.Id, device.Name, device.UniqueId, device.Category, device.Phone, device.Model,
                    device.Contact, shouldBeDisabled), ct);
                if (!result.Success)
                    throw new InvalidOperationException(
                        $"Traccar refused the update of device {traccarDeviceId}: {result.ErrorMessage}");
                changed++;
            }

            await repository.SetTraccarDisabledAsync(tenantId, link.LicenceId, shouldBeDisabled, ct);
            logger.LogInformation("Traccar device {TraccarDeviceId} disabled={Disabled}", traccarDeviceId, shouldBeDisabled);
        }

        return changed;
    }
}

/// <summary>
/// Reads the subscription outbox every five seconds. Two kinds of work:
/// what every API node does for itself (drop its cached entitlement, tell its connected
/// clients), and what must happen once across the farm (module rows, Traccar).
/// </summary>
public sealed class SubscriptionOutboxDispatcher(
    IServiceProvider services,
    IHubContext<NotificationHub> hub,
    ILogger<SubscriptionOutboxDispatcher> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private long _lastSeen = -1;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = services.CreateScope();
                    await DispatchOnceAsync(scope.ServiceProvider, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Subscription outbox dispatch failed");
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutting down
        }
    }

    /// <summary>One pass. Public so tests can drive it without the timer.</summary>
    public async Task DispatchOnceAsync(IServiceProvider provider, CancellationToken ct)
    {
        var repository = provider.GetRequiredService<ISubscriptionRepository>();
        var entitlements = provider.GetRequiredService<IEntitlementService>();

        // A node that just started has an empty cache; it only needs what comes after now.
        if (_lastSeen < 0) _lastSeen = await repository.GetOutboxHeadAsync(ct);

        // 1. For this node only: cache and connected clients.
        var news = await repository.GetOutboxSinceAsync(_lastSeen, 200, ct);
        foreach (var tenantId in news.Select(m => m.TenantId).Distinct())
        {
            entitlements.Invalidate(tenantId);
            await hub.Clients.Group(NotificationHub.TenantGroup(tenantId)).SendAsync("EntitlementsChanged", tenantId, ct);
        }
        if (news.Count > 0) _lastSeen = news[^1].Id;

        // 2. Once across the farm.
        var claimed = await repository.ClaimOutboxAsync(50, ct);
        foreach (var message in claimed)
        {
            try
            {
                await HandleAsync(provider, message, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Subscription outbox message {MessageId} ({MessageType}) failed, attempt {Attempt}",
                    message.Id, message.Type, message.Attempts);
                await repository.ReleaseOutboxAsync(message.Id, ex.Message, ct);
            }
        }
    }

    private static async Task HandleAsync(IServiceProvider provider, OutboxMessage message, CancellationToken ct)
    {
        switch (message.Type)
        {
            case SubscriptionOutboxTypes.EntitlementsChanged:
            {
                var payload = JsonSerializer.Deserialize<EntitlementsChangedPayload>(message.Payload, Json);
                if (payload?.SyncModules == true)
                    await provider.GetRequiredService<ISubscriptionModuleSync>().SyncAsync(message.TenantId, ct);
                if (payload is not null && payload.Status != payload.PreviousStatus)
                    await provider.GetRequiredService<ISubscriptionTraccarSync>().ApplyTenantAsync(message.TenantId, ct);
                break;
            }

            case SubscriptionOutboxTypes.DeviceLicenceChanged:
                await provider.GetRequiredService<ISubscriptionTraccarSync>().ApplyTenantAsync(message.TenantId, ct);
                break;
        }
    }

    private sealed record EntitlementsChangedPayload(int TenantId, string? Status, string? PreviousStatus, bool SyncModules);
}
