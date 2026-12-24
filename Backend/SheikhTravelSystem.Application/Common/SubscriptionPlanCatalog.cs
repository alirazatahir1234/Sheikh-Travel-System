using System.Text.Json;

namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// Stage 4 Subscription plan catalog seed (migration + API fallback).
/// Aligns with ERP PLAN_DEFINITIONS (Starter / Pro / Enterprise).
/// <see cref="Entry.MaxGpsDevices"/> is the default licensed vehicle/GPS seat count (billed per vehicle — see
/// <see cref="SubscriptionPlanPricing"/>); admins raise it per company.
/// </summary>
public static class SubscriptionPlanCatalog
{
    public sealed record Entry(
        string SubscriptionCode,
        string DisplayName,
        string Description,
        string PlanType,
        string Status,
        int SortOrder,
        int? DurationMonths,
        bool IsDefault,
        bool Visible,
        string? DocumentationUrl,
        string[] DefaultModuleCodes,
        int? MaxUsers,
        int? MaxVehicles,
        int? MaxDrivers,
        int? MaxBranches,
        int? MaxGpsDevices,
        int? StorageQuotaGb,
        int? AICredits,
        bool GPSEnabled);

    public static IReadOnlyList<Entry> All { get; } =
    [
        new(
            SubscriptionCode: "STARTER",
            DisplayName: "Starter",
            Description: "Starter (Track) — live GPS & theft protection, USD 6 / vehicle / month",
            PlanType: "Standard",
            Status: "Active",
            SortOrder: 10,
            DurationMonths: 1,
            IsDefault: false,
            Visible: true,
            DocumentationUrl: null,
            DefaultModuleCodes: ["DASHBOARD", "FLEET", "GPS", ..AlertModuleCatalog.DefaultModuleCodes, "ACCESS"],
            MaxUsers: 3,
            MaxVehicles: 10,
            MaxDrivers: 10,
            MaxBranches: 1,
            MaxGpsDevices: 1,
            StorageQuotaGb: 50,
            AICredits: 1000,
            GPSEnabled: true),
        new(
            SubscriptionCode: "PRO",
            DisplayName: "Pro",
            Description: "Pro (Optimize) — USD 12 / vehicle / month + USD 25 platform fee (waived annually)",
            PlanType: "Standard",
            Status: "Active",
            SortOrder: 20,
            DurationMonths: 1,
            IsDefault: false,
            Visible: true,
            DocumentationUrl: null,
            DefaultModuleCodes: ["DASHBOARD", "FLEET", "GPS", ..AlertModuleCatalog.DefaultModuleCodes, "RENTAL", "CRM", "FINANCE", "ANALYTICS", "ACCESS"],
            MaxUsers: 10,
            MaxVehicles: 50,
            MaxDrivers: 50,
            MaxBranches: 5,
            MaxGpsDevices: 1,
            StorageQuotaGb: 250,
            AICredits: 10000,
            GPSEnabled: true),
        new(
            SubscriptionCode: "ENTERPRISE",
            DisplayName: "Enterprise",
            Description: "Enterprise (ERP) — USD 20 / vehicle / month, full RBAC & ERP modules",
            PlanType: "Enterprise",
            Status: "Active",
            SortOrder: 30,
            DurationMonths: 1,
            IsDefault: true,
            Visible: true,
            DocumentationUrl: null,
            DefaultModuleCodes:
            [
                "DASHBOARD", "FLEET", "GPS", ..AlertModuleCatalog.DefaultModuleCodes,
                "RENTAL", "TRAVEL", "CRM", "FINANCE", "ANALYTICS", "ACCESS"
            ],
            MaxUsers: null,
            MaxVehicles: null,
            MaxDrivers: null,
            MaxBranches: null,
            MaxGpsDevices: 1,
            StorageQuotaGb: null,
            AICredits: null,
            GPSEnabled: true),
    ];

    public static Entry Default => All.First(e => e.IsDefault);

    public static Entry Resolve(string? planNameOrCode)
    {
        if (string.IsNullOrWhiteSpace(planNameOrCode))
            return Default;

        var key = planNameOrCode.Trim();
        return All.FirstOrDefault(e =>
                   string.Equals(e.SubscriptionCode, key, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(e.DisplayName, key, StringComparison.OrdinalIgnoreCase))
               ?? Default;
    }

    public static string ToSubscriptionCode(string? planNameOrCode)
        => Resolve(planNameOrCode).SubscriptionCode;

    /// <summary>
    /// The code to look a chosen plan up by: a catalog plan by its code or name, anything else as given.
    /// Unlike <see cref="Resolve"/>, a plan made in the plan editor (or TravelNexus / Cargo) does not turn into the default plan.
    /// </summary>
    public static string CodeOrAsGiven(string planNameOrCode)
    {
        var key = planNameOrCode.Trim();
        return All.FirstOrDefault(e =>
                   string.Equals(e.SubscriptionCode, key, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(e.DisplayName, key, StringComparison.OrdinalIgnoreCase))?.SubscriptionCode
               ?? key.ToUpperInvariant();
    }

    public static IReadOnlyList<string> LicensedModuleCodes(string? planNameOrCode)
        => Resolve(planNameOrCode).DefaultModuleCodes;

    public static string SerializeModuleCodes(IEnumerable<string> codes)
        => JsonSerializer.Serialize(codes.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());

    public static IReadOnlyList<string> ParseModuleCodes(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }
}
