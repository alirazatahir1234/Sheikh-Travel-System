namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// Permissions a company's administrator roles receive the moment an opt-in module is enabled for it.
/// Core modules are covered by <see cref="TenantRolePermissionTemplates"/> at provisioning time; the opt-in
/// modules listed here are deliberately kept out of the templates (the permission engine would otherwise warn
/// about non-entitled grants), so without this map a company enabled later would have no way into the module
/// until an admin edits roles by hand. Grants are idempotent. Disabling a module revokes its permissions from
/// every role of that company, so a company only ever holds the modules the platform assigned to it.
/// </summary>
public static class ModulePermissionGrants
{
    /// <summary>System roles that receive the module's permissions (per tenant, by role code).</summary>
    public static readonly string[] Roles = ["TENANT_ADMIN", "OWNER"];

    private static readonly Dictionary<string, string[]> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        [TenantModuleCatalog.TravelAgencyModuleCode] = TravelPermissions.All,
        [TenantModuleCatalog.RentalModuleCode] = RentalPermissions.All,
        [TenantModuleCatalog.CargoClearanceModuleCode] = [.. CargoClearancePermissions.All, .. CargoTransportPermissions.All],
    };

    /// <summary>Other system roles that receive only a part of a module's permissions.</summary>
    private static readonly Dictionary<string, (string Role, string[] Codes)[]> PartMap = new(StringComparer.OrdinalIgnoreCase)
    {
        [TenantModuleCatalog.CargoClearanceModuleCode] = [("DISPATCHER", CargoTransportPermissions.All)],
    };

    /// <summary>Module codes that carry a grant.</summary>
    public static IReadOnlyCollection<string> Modules => Map.Keys;

    public static IReadOnlyList<string> PermissionsFor(string moduleCode)
        => Map.TryGetValue(moduleCode, out var codes) ? codes : [];

    /// <summary>What each system role receives when the modules are enabled: administrators everything, others their part.</summary>
    public static IReadOnlyList<(string Role, IReadOnlyList<string> Codes)> GrantsFor(IEnumerable<string> moduleCodes)
    {
        var modules = moduleCodes.ToList();
        var everything = CodesFor(modules);
        if (everything.Count == 0) return [];

        return
        [
            .. Roles.Select(role => (role, everything)),
            .. modules.Where(PartMap.ContainsKey).SelectMany(m => PartMap[m]).Select(p => (p.Role, (IReadOnlyList<string>)p.Codes))
        ];
    }

    /// <summary>Distinct permission codes for every module in <paramref name="moduleCodes"/> that carries a grant.</summary>
    public static IReadOnlyList<string> CodesFor(IEnumerable<string> moduleCodes)
        => moduleCodes.SelectMany(PermissionsFor).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Modules in <paramref name="after"/> that were not in <paramref name="before"/> and carry a grant.</summary>
    public static IReadOnlyList<string> NewlyEnabled(IEnumerable<string> before, IEnumerable<string> after)
    {
        var had = before.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return after.Where(c => !had.Contains(c) && Map.ContainsKey(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Modules in <paramref name="before"/> that are not in <paramref name="after"/> and carry a grant.</summary>
    public static IReadOnlyList<string> NewlyDisabled(IEnumerable<string> before, IEnumerable<string> after)
        => NewlyEnabled(after, before);

    /// <summary>
    /// Permission codes of <paramref name="disabledModules"/> to take back, leaving out any code that a module in
    /// <paramref name="enabledModules"/> still grants.
    /// </summary>
    public static IReadOnlyList<string> CodesToRevoke(IEnumerable<string> disabledModules, IEnumerable<string> enabledModules)
    {
        var kept = CodesFor(enabledModules).ToHashSet(StringComparer.Ordinal);
        return CodesFor(disabledModules).Where(c => !kept.Contains(c)).ToList();
    }
}
