using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>
/// Plans of the products sold without GPS (TravelNexus and Cargo), and the first prices of these two
/// products as add-ons to other plans. Written once by <c>ModuleSeparationMigration</c>.
/// Every price here is a dummy one: it is flagged as such, staff see the flag, and the real price is
/// set in the plan editor.
/// </summary>
public static class ProductPlanSeed
{
    public const string TravelStarter = "TRAVEL_STARTER";
    public const string TravelPro = "TRAVEL_PRO";
    public const string CargoStarter = "CARGO_STARTER";
    public const string CargoPro = "CARGO_PRO";

    public const string DummyPriceNote = "Dummy price. Set the real one here before selling this plan.";

    /// <summary>A flat plan: one price per company, whatever the number of vehicles.</summary>
    public sealed record Entry(
        string PlanCode,
        string Name,
        string Description,
        decimal PriceMonthly,
        decimal PriceYearly,
        string[] Modules,
        SubscriptionPlanVersionSeed.Limit[] Limits);

    /// <summary>What each product costs next to another plan, per company.</summary>
    public static IReadOnlyList<AddOnPriceDto> AddOnPrices { get; } =
    [
        new(TenantModuleCatalog.TravelAgencyModuleCode, 6_000m, PriceIsPlaceholder: true),
        new(TenantModuleCatalog.CargoClearanceModuleCode, 8_000m, PriceIsPlaceholder: true)
    ];

    public static IReadOnlyList<Entry> All { get; } =
    [
        new(TravelStarter, "TravelNexus Starter", "Travel agency: customers, tickets, visa, Umrah and accounts. No GPS tracking.",
            8_000m, 80_000m, Modules(TenantModuleCatalog.TravelAgencyModuleCode), Limits(users: 3, branches: 1, storageGb: 10)),
        new(TravelPro, "TravelNexus Pro", "Travel agency for larger teams and several branches. No GPS tracking.",
            20_000m, 200_000m, Modules(TenantModuleCatalog.TravelAgencyModuleCode), Limits(users: 15, branches: 5, storageGb: 50)),
        new(CargoStarter, "Cargo Starter", "Cargo and customs clearance. No GPS tracking.",
            10_000m, 100_000m, Modules(TenantModuleCatalog.CargoClearanceModuleCode), Limits(users: 3, branches: 1, storageGb: 10)),
        new(CargoPro, "Cargo Pro", "Cargo and customs clearance for larger teams and several branches. No GPS tracking.",
            25_000m, 250_000m, Modules(TenantModuleCatalog.CargoClearanceModuleCode), Limits(users: 15, branches: 5, storageGb: 50))
    ];

    private static string[] Modules(string product) => [..TenantModuleCatalog.CoreModuleCodes, product];

    private static SubscriptionPlanVersionSeed.Limit[] Limits(int users, int branches, int storageGb) =>
    [
        new(EntitlementResolver.LimitUsers, users, true, "platform staff not counted"),
        new(EntitlementResolver.LimitDrivers, 0, true, "no fleet in this plan"),
        new(EntitlementResolver.LimitBranches, branches, true),
        new(EntitlementResolver.LimitHistoryDays, 0, false, "no GPS in this plan"),
        new(EntitlementResolver.LimitStorageGb, storageGb, false, "warn at 90%"),
        new(EntitlementResolver.LimitAiCredits, 0, true, "resets on period start")
    ];
}
