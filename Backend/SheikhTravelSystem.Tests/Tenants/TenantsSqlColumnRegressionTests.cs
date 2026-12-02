using System.Text.RegularExpressions;
using FluentAssertions;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>
/// The Tenants table has no IsDeleted column (tenants are deactivated via IsActive/Status,
/// never soft-deleted). SQL Server rejects an unknown column even inside COALESCE, so a
/// stray Tenants.IsDeleted predicate fails at runtime: it broke the Super Admin company
/// switcher (/platform/tenants/switchable 500, every X-Tenant-Id request 403).
/// The repository tests mock the SQL, so this source scan is the guard.
/// </summary>
public class TenantsSqlColumnRegressionTests
{
    private static readonly Regex FromTenants = new(
        @"\b(?:FROM|JOIN)\s+(?:dbo\.)?\[?Tenants\]?(?:\s+(?:AS\s+)?(?<alias>[A-Za-z_]\w*))?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> SqlKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "WHERE", "LEFT", "RIGHT", "INNER", "OUTER", "JOIN", "ON", "ORDER", "GROUP", "UNION", "SET"
    };

    [Fact]
    public void TenantsTable_HasNoIsDeletedColumn_InMigrations()
    {
        var migrations = ReadAll("SheikhTravelSystem.Infrastructure", "Persistence", "Migrations");

        migrations.Should().NotContain(m => Regex.IsMatch(m.Source,
                @"""Tenants""\s*,\s*""IsDeleted""", RegexOptions.IgnoreCase),
            "if Tenants.IsDeleted is ever added, delete TenantsSql_NeverReferencesIsDeleted");
    }

    [Fact]
    public void TenantsSql_NeverReferencesIsDeleted()
    {
        var offenders = ReadAll("SheikhTravelSystem.Infrastructure")
            .SelectMany(f => FindHits(f.Source).Select(hit => $"{Path.GetFileName(f.Path)}: {hit} ..."))
            .ToList();

        offenders.Should().BeEmpty("Tenants has no IsDeleted column; this SQL fails at runtime");
    }

    [Fact]
    public void Scanner_FlagsTheOriginalBrokenPredicates()
    {
        // Self-test so a regex mistake can't turn the guard above into a no-op.
        string[] broken =
        [
            "FROM Tenants t\n LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id\n WHERE COALESCE(t.IsDeleted, 0) = 0",
            "SELECT TOP 1 1\n FROM Tenants\n WHERE Id = @TenantId AND COALESCE(IsDeleted, 0) = 0",
            "(SELECT COUNT(*) FROM Tenants WHERE IsActive = 0 AND IsDeleted = 0) AS Deactivated",
        ];
        string[] fine =
        [
            "FROM Tenants t\n WHERE EXISTS (SELECT 1 FROM Users WHERE TenantId = t.Id AND IsDeleted = 0)",
            "(SELECT COUNT(*) FROM Tenants WHERE IsActive = 0) AS Deactivated",
        ];

        broken.Should().OnlyContain(sql => ScanHits(sql));
        fine.Should().NotContain(sql => ScanHits(sql));
    }

    private static bool ScanHits(string sql) => FindHits(sql).Any();

    /// <summary>Each FROM/JOIN Tenants whose own predicate (same SQL literal) reads IsDeleted.</summary>
    private static IEnumerable<string> FindHits(string source)
    {
        foreach (Match match in FromTenants.Matches(source))
        {
            var alias = match.Groups["alias"].Success && !SqlKeywords.Contains(match.Groups["alias"].Value)
                ? match.Groups["alias"].Value
                : null;
            var tail = source.Substring(match.Index + match.Length,
                Math.Min(600, source.Length - match.Index - match.Length));
            var end = tail.IndexOf("\"\"\"", StringComparison.Ordinal);
            if (end >= 0) tail = tail[..end];

            var hit = alias is not null
                ? Regex.IsMatch(tail, $@"\b{Regex.Escape(alias)}\.IsDeleted\b", RegexOptions.IgnoreCase)
                // Unaliased: only the clause before the next sub-select / join / closing paren is ours.
                : Regex.IsMatch(Regex.Split(tail, @"\)|\bFROM\b|\bJOIN\b", RegexOptions.IgnoreCase)[0],
                    @"(?<!\.)\bIsDeleted\b", RegexOptions.IgnoreCase);
            if (hit) yield return match.Value.Trim();
        }
    }

    private static List<(string Path, string Source)> ReadAll(params string[] relative)
    {
        var root = Path.GetFullPath(Path.Combine(
            new[] { AppContext.BaseDirectory, "..", "..", "..", ".." }.Concat(relative).ToArray()));
        return Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                     && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Select(p => (p, File.ReadAllText(p)))
            .ToList();
    }
}
