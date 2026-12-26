using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>
/// The resolution rule of the licensing model:
/// <code>
/// Modules  = (plan modules ∪ add-overrides − remove-overrides) ∩ AllowedBy(status)
/// Limit(k) = override(k) ?? plan limit(k)        // null = unlimited
/// </code>
/// </summary>
public static class EntitlementResolver
{
    /// <summary>Billing is not a product module: it is available whenever sign-in is allowed.</summary>
    public const string BillingModuleCode = "BILLING";

    public const string LimitUsers = "USERS";
    public const string LimitDrivers = "DRIVERS";
    public const string LimitVehicles = "VEHICLES";
    public const string LimitGpsDevices = "GPS_DEVICES";
    public const string LimitBranches = "BRANCHES";
    public const string LimitHistoryDays = "HISTORY_DAYS";
    public const string LimitStorageGb = "STORAGE_GB";
    public const string LimitAiCredits = "AI_CREDITS";

    /// <summary>Limits a plan version carries. Vehicles and GPS devices come from the licensed units instead.</summary>
    public static readonly IReadOnlyList<string> PlanLimitKeys =
        [LimitUsers, LimitDrivers, LimitBranches, LimitHistoryDays, LimitStorageGb, LimitAiCredits];

    public static readonly IReadOnlyList<string> AllLimitKeys =
        [LimitVehicles, LimitGpsDevices, ..PlanLimitKeys];

    /// <summary>
    /// Modules that keep working, read-only, while a tenant is Restricted: the foundation and the records
    /// of each product, so a TravelNexus or Cargo company can still open its files like a GPS company can.
    /// </summary>
    private static readonly HashSet<string> RestrictedCore = new(StringComparer.OrdinalIgnoreCase)
    {
        "DASHBOARD", "GPS", "FLEET", "ACCESS", AlertModuleCatalog.AlertsModuleCode, BillingModuleCode,
        TenantModuleCatalog.TravelAgencyModuleCode, TenantModuleCatalog.CargoClearanceModuleCode
    };

    public static bool IsRestrictedCore(string moduleCode)
        => RestrictedCore.Contains(moduleCode)
           // Safety first: SOS, power cut and the other alert types keep being delivered.
           || moduleCode.StartsWith("ALERT_", StringComparison.OrdinalIgnoreCase);

    /// <summary>What the tenant is licensed for, before the status is applied.</summary>
    public static IReadOnlySet<string> LicensedModules(
        IEnumerable<string> planModules,
        IEnumerable<string> addOverrides,
        IEnumerable<string> removeOverrides)
    {
        var modules = new HashSet<string>(planModules, StringComparer.OrdinalIgnoreCase);
        modules.UnionWith(addOverrides);
        modules.ExceptWith(removeOverrides);
        return modules;
    }

    /// <summary>What the tenant can use right now.</summary>
    public static IReadOnlySet<string> EffectiveModules(IReadOnlySet<string> licensed, SubscriptionStatus status)
    {
        var access = SubscriptionEvaluator.AccessFor(status);
        var modules = access switch
        {
            AccessLevel.Full => new HashSet<string>(licensed, StringComparer.OrdinalIgnoreCase),
            AccessLevel.ReadOnly => new HashSet<string>(licensed.Where(IsRestrictedCore), StringComparer.OrdinalIgnoreCase),
            _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        };

        if (access != AccessLevel.None)
            modules.Add(BillingModuleCode);
        return modules;
    }

    /// <summary>
    /// Why a licensed module cannot be used right now, or null when it can.
    /// "Restricted" = cut off by the read-only stage; "Suspended" = no module access at all.
    /// </summary>
    public static string? BlockedReason(string moduleCode, SubscriptionStatus status)
        => SubscriptionEvaluator.AccessFor(status) switch
        {
            AccessLevel.Full => null,
            AccessLevel.ReadOnly => IsRestrictedCore(moduleCode) ? null : "Restricted",
            _ => string.Equals(moduleCode, BillingModuleCode, StringComparison.OrdinalIgnoreCase) ? null : "Suspended"
        };

    /// <summary>An override wins even when its value is null (= unlimited).</summary>
    public static int? Limit(int? planLimit, bool hasOverride, int? overrideValue)
        => hasOverride ? overrideValue : planLimit;

    public static bool IsOverLimit(int used, int? limit) => limit is { } max && used > max;

    public static bool WouldExceed(int used, int adding, int? limit) => limit is { } max && used + adding > max;

    /// <summary>Usage is worth a warning from 90% of the limit.</summary>
    public static bool IsNearLimit(int used, int? limit, decimal warnAt = 0.9m)
        => limit is { } max && max > 0 && used >= max * warnAt;
}
