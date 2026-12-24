using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

public sealed record LimitUsage(int? Used, int? Limit, int? PlanLimit, string Source, bool IsHard);

/// <summary>
/// What a tenant may use right now, computed from its subscription, plan version, overrides and
/// usage. This is the only thing the API, the login, the module checks and the clients look at.
/// </summary>
public sealed record Entitlements(
    int TenantId,
    SubscriptionStatus Status,
    AccessLevel Access,
    /// <summary>Plan modules plus added minus removed, before the status is applied.</summary>
    IReadOnlySet<string> LicensedModules,
    /// <summary>What can be used now: <see cref="LicensedModules"/> cut down by the status.</summary>
    IReadOnlySet<string> Modules,
    IReadOnlyDictionary<string, LimitUsage> Limits,
    SubscriptionBanner? Banner,
    DateOnly? SuspendsOn,
    bool GpsIntakeOn,
    string PlanName,
    int PlanVersion,
    string Version)
{
    public bool HasModule(string code) => Modules.Contains(code);

    public bool IsLicensed(string code) => LicensedModules.Contains(code);

    public bool IsReadOnly => Access == AccessLevel.ReadOnly;

    public bool IsBlocked => Access is AccessLevel.BillingOnly or AccessLevel.None;

    public bool CanLogin(bool isBillingUser) => SubscriptionEvaluator.CanLogin(Access, isBillingUser);
}

public interface IEntitlementService
{
    /// <summary>The tenant's entitlement, cached for a minute.</summary>
    ValueTask<Entitlements> GetAsync(int tenantId, CancellationToken ct = default);

    /// <summary>Drops the cached entitlement after a change so the next read is fresh.</summary>
    void Invalidate(int tenantId);
}

/// <summary>Keeps the tenant's module rows equal to plan + overrides, for every reader that still uses them.</summary>
public interface ISubscriptionModuleSync
{
    Task SyncAsync(int tenantId, CancellationToken ct = default);
}

public static class EntitlementBuilder
{
    /// <param name="enforce">
    /// False = the "enforcement off" switch: the status is still reported, but nobody is
    /// restricted by it.
    /// </param>
    public static Entitlements Build(EntitlementData data, DateOnly today, bool enforce = true)
    {
        var state = data.State;
        var licensed = LicensedModules(data, today);
        var modules = enforce
            ? EntitlementResolver.EffectiveModules(licensed, state.Status)
            : EntitlementResolver.EffectiveModules(licensed, SubscriptionStatus.Active);
        var access = enforce ? state.Access : AccessLevel.Full;
        var timeline = state.Timeline(today);

        var banner = SubscriptionBannerBuilder.Build(
            state.Status, timeline, state.Rules, today, state.CurrentPeriodEnd, state.TrialEndsOn,
            data.OldestOpenInvoiceNumber is { } number && data.OldestOpenInvoiceDueOn is { } due
                ? new BannerInvoice(number, data.OldestOpenInvoiceBalance, state.CurrencyCode, due)
                : null,
            state.Outstanding, state.CurrencyCode,
            hasGps: licensed.Contains(TenantModuleCatalog.GpsModuleCode));

        return new Entitlements(
            state.TenantId, state.Status, access, licensed, modules, Limits(data, today), banner,
            timeline.SuspendsOn,
            !enforce || SubscriptionEvaluator.IsIngestOn(state.Snapshot(), today),
            state.PlanName, state.PlanVersion, Convert.ToBase64String(state.RowVersion));
    }

    public static IReadOnlySet<string> LicensedModules(EntitlementData data, DateOnly today)
    {
        var inForce = data.Overrides.Where(o => o.IsInForce(today)).ToList();
        return TenantModuleCatalog.WithProductRules(EntitlementResolver.LicensedModules(
            data.PlanModules.Where(m => !m.IsAddOn).Select(m => m.ModuleCode)
                .Concat(data.State.AddOns.Where(a => a.IsInForce(today)).Select(a => a.ModuleCode)),
            inForce.Where(o => o.Kind == OverrideRecord.KindAddModule).Select(o => o.Key),
            inForce.Where(o => o.Kind == OverrideRecord.KindRemoveModule).Select(o => o.Key)));
    }

    public static IReadOnlyDictionary<string, LimitUsage> Limits(EntitlementData data, DateOnly today)
    {
        var overrides = data.Overrides
            .Where(o => o.Kind == OverrideRecord.KindLimit && o.IsInForce(today))
            .GroupBy(o => o.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.Id).First(), StringComparer.OrdinalIgnoreCase);
        var planLimits = data.PlanLimits.ToDictionary(l => l.LimitKey, StringComparer.OrdinalIgnoreCase);
        // Vehicles and GPS devices are counted only for a company that has the module they belong to.
        var licensed = LicensedModules(data, today);
        var hasFleet = licensed.Contains(TenantModuleCatalog.FleetModuleCode);
        var vehicles = hasFleet ? data.State.LicensedUnits : 0;
        var devices = licensed.Contains(TenantModuleCatalog.GpsModuleCode) ? data.State.LicensedUnits : 0;

        var limits = new Dictionary<string, LimitUsage>(StringComparer.OrdinalIgnoreCase)
        {
            [EntitlementResolver.LimitVehicles] = new(hasFleet ? data.Usage.Vehicles : 0, vehicles, vehicles, "SubscriptionUnits", true),
            [EntitlementResolver.LimitGpsDevices] = new(data.Usage.GpsDevices, devices, devices, "SubscriptionUnits", true)
        };

        foreach (var key in EntitlementResolver.PlanLimitKeys)
        {
            planLimits.TryGetValue(key, out var plan);
            var hasOverride = overrides.TryGetValue(key, out var over);
            int? used = key switch
            {
                EntitlementResolver.LimitUsers => data.Usage.Users,
                EntitlementResolver.LimitDrivers => data.Usage.Drivers,
                EntitlementResolver.LimitBranches => data.Usage.Branches,
                _ => null // history, storage and AI credits are not counted here
            };
            limits[key] = new LimitUsage(
                used,
                EntitlementResolver.Limit(plan?.LimitValue, hasOverride, over?.Value),
                plan?.LimitValue,
                hasOverride ? "Override" : "Plan",
                plan?.IsHard ?? true);
        }

        return limits;
    }
}
