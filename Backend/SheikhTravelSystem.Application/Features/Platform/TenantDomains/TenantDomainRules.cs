using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

public sealed record TenantDomainDto(
    int Id,
    string Hostname,
    string Status,
    bool IsPrimary,
    DateTime CreatedAt,
    DateTime? VerifiedAtUtc,
    DateTime? LastCheckedAtUtc,
    string? LastCheckError,
    // TXT record the company publishes, e.g. _sheikhgo-verify.fleet.acme.com = sheikhgo-verify=3f2a…
    string VerificationRecordName,
    string VerificationRecordValue);

public static partial class TenantDomainRules
{
    public const string StatusPending = "Pending";
    public const string StatusVerified = "Verified";
    public const string StatusFailed = "Failed";
    public const int MaxDomainsPerCompany = 5;
    public static readonly TimeSpan MinRecheckInterval = TimeSpan.FromSeconds(20);

    private const string RecordPrefix = "_sheikhgo-verify.";
    private const string ValuePrefix = "sheikhgo-verify=";

    /// <summary>Platform-owned suffixes a company may never claim.</summary>
    private static readonly string[] ReservedSuffixes = ["sheikh-travel.app", "sheikhgo.com", "localhost"];

    [GeneratedRegex(@"^(?=.{4,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$")]
    private static partial Regex HostnamePattern();

    /// <summary>Lower-cases and strips scheme, path, port and a trailing dot. Returns null when not a usable hostname.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var h = input.Trim().ToLowerInvariant();
        var scheme = h.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) h = h[(scheme + 3)..];
        var cut = h.IndexOfAny(['/', '?', '#', ':']);
        if (cut >= 0) h = h[..cut];
        h = h.TrimEnd('.');
        return HostnamePattern().IsMatch(h) ? h : null;
    }

    public static bool IsReserved(string hostname)
        => ReservedSuffixes.Any(s => hostname == s || hostname.EndsWith("." + s, StringComparison.Ordinal));

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public static string RecordName(string hostname) => RecordPrefix + hostname;

    public static string RecordValue(string token) => ValuePrefix + token;

    public static TenantDomainDto ToDto(TenantDomainRow r) => new(
        r.Id, r.Hostname, r.Status, r.IsPrimary, r.CreatedAt, r.VerifiedAtUtc, r.LastCheckedAtUtc, r.LastCheckError,
        RecordName(r.Hostname), RecordValue(r.VerificationToken));
}
