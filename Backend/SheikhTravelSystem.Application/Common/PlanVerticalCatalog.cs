namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// Business verticals a subscription plan can belong to. A vertical decides which product modules
/// a fresh plan ships with by default, which are offered as add-ons, and (for Enterprise) which
/// other verticals compose into it. Shared/Platform modules (<see cref="ModuleBand.Shared"/> and
/// <see cref="ModuleBand.Platform"/>) are not owned by a vertical.
/// </summary>
/// <remarks>
/// Pure, read-only catalog; safe to call from any layer. New verticals land here as a single edit —
/// the New Plan modal, Plan Editor, migration backfill and the <c>GET /api/platform/subscriptions/verticals</c>
/// endpoint all pick them up with no further code changes.
/// </remarks>
public static class PlanVerticalCatalog
{
    public const string FleetTrackingCode = "FLEET_TRACKING";
    public const string VehicleRentalCode = "RENTAL";
    public const string TravelVisaCode = "TRAVEL_VISA";
    public const string CargoLogisticsCode = "CARGO";
    public const string EnterpriseCode = "ENTERPRISE";

    public sealed record Entry(
        string Code,
        string DisplayName,
        string Description,
        int SortOrder,
        bool Visible,
        /// <summary>Modules ticked on a fresh plan draft for this vertical.</summary>
        string[] IncludedModuleCodes,
        /// <summary>Modules offered as paid add-ons on this vertical's plans (not ticked by default).</summary>
        string[] AddOnModuleCodes,
        /// <summary>Modules the vertical must ship: untickable on a plan of this vertical (entitlement enforcement).</summary>
        string[] RequiredModuleCodes,
        /// <summary>Enterprise only: the verticals that compose into it. Empty for single-vertical plans.</summary>
        string[] IncludedVerticals);

    private static readonly string[] BasicAlerts =
    [
        AlertModuleCatalog.AlertsModuleCode, "ALERT_SOS", "ALERT_POWER_CUT", "ALERT_OFFLINE", "ALERT_ONLINE",
        "ALERT_IGNITION_ON", "ALERT_IGNITION_OFF", "ALERT_LOW_BATTERY"
    ];

    private static readonly string[] FleetTrackingIncluded =
        ["DASHBOARD", "ACCESS", "GPS", "FLEET", ..BasicAlerts];

    private static readonly string[] FleetTrackingAddOns =
        ["ANALYTICS", "FINANCE", "CRM", TenantModuleCatalog.AiAssistantModuleCode];

    // GPS is required for Fleet Tracking plans (that's the product), nothing else.
    private static readonly string[] FleetTrackingRequired = ["GPS"];

    // Vehicle Rental — the Rental workflow is the product. GPS is an optional add-on (fleet operators
    // who happen to also rent vehicles can turn it on).
    private static readonly string[] VehicleRentalIncluded =
        ["DASHBOARD", "ACCESS", "FLEET", "RENTAL", "CRM"];

    private static readonly string[] VehicleRentalAddOns =
        ["GPS", ..BasicAlerts, "FINANCE", "ANALYTICS", TenantModuleCatalog.AiAssistantModuleCode];

    private static readonly string[] VehicleRentalRequired = ["RENTAL"];

    // Travel & Visa — TravelNexus owns visa cases, packages, ticketing. GPS is not offered here.
    private static readonly string[] TravelVisaIncluded =
        ["DASHBOARD", "ACCESS", TenantModuleCatalog.TravelAgencyModuleCode, "CRM"];

    private static readonly string[] TravelVisaAddOns =
        ["FINANCE", "ANALYTICS", TenantModuleCatalog.AiAssistantModuleCode];

    private static readonly string[] TravelVisaRequired = [TenantModuleCatalog.TravelAgencyModuleCode];

    // Cargo & Logistics — CargoClear owns shipments, consignments, warehouses, deliveries. GPS optional.
    private static readonly string[] CargoIncluded =
        ["DASHBOARD", "ACCESS", TenantModuleCatalog.CargoClearanceModuleCode, "CRM", "FINANCE"];

    private static readonly string[] CargoAddOns =
        ["GPS", ..BasicAlerts, "FLEET", "ANALYTICS", TenantModuleCatalog.AiAssistantModuleCode];

