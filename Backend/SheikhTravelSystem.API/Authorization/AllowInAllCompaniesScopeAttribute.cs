namespace SheikhTravelSystem.API.Authorization;

/// <summary>
/// Opt-in: this staff write may run while the ERP header shows "All companies"
/// (<c>X-Tenant-Scope: all</c>), because it names its company in the route or creates one.
/// It must never go on a write that uses the ambient (header/JWT) company, on a GET,
/// or on a controller class. Guarded by <c>AllCompaniesScopeEndpointTests</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class AllowInAllCompaniesScopeAttribute : Attribute;
