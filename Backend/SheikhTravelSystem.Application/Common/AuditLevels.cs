namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// The allowed values for the <c>audit.level</c> security policy.
/// 'Disabled' is no longer accepted; existing rows at that value are treated like 'Critical'.
/// </summary>
public static class AuditLevels
{
    public const string Always = "Always";
    public const string Errors = "Errors";
    public const string Critical = "Critical";

    public static readonly IReadOnlyList<string> All = [Always, Errors, Critical];

    /// <summary>
    /// Returns true when the value (trimmed, case-insensitive) is one of the three allowed levels.
    /// </summary>
    public static bool IsAllowed(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var trimmed = value.Trim();
        return string.Equals(trimmed, Always, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, Errors, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, Critical, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns the canonical spelling, or <see cref="Always"/> for any unrecognized value.
    /// </summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Always;
        var trimmed = value.Trim();
        if (string.Equals(trimmed, Errors, StringComparison.OrdinalIgnoreCase)) return Errors;
        if (string.Equals(trimmed, Critical, StringComparison.OrdinalIgnoreCase)) return Critical;
        if (string.Equals(trimmed, Always, StringComparison.OrdinalIgnoreCase)) return Always;
        return Always;
    }
}
