using System.Text.RegularExpressions;

namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// SG-01 Stage 1 source scanner: SQL touching a tenant-owned table in a method that
/// never mentions TenantId fails unless allowlisted, marked <c>// PLATFORM-SCOPE</c>, or
/// carries a valid <c>// SELF-SCOPE: &lt;reason&gt;</c> marker (see <see cref="SelfScopeTables"/>).
/// </summary>
public static class Sg01TenantSqlGuardScanner
{
    /// <summary>
    /// Tables that carry TenantId (CLAUDE.md + TenantSchemaMigration / sweep).
    /// Child tables without TenantId are out of scope for this Stage 1 heuristic.
    /// </summary>
    /// <summary>
    /// CLAUDE.md tenant-owned tables plus names the pass-1 sweep classified.
    /// </summary>
    public static readonly IReadOnlyList<string> TenantOwnedTables =
    [
        "Vehicles", "Drivers", "DriverDocuments", "ComplianceDocuments", "Trips",
        "Bookings", "Customers", "Invoices", "Payments", "Settlements", "FuelLogs",
        "MaintenanceOrders", "Maintenance", "Inspections", "Assignments", "AssignmentHistory",
        "Branches", "Departments", "Users", "GpsDevices", "Alerts", "Notifications",
        "RentalBookings", "RentalRates", "AllowanceRules", "DriverAllowanceRules",
        "Routes", "Geofences", "GpsAlertRules", "GpsAlertEvents", "GpsDeviceCommands",
        "GpsPositions", "GpsTrips", "Roles", "UserRoles",
        "NotificationDeliveryLogs", "NotificationPreferences", "NotificationRecipients",
        "TripPassengers", "TripDocuments", "TripExpenses", "TripStops", "TripStatusHistory",
        "VehicleCurrentLocation", "VehicleDocuments"
    ];

    private static readonly Regex SqlTableTouch = BuildTableTouchRegex();

    private static readonly Regex MethodSignature = new(
        @"^(?<indent>[ \t]*)(?:public|private|protected|internal)\s+(?:(?:static|async|virtual|override|sealed|partial|new)\s+)*(?<ret>[\w.<>,\[\]\s\?]+?)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\(",
        RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex PlatformScope = new(
        @"//\s*PLATFORM-SCOPE\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// SELF-SCOPE: the statement acts only on the caller's own account row, keyed by a user id that is
    /// globally unique, so a tenant predicate adds nothing (and the active tenant may differ from the
    /// user's home tenant for platform operators). Accepted only when ALL of these hold:
    /// the marker sits in the comment/attribute block directly above the method, it carries a reason
    /// of at least <see cref="SelfScopeMinReasonLength"/> characters, every tenant-owned table the method
    /// touches is in <see cref="SelfScopeTables"/>, and the SQL is keyed on <c>Id/UserId = @Id/@UserId</c>.
    /// A marker that fails any rule is reported as a finding, never silently honoured.
    /// </summary>
    public static readonly IReadOnlyCollection<string> SelfScopeTables = ["Users", "NotificationPreferences"];

    public const int SelfScopeMinReasonLength = 20;

    private static readonly Regex SelfScopeLine = new(
        @"^\s*//\s*SELF-SCOPE\b(?<rest>.*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex SelfScopeReason = new(
        @"^\s*:\s*(?<reason>\S.*?)\s*$",
        RegexOptions.Compiled);

    private static readonly Regex SelfScopeKey = new(
        @"\b(?:UserId|Id)\s*=\s*@(?:UserId|Id)\b",
        RegexOptions.Compiled);

    private static readonly HashSet<string> SkipFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // Sweep: auth email/token lookups are OK (PLATFORM-AUTH).
        "AuthRepository.cs",
        "AuthSessionService.cs",
        // Local/dev-only helpers — not a tenant API path.
        "DevDataService.cs",
        "DatabaseSeeder.cs"
    };

    public sealed record Finding(
        string RelativePath,
        string FileName,
        string MethodName,
        string Table,
        int Line,
        string Snippet,
        string? Note = null)
    {
        public string ScannerId => $"{FileName}::{MethodName}";
    }

    /// <summary>Every method carrying a SELF-SCOPE marker, with whether the scanner accepted it.</summary>
    public sealed record SelfScopeUse(string FileName, string MethodName, bool Accepted, string Detail)
    {
        public string ScannerId => $"{FileName}::{MethodName}";
    }

    public static IReadOnlyList<SelfScopeUse> FindSelfScopeUses(string backendRoot)
    {
        var uses = new List<SelfScopeUse>();
        foreach (var root in new[]
                 {
                     Path.Combine(backendRoot, "SheikhTravelSystem.Infrastructure"),
                     Path.Combine(backendRoot, "SheikhTravelSystem.Application")
                 })
        {
            if (!Directory.Exists(root))
                continue;
            foreach (var path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (!ShouldScan(path))
                    continue;
                var text = File.ReadAllText(path);
                foreach (var method in EnumerateMethods(text))
                {
                    var verdict = EvaluateSelfScope(text, method);
                    if (verdict is not null)
                        uses.Add(new SelfScopeUse(Path.GetFileName(path), method.Name, verdict.Value.Accepted, verdict.Value.Detail));
                }
            }
        }
        return uses;
    }

    public static IReadOnlyList<Finding> Scan(string backendRoot)
    {
        var findings = new List<Finding>();
        var roots = new[]
        {
            Path.Combine(backendRoot, "SheikhTravelSystem.Infrastructure"),
            Path.Combine(backendRoot, "SheikhTravelSystem.Application")
        };

        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
                continue;

            foreach (var path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (!ShouldScan(path))
                    continue;

                ScanFile(backendRoot, path, findings);
            }
        }

        return findings;
    }

