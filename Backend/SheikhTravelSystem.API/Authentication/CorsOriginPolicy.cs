namespace SheikhTravelSystem.API.Authentication;

/// <summary>
/// Browser origins allowed to call the API with credentials.
/// Localhost is a development convenience only: in production any page served from a
/// developer machine (or a malicious local app) must not get credentialed CORS access.
/// </summary>
public static class CorsOriginPolicy
{
    private static readonly HashSet<string> ExactOrigins = new(StringComparer.OrdinalIgnoreCase)
    {
        "https://sheikhgo.com",
        "https://www.sheikhgo.com",
        "https://sheikh-customer-portal.vercel.app",
        "https://sheikh-travel-control-center.vercel.app",
        "https://sheikhgo-erp.vercel.app",
        "https://sheikh-travel-customer-hub.vercel.app",
    };

    private static readonly string[] VercelPreviewNames =
    [
        "sheikhgo",
        "sheikh-travel-system",
        "sheikh-customer-portal",
        "sheikh-travel-control-center",
        "sheikhgo-erp",
        "sheikh-travel-customer-hub",
    ];

    public static bool IsAllowed(string? origin, bool allowLocalhost)
    {
        if (string.IsNullOrWhiteSpace(origin))
            return false;

        if (ExactOrigins.Contains(origin))
            return true;

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            return false;

        if (uri.Scheme == Uri.UriSchemeHttps
            && (uri.Host.Equals("sheikhgo.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".sheikhgo.com", StringComparison.OrdinalIgnoreCase)))
            return true;

        if (allowLocalhost
            && uri.Scheme is "http" or "https"
            && uri.Host is "localhost" or "127.0.0.1")
            return true;

        return uri.Scheme == Uri.UriSchemeHttps
            && uri.Host.EndsWith(".vercel.app", StringComparison.OrdinalIgnoreCase)
            && VercelPreviewNames.Any(n => uri.Host.Contains(n, StringComparison.OrdinalIgnoreCase));
    }
}
