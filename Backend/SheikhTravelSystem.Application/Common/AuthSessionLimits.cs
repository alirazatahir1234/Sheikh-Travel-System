namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// Product concurrency for authenticated sessions per company (tenant).
/// When <see cref="MaxActiveSessionsPerTenant"/> is &gt; 0, a login that would exceed the
/// cap is blocked; existing sessions are not kicked or invalidated.
/// When the max is 0, concurrent login limiting is disabled (unlimited).
/// </summary>
public static class AuthSessionLimits
{
    /// <summary>
    /// Max active sessions per tenant. <c>0</c> = unlimited (limit check skipped).
    /// Temporarily disabled so local/dev and multi-device use are not blocked.
    /// </summary>
    public const int MaxActiveSessionsPerTenant = 0;

    public const string ClaimSessionId = "sid";

    public const string RevokeReasonLogout = "logout";
    public const string RevokeReasonSuperseded = "superseded";
    public const string RevokeReasonRotated = "rotated";
    public const string RevokeReasonPasswordReset = "password_reset";

    public const string ClientKindWeb = "web";
    public const string ClientKindDriver = "driver";
    public const string ClientKindMobile = "mobile";

    public const string SessionEndedHeader = "X-Session-Ended";
    public const string SessionEndedSuperseded = "superseded";

    /// <summary>
    /// Shown when a concurrent login is blocked (HTTP 200 + success:false).
    /// </summary>
    public const string LimitReachedMessage =
        "This company already has the maximum active logins. Log out from another device first, then try again.";

    public const string LimitReachedCode = "SESSION_LIMIT_REACHED";

    /// <summary>Request header the mobile app sends on login / refresh: <c>mobile</c>.</summary>
    public const string ClientKindHeader = "X-Client-Kind";

    /// <summary>Web (ERP) refresh lifetime when JwtSettings:RefreshTokenExpiryDays is unset.</summary>
    public const int DefaultWebRefreshDays = 7;

    /// <summary>
    /// Mobile / driver-app refresh lifetime when JwtSettings:MobileRefreshTokenExpiryDays is
    /// unset. Sliding: every refresh starts it again, so an app opened at least once in this
    /// window stays signed in (customers reported repeated sign-outs on the 7-day web value).
    /// </summary>
    public const int DefaultMobileRefreshDays = 90;

    /// <summary>The header value, normalised to a known kind; null for anything else.</summary>
    public static string? NormalizeClientKind(string? header)
    {
        var v = header?.Trim();
        if (string.Equals(v, ClientKindMobile, StringComparison.OrdinalIgnoreCase)) return ClientKindMobile;
        if (string.Equals(v, ClientKindDriver, StringComparison.OrdinalIgnoreCase)) return ClientKindDriver;
        return null;
    }

    /// <summary>Phone apps (staff mobile or driver app) get the long, sliding lifetime.</summary>
    public static bool IsMobileKind(string? clientKind) =>
        string.Equals(clientKind, ClientKindMobile, StringComparison.OrdinalIgnoreCase)
        || string.Equals(clientKind, ClientKindDriver, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Refresh-token lifetime in days for a session kind, from config values (raw strings)
    /// with safe defaults. Out-of-range values (≤0 or &gt;365) fall back to the default.
    /// </summary>
    public static int RefreshDaysFor(string? clientKind, string? webDaysSetting, string? mobileDaysSetting)
    {
        static int Parse(string? raw, int fallback) =>
            int.TryParse(raw, out var d) && d > 0 && d <= 365 ? d : fallback;

        return IsMobileKind(clientKind)
            ? Parse(mobileDaysSetting, DefaultMobileRefreshDays)
            : Parse(webDaysSetting, DefaultWebRefreshDays);
    }

    /// <summary>
    /// Legacy copy for sessions previously revoked by kick-oldest (no longer issued on login).
    /// </summary>
    public const string SessionSupersededMessage =
        "Your session was ended because another login started.";
}
