using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Subscriptions;

namespace SheikhTravelSystem.Infrastructure.Services.Subscriptions;

/// <summary>
/// The one entitlement of a tenant, cached for a minute per API node. A change on this node
/// drops the entry at once; other nodes drop it when they read the outbox, or after the minute.
/// </summary>
public sealed class EntitlementService(
    IMemoryCache cache,
    ISubscriptionRepository repository,
    IOptionsMonitor<SubscriptionManagementOptions> options) : IEntitlementService
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    private static string Key(int tenantId) => $"subscription-entitlement:{tenantId}";

    public async ValueTask<Entitlements> GetAsync(int tenantId, CancellationToken ct = default)
    {
        if (cache.TryGetValue(Key(tenantId), out Entitlements? cached) && cached is not null)
            return cached;

        var utcNow = DateTimeOffset.UtcNow;
        var data = await repository.GetEntitlementDataAsync(tenantId, utcNow, ct);
        if (data is null || data.State.PlanVersionId is null)
        {
            await repository.EnsureAsync(tenantId, utcNow, ct);
            data = await repository.GetEntitlementDataAsync(tenantId, utcNow, ct)
                   ?? throw new InvalidOperationException($"Subscription of tenant {tenantId} could not be loaded.");
        }

        var entitlements = EntitlementBuilder.Build(data, data.State.Today(utcNow), options.CurrentValue.EnforcementEnabled);
        cache.Set(Key(tenantId), entitlements, CacheFor);
        return entitlements;
    }

    public void Invalidate(int tenantId) => cache.Remove(Key(tenantId));
}

/// <summary>
/// Writes the tenant's module rows (and the legacy menu keys) from plan + overrides, so menus,
/// dashboards and every older reader agree with the entitlement. The status is not applied here:
/// these rows say what the tenant is licensed for, the entitlement says what it may use now.
/// </summary>
public sealed class SubscriptionModuleSync(
    ISubscriptionRepository repository,
    IPlatformRepository platformRepository,
    ITenantModuleService tenantModuleService,
    ITenantRoleSeedService tenantRoleSeedService,
    IAuditService auditService) : ISubscriptionModuleSync
{
    public async Task SyncAsync(int tenantId, CancellationToken ct = default)
    {
        var utcNow = DateTimeOffset.UtcNow;
        var data = await repository.GetEntitlementDataAsync(tenantId, utcNow, ct);
        if (data is null || data.State.PlanVersionId is null) return;

        var today = data.State.Today(utcNow);
        var limits = EntitlementBuilder.Limits(data, today);
        int? Limit(string key) => limits.TryGetValue(key, out var limit) ? limit.Limit : null;
        await repository.SyncLegacyLimitsAsync(
            tenantId,
            Limit(SheikhTravelSystem.Application.Features.Subscriptions.Rules.EntitlementResolver.LimitUsers),
            Limit(SheikhTravelSystem.Application.Features.Subscriptions.Rules.EntitlementResolver.LimitDrivers),
            Limit(SheikhTravelSystem.Application.Features.Subscriptions.Rules.EntitlementResolver.LimitBranches),
            Limit(SheikhTravelSystem.Application.Features.Subscriptions.Rules.EntitlementResolver.LimitStorageGb),
            Limit(SheikhTravelSystem.Application.Features.Subscriptions.Rules.EntitlementResolver.LimitAiCredits),
            ct);

        var licensed = EntitlementBuilder.LicensedModules(data, today);
        var codes = ModuleRegistrySeed.ExpandToggleableWithDependencies(
            licensed.Concat(TenantModuleCatalog.CoreModuleCodes));

        var before = await platformRepository.GetTenantModuleCodesOrderedAsync(tenantId, ct);
        if (before.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(codes)) return;

        await platformRepository.ReplaceTenantModulesAsync(tenantId, codes, ct);
        await tenantModuleService.SyncLegacyJsonAsync(tenantId, codes, ct);

        // Opt-in modules are not in the role templates: their permissions go to the company's
        // administrator roles when the module is switched on, and are taken back from every role
        // of the company when it is switched off.
        var newlyEnabled = ModulePermissionGrants.NewlyEnabled(before, codes);
        if (newlyEnabled.Count > 0)
            await tenantRoleSeedService.GrantModulePermissionsAsync(tenantId, newlyEnabled, ct);

        var revoke = ModulePermissionGrants.CodesToRevoke(ModulePermissionGrants.NewlyDisabled(before, codes), codes);
        if (revoke.Count > 0)
        {
            var removed = await tenantRoleSeedService.RevokePermissionsAsync(tenantId, revoke, ct);
            if (removed > 0)
                await auditService.LogAsync("ModulePermissionsRevoked", "Tenant", tenantId, ct);
        }
    }
}