    /// <summary>
    /// Scan a single source blob (used to prove a new unfiltered handler would fail).
    /// </summary>
    public static IReadOnlyList<Finding> ScanText(string relativePath, string text)
    {
        var findings = new List<Finding>();
        ScanSource(relativePath, Path.GetFileName(relativePath), text, findings, applyAllowlist: false);
        return findings;
    }

    private static bool ShouldScan(string path)
    {
        var n = path.Replace('\\', '/');
        if (n.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
            || n.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
            || n.Contains("/Migrations/", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith("Dtos.cs", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith("Dto.cs", StringComparison.OrdinalIgnoreCase))
            return false;

        var fileName = Path.GetFileName(path);
        if (SkipFileNames.Contains(fileName))
            return false;

        // Sweep: hosted jobs that loop tenants / scan TenantId IS NOT NULL are OK (PLATFORM-JOB).
        if (fileName.EndsWith("HostedService.cs", StringComparison.OrdinalIgnoreCase)
            && !fileName.Equals("ComplianceReminderHostedService.cs", StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }

    private static void ScanFile(string backendRoot, string path, List<Finding> findings)
    {
        var text = File.ReadAllText(path);
        var relative = Path.GetRelativePath(backendRoot, path).Replace('\\', '/');
        ScanSource(relative, Path.GetFileName(path), text, findings, applyAllowlist: true);
    }

    private static void ScanSource(
        string relativePath,
        string fileName,
        string text,
        List<Finding> findings,
        bool applyAllowlist)
    {
        var lineStarts = BuildLineStarts(text);

        foreach (var method in EnumerateMethods(text))
        {
            if (method.Body.Contains("TenantId", StringComparison.Ordinal)
                || method.Body.Contains("tenantId", StringComparison.Ordinal))
                continue;

            var headerStart = Math.Max(0, method.SignatureIndex - 240);
            var header = text[headerStart..method.BodyStart];
            if (PlatformScope.IsMatch(header) || PlatformScope.IsMatch(method.Body))
                continue;

            var selfScope = EvaluateSelfScope(text, method);
            if (selfScope is { Accepted: true })
                continue;
            var note = selfScope is { Accepted: false } ? $"SELF-SCOPE rejected: {selfScope.Value.Detail}" : null;

            if (applyAllowlist && Sg01TenantSqlGuardAllowlist.IsAllowed(fileName, method.Name))
                continue;

            foreach (Match m in SqlTableTouch.Matches(method.Body))
            {
                var absIndex = method.BodyStart + m.Index;
                findings.Add(new Finding(
                    relativePath,
                    fileName,
                    method.Name,
                    m.Groups["table"].Value,
                    LineNumberAt(lineStarts, absIndex),
                    Truncate(m.Value),
                    note));
            }
        }
    }

    private sealed record MethodSpan(string Name, int SignatureIndex, int BodyStart, string Body);

    private static IEnumerable<MethodSpan> EnumerateMethods(string text)
    {
        foreach (Match sig in MethodSignature.Matches(text))
        {
            var name = sig.Groups["name"].Value;
            if (name is "if" or "while" or "for" or "switch" or "catch" or "using" or "lock" or "where")
                continue;

            // Reject when "name" is actually a generic type fragment (e.g. Task from Task<...>).
            var ret = sig.Groups["ret"].Value.Trim();
            if (ret.Length == 0)
                continue;

            var paren = text.IndexOf('(', sig.Index);
            if (paren < 0)
                continue;

            var afterParams = SkipBalanced(text, paren, '(', ')');
            if (afterParams < 0)
                continue;

            var i = afterParams;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
                i++;

            if (i < text.Length && text.AsSpan(i).StartsWith("where", StringComparison.Ordinal))
            {
                var brace = text.IndexOf('{', i);
                if (brace < 0)
                    continue;
                i = brace;
            }

            if (i >= text.Length || text[i] != '{')
                continue;

            var bodyEnd = SkipBalanced(text, i, '{', '}');
            if (bodyEnd < 0)
                continue;

            var bodyStart = i;
            var body = text[bodyStart..bodyEnd];
            yield return new MethodSpan(name, sig.Index, bodyStart, body);
        }
    }

    /// <summary>
    /// Null when the method has no SELF-SCOPE marker directly above it; otherwise whether it is
    /// accepted and why (reason text when accepted, the failed rule when rejected).
    /// </summary>
    private static (bool Accepted, string Detail)? EvaluateSelfScope(string text, MethodSpan method)
    {
        string? markerRest = null;
        var lineEnd = method.SignatureIndex - 1; // the '\n' ending the line above the signature
        while (lineEnd > 0)
        {
            var lineStart = text.LastIndexOf('\n', lineEnd - 1) + 1;
            var line = text[lineStart..lineEnd].TrimEnd('\r');
            var trimmed = line.Trim();
            if (!(trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith('[')))
                break;
            var marker = SelfScopeLine.Match(line);
            if (marker.Success)
            {
                markerRest = marker.Groups["rest"].Value;
                break;
            }
            lineEnd = lineStart - 1;
        }

        if (markerRest is null)
            return null;

        var reason = SelfScopeReason.Match(markerRest);
        if (!reason.Success || reason.Groups["reason"].Value.Length < SelfScopeMinReasonLength)
            return (false, $"marker must read '// SELF-SCOPE: <reason>' with a reason of at least {SelfScopeMinReasonLength} characters");

        var tables = SqlTableTouch.Matches(method.Body).Select(m => m.Groups["table"].Value).Distinct().ToList();
        var foreign = tables.Where(t => !SelfScopeTables.Contains(t)).ToList();
        if (foreign.Count > 0)
            return (false, $"touches {string.Join(", ", foreign)}; SELF-SCOPE allows only {string.Join(", ", SelfScopeTables)}");

        if (!SelfScopeKey.IsMatch(method.Body))
            return (false, "SQL is not keyed on Id/UserId = @Id/@UserId");

        return (true, reason.Groups["reason"].Value);
    }

    private static int SkipBalanced(string text, int openIndex, char open, char close)
    {
        var depth = 0;
        for (var i = openIndex; i < text.Length; i++)
        {
            var c = text[i];
            if (c == open)
                depth++;
            else if (c == close)
            {
                depth--;
                if (depth == 0)
                    return i + 1;
            }
        }
        return -1;
    }

    private static int[] BuildLineStarts(string text)
    {
        var list = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
                list.Add(i + 1);
        }
        return list.ToArray();
    }

    private static int LineNumberAt(int[] lineStarts, int index)
    {
        var lo = 0;
        var hi = lineStarts.Length - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (lineStarts[mid] <= index)
                lo = mid + 1;
            else
                hi = mid - 1;
        }
        return hi + 1;
    }

    private static Regex BuildTableTouchRegex()
    {
        // Case-sensitive PascalCase table names to avoid matching locals like `bookings`.
        var alternation = string.Join("|", TenantOwnedTables.Select(Regex.Escape));
        return new Regex(
            $@"(?:\bFROM|\bJOIN|\bUPDATE|\bINTO|\bDELETE\s+FROM)\s+(?:\[?dbo\]?\.)?\[?(?<table>{alternation})\]?\b",
            RegexOptions.Compiled);
    }

    private static string Truncate(string s)
    {
        var oneLine = Regex.Replace(s, @"\s+", " ").Trim();
        return oneLine.Length <= 120 ? oneLine : oneLine[..117] + "...";
    }
}
