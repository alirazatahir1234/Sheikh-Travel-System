using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>
/// A company's security switches (Add Company, the legacy TenantSecuritySettings row) as the policy
/// values that sign-in and the audit engine read from TenantSecurityPolicies.
/// </summary>
public static class TenantSecurityPolicyValues
{
    public static Dictionary<string, string> From(
        bool isMfaRequired,
        int? passwordExpiryDays,
        int? sessionTimeoutMinutes,
        bool isGdprEnabled,
        bool isAuditLoggingEnabled,
        bool isVatEnabled)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [SecurityPolicyKeys.ComplianceMfaRequired] = isMfaRequired ? "true" : "false",
            [SecurityPolicyKeys.PasswordMaxAgeDays] = (passwordExpiryDays ?? 0).ToString(),
            [SecurityPolicyKeys.SessionIdleTimeoutMinutes] = (sessionTimeoutMinutes ?? 30).ToString(),
            [SecurityPolicyKeys.ComplianceGdprLogging] = isGdprEnabled ? "true" : "false",
            [SecurityPolicyKeys.ComplianceVatEnabled] = isVatEnabled ? "true" : "false"
        };

        // Audit on: 'Always'. Audit off: leave the key out so the company keeps its current level.
        // 'Disabled' is no longer accepted as a value.
        if (isAuditLoggingEnabled)
            dict[SecurityPolicyKeys.AuditLevel] = AuditLevels.Always;

        return dict;
    }
}