    private static readonly string[] CargoRequired = [TenantModuleCatalog.CargoClearanceModuleCode];

    // Enterprise composes the four verticals. The Plan Editor lets the Super Admin pick which ones.
    private static readonly string[] EnterpriseIncluded =
    [
        "DASHBOARD", "ACCESS", "GPS", "FLEET", "RENTAL",
        TenantModuleCatalog.TravelAgencyModuleCode, TenantModuleCatalog.CargoClearanceModuleCode,
        "CRM", "FINANCE", "ANALYTICS", ..BasicAlerts
    ];

    private static readonly string[] EnterpriseAddOns =
        [TenantModuleCatalog.AiAssistantModuleCode];

    private static readonly string[] EnterpriseRequired = [];

    public static readonly Entry[] All =
    [
        new(
            Code: FleetTrackingCode,
            DisplayName: "Fleet Tracking",
            Description: "Live GPS, geofencing, alerts and route history for a fleet of vehicles.",
            SortOrder: 10,
            Visible: true,
            IncludedModuleCodes: FleetTrackingIncluded,
            AddOnModuleCodes: FleetTrackingAddOns,
            RequiredModuleCodes: FleetTrackingRequired,
            IncludedVerticals: []),
        new(
            Code: VehicleRentalCode,
            DisplayName: "Vehicle Rental",
            Description: "Rental bookings, rates, availability, customers and agreements. GPS optional.",
            SortOrder: 20,
            Visible: true,
            IncludedModuleCodes: VehicleRentalIncluded,
            AddOnModuleCodes: VehicleRentalAddOns,
            RequiredModuleCodes: VehicleRentalRequired,
            IncludedVerticals: []),
        new(
            Code: TravelVisaCode,
            DisplayName: "Travel & Visa",
            Description: "Travel bookings, visa cases, documents, packages and ticketing (TravelNexus).",
            SortOrder: 30,
            Visible: true,
            IncludedModuleCodes: TravelVisaIncluded,
            AddOnModuleCodes: TravelVisaAddOns,
            RequiredModuleCodes: TravelVisaRequired,
            IncludedVerticals: []),
        new(
            Code: CargoLogisticsCode,
            DisplayName: "Cargo & Logistics",
            Description: "Shipments, consignments, warehouses, deliveries and clearance (CargoClear).",
            SortOrder: 40,
            Visible: true,
            IncludedModuleCodes: CargoIncluded,
            AddOnModuleCodes: CargoAddOns,
            RequiredModuleCodes: CargoRequired,
            IncludedVerticals: []),
        new(
            Code: EnterpriseCode,
            DisplayName: "Enterprise ERP",
            Description: "Composable suite — pick the verticals this company needs.",
            SortOrder: 50,
            Visible: true,
            IncludedModuleCodes: EnterpriseIncluded,
            AddOnModuleCodes: EnterpriseAddOns,
            RequiredModuleCodes: EnterpriseRequired,
            IncludedVerticals: [FleetTrackingCode, VehicleRentalCode, TravelVisaCode, CargoLogisticsCode])
    ];

    public static bool IsKnownVertical(string? code)
        => !string.IsNullOrWhiteSpace(code)
           && All.Any(v => string.Equals(v.Code, code, System.StringComparison.OrdinalIgnoreCase));

    public static Entry? TryResolve(string? code)
        => string.IsNullOrWhiteSpace(code)
            ? null
            : All.FirstOrDefault(v => string.Equals(v.Code, code, System.StringComparison.OrdinalIgnoreCase));

    /// <summary>Platform / Shared / VerticalOwned band of a module.</summary>
    public enum ModuleBand { Platform, Shared, VerticalOwned }

