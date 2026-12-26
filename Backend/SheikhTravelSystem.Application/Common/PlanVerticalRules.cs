namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// Keeps a plan inside its business vertical. The vertical is the plan's <c>PlanGroup</c> when that is a
/// vertical code, which is what the New plan dialog saves. Every other group ("Standard" on the seeded
/// plans, or free text) has no vertical and no rules: those plans mix products on purpose.
/// </summary>
public static class PlanVerticalRules
{
    /// <summary>The vertical that sells a module; null for the foundation and for modules any plan may have.</summary>
    private static readonly Dictionary<string, string> Owners = new(StringComparer.OrdinalIgnoreCase)
    {
        [TenantModuleCatalog.GpsModuleCode] = PlanVerticalCatalog.FleetTrackingCode,
        [TenantModuleCatalog.FleetModuleCode] = PlanVerticalCatalog.FleetTrackingCode,
        [AlertModuleCatalog.AlertsModuleCode] = PlanVerticalCatalog.FleetTrackingCode,
        [TenantModuleCatalog.RentalModuleCode] = PlanVerticalCatalog.VehicleRentalCode,
        [TenantModuleCatalog.TravelAgencyModuleCode] = PlanVerticalCatalog.TravelVisaCode,
        [TenantModuleCatalog.TravelRoutesModuleCode] = PlanVerticalCatalog.TravelVisaCode,
        [TenantModuleCatalog.BookingsModuleCode] = PlanVerticalCatalog.TravelVisaCode,
        [TenantModuleCatalog.CargoClearanceModuleCode] = PlanVerticalCatalog.CargoLogisticsCode
    };

    /// <summary>
    /// Null when the included modules fit the plan's vertical, otherwise what to fix. Paid add-ons are not
    /// checked: every product can be sold as an add-on to every plan. Enterprise takes any module.
    /// </summary>
    public static string? Problem(string? planGroup, IReadOnlyCollection<string> includedModules)
    {
        if (SingleVertical(planGroup) is not { } vertical) return null;

        var missing = vertical.RequiredModuleCodes.Except(includedModules, StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count > 0)
            return $"A {vertical.DisplayName} plan must include {string.Join(", ", missing)}.";

        var foreign = includedModules
            .Where(m => OwnerOf(m) is { } owner && owner != vertical.Code
                        && !vertical.IncludedModuleCodes.Contains(m, StringComparer.OrdinalIgnoreCase)
                        && !vertical.AddOnModuleCodes.Contains(m, StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return foreign.Count == 0
            ? null
            : $"A {vertical.DisplayName} plan cannot include {string.Join(", ", foreign)}. Offer it as an add-on, or change the plan group.";
    }

    /// <summary>
    /// Modules a company on this plan cannot have switched off. Empty for Enterprise, because the plan does
    /// not store which verticals it was composed of.
    /// </summary>
    public static IReadOnlyList<string> RequiredFor(string? planGroup) => SingleVertical(planGroup)?.RequiredModuleCodes ?? [];

    private static PlanVerticalCatalog.Entry? SingleVertical(string? planGroup)
        => PlanVerticalCatalog.TryResolve(planGroup?.Trim()) is { } v && v.Code != PlanVerticalCatalog.EnterpriseCode ? v : null;

    private static string? OwnerOf(string moduleCode)
        => Owners.TryGetValue(moduleCode, out var owner) ? owner
            : moduleCode.StartsWith("ALERT_", StringComparison.OrdinalIgnoreCase) ? PlanVerticalCatalog.FleetTrackingCode
            : null;
}
