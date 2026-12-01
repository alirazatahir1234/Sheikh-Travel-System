using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// Driver phone sign-in looks the phone up in every company (deliberately). The cross-tenant
/// lookup must stay marked, capped, and carry each row's own tenant; the scoped lookup must stay
/// bound to the one company it was given.
/// </summary>
public class Sg01DriverLoginLookupTests
{
    private static readonly string Backend = FindBackendRoot();

    [Fact]
    public void Cross_tenant_driver_login_lookup_is_marked_capped_and_joins_users_in_the_driver_s_tenant()
    {
        var body = MethodBody("DriverAppRepository.cs", "GetDriverLoginCandidatesByPhoneAcrossTenantsAsync");
        var sql = Normalize(body);

        body.Should().MatchRegex(@"//\s*PLATFORM-SCOPE\b");
        sql.Should().Contain("SELECT TOP (@Max)");
        sql.Should().Contain("d.TenantId,", because: "every row must carry its own tenant");
        sql.Should().Contain("u.TenantId = d.TenantId",
            because: "a driver row must never pair with a user of another company");
        sql.Should().Contain("u.Role = @DriverRole");
        sql.Should().Contain("d.IsDeleted = 0 AND d.IsActive = 1");
        sql.Should().Contain("u.IsDeleted = 0 AND u.IsActive = 1");
        sql.Should().Contain("ORDER BY d.TenantId, d.Id");
    }

    [Fact]
    public void Scoped_driver_login_lookup_is_bound_to_the_given_company()
    {
        var body = MethodBody("DriverAppRepository.cs", "GetDriverLoginCandidatesByPhoneAsync");
        var sql = Normalize(body);

        sql.Should().Contain("d.TenantId = @TenantId");
        sql.Should().Contain("u.TenantId = d.TenantId");
        sql.Should().Contain("SELECT TOP (@Max)");
        sql.Should().Contain("u.Role = @DriverRole");
        sql.Should().Contain("d.IsDeleted = 0 AND d.IsActive = 1");
    }

    [Fact]
    public void The_old_single_row_tenant_lookup_is_gone()
    {
        var file = File.ReadAllText(Directory.EnumerateFiles(Backend, "DriverAppRepository.cs", SearchOption.AllDirectories)
            .First(p => !p.Contains("/obj/") && !p.Contains("/bin/")));

        file.Should().NotContain("GetDriverLoginByPhoneAsync",
            because: "QuerySingleOrDefault threw when two rows matched one phone");
    }

    private static string MethodBody(string fileName, string methodName)
    {
        var path = Directory.EnumerateFiles(Backend, fileName, SearchOption.AllDirectories)
            .First(p => !p.Contains("/obj/") && !p.Contains("/bin/"));
        var text = File.ReadAllText(path);

        var declaration = Regex.Match(text, $@"\bTask<[^\n;=]*>\s{Regex.Escape(methodName)}\s*\(");
        declaration.Success.Should().BeTrue(because: $"{fileName} must still define {methodName}");
        var start = declaration.Index;

        var open = text.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0)
                return text[open..(i + 1)];
        }
        throw new InvalidOperationException($"Unbalanced braces in {fileName}::{methodName}");
    }

    private static string Normalize(string s) => Regex.Replace(s, @"\s+", " ");

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(Path.Combine(backend, "SheikhTravelSystem.Infrastructure")))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend/ root.");
    }
}
