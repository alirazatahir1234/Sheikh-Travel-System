namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// "Act as": a platform operator sees the ERP as one user of a company. Read-only, 30 minutes,
/// reason required, every request recorded. Shared by the token, the API guard and the handlers.
/// </summary>
public static class Impersonation
{
    public const string SessionClaim = "imp_sid";
    public const string ActorClaim = "imp_actor_id";
    public const string StopPath = "/api/impersonation/stop";
    public const string ReadOnlyCode = "IMPERSONATION_READ_ONLY";
    public const string ReadOnlyMessage = "This is a read-only support session. Nothing can be changed.";
    public const int Minutes = 30;
    public const int MinReasonLength = 10;
    public const int MaxReasonLength = 300;

    /// <summary>
    /// What the acting token may carry: the user's own view permissions and nothing else. The same
    /// suffix rule as the platform auditor role, so PII reveal, export and manage codes drop out.
    /// </summary>
    public static IReadOnlyList<string> ReadOnlyPermissions(IEnumerable<string> permissions) =>
        permissions
            .Where(code => !string.IsNullOrWhiteSpace(code)
                           && !PlatformPermissions.IsPlatformScopePermission(code)
                           && (code.EndsWith(".View", StringComparison.OrdinalIgnoreCase)
                               || code.EndsWith(".ViewAll", StringComparison.OrdinalIgnoreCase)
                               || code.EndsWith(".ViewPerformance", StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>A user who can reach other companies is platform staff and cannot be acted as.</summary>
    public static bool IsPlatformStaff(IEnumerable<string> permissions) =>
        permissions.Any(code =>
            string.Equals(code, PlatformPermissions.TenantsManage, StringComparison.OrdinalIgnoreCase)
            || string.Equals(code, PlatformPermissions.TenantsDataRead, StringComparison.OrdinalIgnoreCase)
            || string.Equals(code, PlatformPermissions.TenantsImpersonate, StringComparison.OrdinalIgnoreCase));

    /// <summary>Why an acting request is refused, or null when it may run.</summary>
    public static string? Refuse(string method, string path, int tokenTenantId, int? headerTenantId)
    {
        if (headerTenantId is { } other && other != tokenTenantId)
            return "A support session cannot switch company.";

        // Live channels push data and accept calls; they are not part of a read-only view.
        if (path.StartsWith("/hubs", StringComparison.OrdinalIgnoreCase))
            return "Live updates are off during a support session.";

        if (string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase)
            || string.Equals(method, "HEAD", StringComparison.OrdinalIgnoreCase)
            || string.Equals(method, "OPTIONS", StringComparison.OrdinalIgnoreCase))
            return null;

        if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase)
            && string.Equals(path.TrimEnd('/'), StopPath, StringComparison.OrdinalIgnoreCase))
            return null;

        return ReadOnlyMessage;
    }
}
