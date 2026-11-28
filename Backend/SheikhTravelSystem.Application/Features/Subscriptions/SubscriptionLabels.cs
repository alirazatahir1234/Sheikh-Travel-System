using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// Display names for codes. The UI shows names; codes such as ALERT_SOS appear only in tooltips
/// and logs.
/// </summary>
public static class SubscriptionLabels
{
    private static readonly Dictionary<string, ModuleRegistrySeed.Entry> ModulesByCode =
        ModuleRegistrySeed.All
            .GroupBy(e => e.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    public static string Module(string code)
    {
        if (string.Equals(code, EntitlementResolver.BillingModuleCode, StringComparison.OrdinalIgnoreCase)) return "Billing";
        return ModulesByCode.TryGetValue(code, out var entry) ? entry.DisplayName : code;
    }

    /// <summary>The group a module is listed under on the Entitlements page and in the plan matrix.</summary>
    public static string ModuleGroup(string code)
    {
        if (string.Equals(code, EntitlementResolver.BillingModuleCode, StringComparison.OrdinalIgnoreCase)) return "Core";
        if (!ModulesByCode.TryGetValue(code, out var entry)) return "Platform";
        if (code.Equals("DASHBOARD", StringComparison.OrdinalIgnoreCase)
            || code.Equals("ACCESS", StringComparison.OrdinalIgnoreCase)
            || code.Equals("GPS", StringComparison.OrdinalIgnoreCase))
            return "Core";
        return entry.Category switch
        {
            "Fleet" => "Fleet",
            "Alerts" => "Alerts",
            "Travel" => "Travel",
            "CRM" or "Analytics" => "Business",
            "Finance" => "Finance",
            _ => "Platform"
        };
    }

    public static bool IsComingSoon(string code)
        => ModulesByCode.TryGetValue(code, out var entry)
           && string.Equals(entry.Status, "ComingSoon", StringComparison.OrdinalIgnoreCase);

    public static int ModuleSortOrder(string code)
        => ModulesByCode.TryGetValue(code, out var entry) ? entry.SortOrder : int.MaxValue;

    /// <summary>Module codes a plan or an override may carry: the ones a company can have switched on.</summary>
    public static IReadOnlyList<string> AssignableModules { get; } =
        TenantModuleCatalog.All.Select(m => m.Code).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public static bool IsAlertFeature(string code)
        => code.StartsWith("ALERT_", StringComparison.OrdinalIgnoreCase);

    public static string Limit(string key) => key.ToUpperInvariant() switch
    {
        EntitlementResolver.LimitUsers => "Users",
        EntitlementResolver.LimitDrivers => "Drivers",
        EntitlementResolver.LimitVehicles => "Vehicles",
        EntitlementResolver.LimitGpsDevices => "GPS devices",
        EntitlementResolver.LimitBranches => "Branches",
        EntitlementResolver.LimitHistoryDays => "History visible (days)",
        EntitlementResolver.LimitStorageGb => "Storage (GB)",
        EntitlementResolver.LimitAiCredits => "AI credits / month",
        _ => key
    };

    public static string Rule(string key) => key.ToUpperInvariant() switch
    {
        LifecycleRules.KeyTrialDays => "Trial days",
        LifecycleRules.KeyInvoiceLeadDays => "Invoice lead days",
        LifecycleRules.KeyPaymentTermsDays => "Payment terms (days)",
        LifecycleRules.KeyGraceDays => "Grace days",
        LifecycleRules.KeyRestrictDays => "Restricted days",
        LifecycleRules.KeySuspendedIngestDays => "GPS intake when suspended (days)",
        LifecycleRules.KeyRetentionDays => "Retention (days)",
        _ => key
    };

    public static string Override(string kind, string key) => kind switch
    {
        OverrideRecord.KindAddModule => $"+ {Module(key)}",
        OverrideRecord.KindRemoveModule => $"− {Module(key)}",
        OverrideRecord.KindLimit => Limit(key),
        OverrideRecord.KindRule => Rule(key),
        _ => key
    };
}