    /// <summary>Module ownership — mirrors `classifyModule` in the ERP's plan-vertical-catalog.ts.</summary>
    private static readonly Dictionary<string, (ModuleBand Band, string? OwningVertical)> ModuleBandMap =
        new(System.StringComparer.OrdinalIgnoreCase)
        {
            // Platform shell — always on, never owned by a vertical.
            { "DASHBOARD", (ModuleBand.Platform, null) },
            { "ACCESS",    (ModuleBand.Platform, null) },

            // Shared ERP — reusable across verticals.
            { "CRM",       (ModuleBand.Shared, null) },
            { "FINANCE",   (ModuleBand.Shared, null) },
            { "HR",        (ModuleBand.Shared, null) },
            { "ANALYTICS", (ModuleBand.Shared, null) },
            { TenantModuleCatalog.AiAssistantModuleCode, (ModuleBand.Shared, null) },

            // Fleet Tracking.
            { "GPS",    (ModuleBand.VerticalOwned, FleetTrackingCode) },
            { "FLEET",  (ModuleBand.VerticalOwned, FleetTrackingCode) },
            { AlertModuleCatalog.AlertsModuleCode, (ModuleBand.VerticalOwned, FleetTrackingCode) },

            // Vehicle Rental.
            { "RENTAL", (ModuleBand.VerticalOwned, VehicleRentalCode) },

            // Travel & Visa.
            { "TRAVEL_AGENCY", (ModuleBand.VerticalOwned, TravelVisaCode) },
            { "TRAVEL",        (ModuleBand.VerticalOwned, TravelVisaCode) },
            { "BOOKINGS",      (ModuleBand.VerticalOwned, TravelVisaCode) },

            // Cargo & Logistics.
            { "CARGO_CLEARANCE", (ModuleBand.VerticalOwned, CargoLogisticsCode) }
        };

    /// <summary>
    /// Band + owning vertical of a module. A code not in the map is treated as Shared with no
    /// owner (permissive by default — unknown modules do not block publish). Every <c>ALERT_*</c>
    /// code is a Fleet Tracking child.
    /// </summary>
    public static (ModuleBand Band, string? OwningVertical) ClassifyModule(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return (ModuleBand.Shared, null);
        var key = code.Trim().ToUpperInvariant();
        if (ModuleBandMap.TryGetValue(key, out var hit)) return hit;
        if (key.StartsWith("ALERT_", System.StringComparison.Ordinal))
            return (ModuleBand.VerticalOwned, FleetTrackingCode);
        return (ModuleBand.Shared, null);
    }

    /// <summary>
    /// Legacy <c>PlanGroup</c> strings seeded before the vertical redesign. Maps the free-text
    /// labels back to the new vertical codes so the forbidden-module validator can run against
    /// existing drafts without a schema migration.
    /// </summary>
    private static readonly Dictionary<string, string> LegacyPlanGroupAliases =
        new(System.StringComparer.OrdinalIgnoreCase)
        {
            { "Standard", FleetTrackingCode },
            { "Rental", VehicleRentalCode },
            { "Fleet", FleetTrackingCode },
            { "Travel", TravelVisaCode },
            { "Enterprise", EnterpriseCode }
        };

    /// <summary>Resolves a vertical from either a vertical code or a legacy <c>PlanGroup</c> label.</summary>
    public static Entry? ResolveByCodeOrLegacyGroup(string? codeOrGroup)
    {
        if (string.IsNullOrWhiteSpace(codeOrGroup)) return null;
        var direct = TryResolve(codeOrGroup);
        if (direct is not null) return direct;
        return LegacyPlanGroupAliases.TryGetValue(codeOrGroup.Trim(), out var mapped)
            ? TryResolve(mapped)
            : null;
    }

    /// <summary>
    /// Modules required for a plan of <paramref name="verticalCode"/>, honouring the Enterprise
    /// composition (union of every included vertical's <c>RequiredModuleCodes</c>). An unknown
    /// vertical returns an empty set so callers can opt into legacy behaviour.
    /// </summary>
    public static IReadOnlyList<string> RequiredModulesFor(string? verticalCode, IEnumerable<string>? includedVerticals = null)
    {
        var entry = TryResolve(verticalCode);
        if (entry is null) return [];
        if (!string.Equals(entry.Code, EnterpriseCode, System.StringComparison.OrdinalIgnoreCase))
            return entry.RequiredModuleCodes;

        var included = includedVerticals?.ToArray() ?? entry.IncludedVerticals;
        return included
            .Select(TryResolve)
            .Where(v => v is not null)
            .SelectMany(v => v!.RequiredModuleCodes)
            .Distinct(System.StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
