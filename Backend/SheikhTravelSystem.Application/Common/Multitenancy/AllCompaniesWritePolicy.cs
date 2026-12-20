namespace SheikhTravelSystem.Application.Common.Multitenancy;

/// <summary>
/// "All companies" in the ERP header is read-only (SG-06). The ERP marks those requests with
/// <c>X-Tenant-Scope: all</c> and sends no <c>X-Tenant-Id</c>, so without this policy a write would
/// silently land in the platform operator's own (JWT) company. A write in that scope is refused
/// unless its path is not company data (sign-in, the operator's own inbox, platform catalogue),
/// or its endpoint opts in because it names its company in the route or creates one
/// (<c>AllowInAllCompaniesScopeAttribute</c> on the Companies-screen writes under <c>/api/tenants</c>).
/// </summary>
/// <remarks>
/// This is a safety net for the ERP's own mode, not an authorization boundary: a caller that
/// leaves the header off is still limited to tenants it may act for by <see cref="TenantResolutionPolicy"/>.
/// </remarks>
public static class AllCompaniesWritePolicy
{
    public const string ScopeHeader = "X-Tenant-Scope";
    public const string AllScopeValue = "all";
    public const string ErrorCode = "company_required";
    public const string ErrorMessage =
        "Pick a company before making changes. All companies is read-only.";

    /// <summary>Writes that are not company data and stay allowed while "All companies" is selected.</summary>
    private static readonly string[] AllowedWritePrefixes =
    [
        "/api/auth/",
        "/api/me",
        "/api/notifications",      // the operator's own inbox (mark read, preferences)
        "/api/ai/",                // questions are POSTs; confirmed AI writes are refused in AiController
        "/api/admin/",             // explicit cross-tenant platform endpoints
        "/api/public/",
        "/api/lookup/",
        // Platform catalogue and billing — not one company's data.
        "/api/platform/tenants",
        "/api/platform/plans",
        "/api/platform/modules",
        "/api/platform/features",
        "/api/platform/menus",
        "/api/platform/permissions",
        "/api/platform/permission-coverage",
        "/api/platform/role-templates",
        "/api/platform/license",
        "/api/platform/subscriptions",
        "/api/platform/subscription-billing",
        "/api/platform/security",
        "/api/platform/audit",
        "/api/platform/gps-control",
        "/api/platform/gps/alerts",
    ];

    public static bool IsAllScope(string? headerValue) =>
        string.Equals(headerValue?.Trim(), AllScopeValue, StringComparison.OrdinalIgnoreCase);

    public static bool IsSafeMethod(string method) =>
        HttpMethodsEqual(method, "GET") || HttpMethodsEqual(method, "HEAD") || HttpMethodsEqual(method, "OPTIONS");

    /// <summary>
    /// True when the request must be refused: a platform operator in "All companies" scope,
    /// no concrete company header, a write method, a path that is company data, and an endpoint
    /// that has not opted in.
    /// </summary>
    /// <param name="endpointAllowsAllScope">
    /// The matched endpoint names its company in the route or creates one, so it never writes to the
    /// ambient company (<c>AllowInAllCompaniesScopeAttribute</c>).
    /// </param>
    public static bool ShouldRejectWrite(
        bool canSwitchTenant,
        string? scopeHeader,
        int? headerTenantId,
        string method,
        string? path,
        bool endpointAllowsAllScope = false)
    {
        if (!canSwitchTenant || !IsAllScope(scopeHeader)) return false;
        if (headerTenantId.HasValue) return false; // a concrete company wins
        if (IsSafeMethod(method)) return false;
        if (endpointAllowsAllScope) return false;
        return !IsAllowedPath(path);
    }

    private static bool IsAllowedPath(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        foreach (var prefix in AllowedWritePrefixes)
        {
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                // "/api/me" must not also allow "/api/media…"; prefixes ending in '/' are already exact.
                if (prefix.EndsWith('/') || path.Length == prefix.Length || path[prefix.Length] == '/')
                    return true;
            }
        }
        return false;
    }

    private static bool HttpMethodsEqual(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
