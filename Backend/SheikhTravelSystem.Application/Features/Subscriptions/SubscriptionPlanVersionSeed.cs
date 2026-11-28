using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// First plan versions, written once by the data migration. Version 1 of each plan is the
/// pre-redesign USD list price, kept archived so history stays readable. Version 2 is the
/// published PKR plan from the design's plan catalog page; its prices, minimums and limits
/// are the design's placeholders and are meant to be changed in the Plan editor.
/// </summary>
public static class SubscriptionPlanVersionSeed
{
    public const string StatusDraft = "Draft";
    public const string StatusPublished = "Published";
    public const string StatusArchived = "Archived";

    public const string PricingPerUnit = "PerUnit";
    public const string PricingFlat = "Flat";

    public sealed record Limit(string Key, int? Value, bool IsHard, string? Note = null);

    public sealed record Entry(
        string PlanCode,
        int Version,
        string Status,
        string CurrencyCode,
        decimal UnitPriceMonthly,
        decimal QuarterlyDiscountPct,
        decimal YearlyDiscountPct,
        bool OfferQuarterly,
        int MinUnits,
        LifecycleRules Rules,
        string[] Modules,
        string[] AddOnModules,
        Limit[] Limits,
        string ChangeNotes);

    private static readonly string[] Core = ["DASHBOARD", "ACCESS", "GPS", "FLEET"];

    private static readonly string[] BasicAlerts =
    [
        AlertModuleCatalog.AlertsModuleCode, "ALERT_SOS", "ALERT_POWER_CUT", "ALERT_OFFLINE", "ALERT_ONLINE",
        "ALERT_IGNITION_ON", "ALERT_IGNITION_OFF", "ALERT_LOW_BATTERY"
    ];

    private static readonly string[] PremiumAlerts =
        ["ALERT_GPS_LOST", "ALERT_GPS_UNRELIABLE", "ALERT_LOW_FUEL", "ALERT_FUEL_STATION_STOP"];

    private static readonly string[] StarterModules = [..Core, ..BasicAlerts];

    private static readonly string[] ProModules =
    [
        ..StarterModules, ..PremiumAlerts,
        TenantModuleCatalog.RentalModuleCode, TenantModuleCatalog.TravelRoutesModuleCode,
        TenantModuleCatalog.BookingsModuleCode, "CRM", "ANALYTICS"
    ];

    private static readonly string[] ProAddOns =
        ["ALERT_FUEL_FRAUD", "FINANCE", TenantModuleCatalog.AiAssistantModuleCode, TenantModuleCatalog.TravelAgencyModuleCode];

    private static readonly string[] EnterpriseModules =
        [..ProModules, "ALERT_FUEL_FRAUD", "FINANCE", TenantModuleCatalog.AiAssistantModuleCode];

    private static readonly string[] EnterpriseAddOns = [TenantModuleCatalog.TravelAgencyModuleCode];

    private static LifecycleRules Rules(int trialDays) => LifecycleRules.Default with { TrialDays = trialDays };

    private static Limit[] Limits(int? users, int? drivers, int? branches, int historyDays, int? storageGb, int? aiCredits) =>
    [
        new(EntitlementResolver.LimitUsers, users, true, "platform staff not counted"),
        new(EntitlementResolver.LimitDrivers, drivers, true, "driver app logins"),
        new(EntitlementResolver.LimitBranches, branches, true),
        new(EntitlementResolver.LimitHistoryDays, historyDays, false, "older data hidden, not deleted"),
        new(EntitlementResolver.LimitStorageGb, storageGb, false, "warn at 90%"),
        new(EntitlementResolver.LimitAiCredits, aiCredits, true, "resets on period start"),
    ];

    private static Entry LegacyUsd(string planCode, decimal usdPerVehicle)
    {
        var plan = SubscriptionPlanCatalog.Resolve(planCode);
        return new Entry(
            planCode, 1, StatusArchived, SubscriptionPlanPricing.CurrencyUsd, usdPerVehicle,
            QuarterlyDiscountPct: 0m, YearlyDiscountPct: SubscriptionPlanPricing.AnnualDiscountPercent,
            OfferQuarterly: false, MinUnits: 1, Rules: Rules(trialDays: 14),
            Modules: plan.DefaultModuleCodes, AddOnModules: [],
            Limits: Limits(plan.MaxUsers, plan.MaxDrivers, plan.MaxBranches, 365, plan.StorageQuotaGb, plan.AICredits),
            ChangeNotes: "Legacy USD pricing — kept so history stays readable. Not assignable.");
    }

    public static IReadOnlyList<Entry> All { get; } =
    [
        LegacyUsd("STARTER", SubscriptionPlanPricing.StarterMonthlyPerVehicleUsd),
        LegacyUsd("PRO", SubscriptionPlanPricing.ProMonthlyPerVehicleUsd),
        LegacyUsd("ENTERPRISE", SubscriptionPlanPricing.EnterpriseMonthlyPerVehicleUsd),

        new("STARTER", 2, StatusPublished, SubscriptionPlanPricing.CurrencyPkr, 1_500m, 5m, 15m, true,
            MinUnits: 5, Rules: Rules(trialDays: 14), Modules: StarterModules, AddOnModules: [],
            Limits: Limits(users: 5, drivers: 10, branches: 1, historyDays: 90, storageGb: 50, aiCredits: 0),
            ChangeNotes: "First PKR version (design catalog)."),

        new("PRO", 2, StatusPublished, SubscriptionPlanPricing.CurrencyPkr, 2_500m, 5m, 15m, true,
            MinUnits: 10, Rules: Rules(trialDays: 14), Modules: ProModules, AddOnModules: ProAddOns,
            Limits: Limits(users: 25, drivers: 100, branches: 5, historyDays: 365, storageGb: 50, aiCredits: 500),
            ChangeNotes: "First PKR version (design catalog)."),

        new("ENTERPRISE", 2, StatusPublished, SubscriptionPlanPricing.CurrencyPkr, 5_500m, 5m, 15m, true,
            MinUnits: 30, Rules: Rules(trialDays: 0), Modules: EnterpriseModules, AddOnModules: EnterpriseAddOns,
            Limits: Limits(users: null, drivers: null, branches: null, historyDays: 730, storageGb: null, aiCredits: 2_000),
            ChangeNotes: "First PKR version (design catalog)."),
    ];

    /// <summary>The version a tenant billed in <paramref name="currencyCode"/> is placed on by the migration.</summary>
    public static Entry ForMigration(string? planCodeOrName, string? currencyCode)
    {
        var planCode = SubscriptionPlanCatalog.ToSubscriptionCode(planCodeOrName);
        var usePkr = SubscriptionPlanPricing.IsPkr(currencyCode);
        return All.First(e => e.PlanCode == planCode && e.Version == (usePkr ? 2 : 1));
    }
}
