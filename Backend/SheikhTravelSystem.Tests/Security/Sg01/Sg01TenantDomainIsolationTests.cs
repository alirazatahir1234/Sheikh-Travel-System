using System.Text.RegularExpressions;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Tests.Security.Sg01;

/// <summary>
/// TenantDomains is tenant-owned. Every repository method filters on the caller's TenantId,
/// except the two platform-scope lookups (global hostname uniqueness and anonymous host
/// resolution), which may only return a yes/no or the owning tenant of a VERIFIED domain.
/// </summary>
public class Sg01TenantDomainIsolationTests
{
    private static readonly string Backend = FindBackendRoot();

    [Theory]
    [InlineData("ListAsync")]
    [InlineData("GetAsync")]
    [InlineData("CountAsync")]
    [InlineData("RecordCheckAsync")]
    [InlineData("SetPrimaryAsync")]
    [InlineData("DeleteAsync")]
    public void Tenant_owned_methods_filter_on_the_callers_tenant(string method)
    {
        var sql = MethodBody("TenantDomainRepository.cs", method);
        sql.Should().Contain("TenantId = @TenantId", because: $"{method} must not reach another company's domains");
    }

    [Fact]
    public void Set_primary_only_clears_flags_inside_the_same_tenant()
    {
        var sql = Normalize(MethodBody("TenantDomainRepository.cs", "SetPrimaryAsync"));
        sql.Should().Contain("UPDATE TenantDomains SET IsPrimary = CASE WHEN Id = @Id THEN 1 ELSE 0 END WHERE TenantId = @TenantId");
    }

    [Fact]
    public void Anonymous_host_resolution_only_returns_verified_domains_of_active_companies()
    {
        var sql = Normalize(MethodBody("TenantDomainRepository.cs", "ResolveVerifiedHostAsync"));
        sql.Should().Contain("INNER JOIN Tenants t ON t.Id = d.TenantId");
        sql.Should().Contain("d.Status = N'Verified'");
        sql.Should().Contain("t.IsActive = 1");
    }

    [Theory]
    [InlineData("https://Fleet.Acme.com/login?x=1", "fleet.acme.com")]
    [InlineData("fleet.acme.com.", "fleet.acme.com")]
    [InlineData("acme.com:8443", "acme.com")]
    public void Hostnames_are_normalized(string input, string expected)
        => TenantDomainRules.Normalize(input).Should().Be(expected);

    [Theory]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("10.0.0.1")]
    [InlineData("-bad.acme.com")]
    [InlineData("no_underscores.acme.com")]
    public void Unusable_hostnames_are_rejected(string input)
        => TenantDomainRules.Normalize(input).Should().BeNull();

    [Theory]
    [InlineData("sheikh-travel.app")]
    [InlineData("evil.sheikh-travel.app")]
    public void Platform_domains_are_reserved(string host)
        => TenantDomainRules.IsReserved(host).Should().BeTrue();

    private static string MethodBody(string fileName, string methodName)
    {
        var path = Directory.EnumerateFiles(Backend, fileName, SearchOption.AllDirectories)
            .First(p => !p.Contains("/obj/") && !p.Contains("/bin/"));
        var text = File.ReadAllText(path);

        var declaration = Regex.Match(text, $@"\bTask\b[^\n;=]*\s{Regex.Escape(methodName)}\s*\(");
        declaration.Success.Should().BeTrue(because: $"{fileName} must still define {methodName}");
        var open = text.IndexOf('{', declaration.Index);
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0)
                return text[open..(i + 1)];
        }
        throw new InvalidOperationException($"Unbalanced braces in {fileName}");
    }

    private static string Normalize(string sql) => Regex.Replace(sql, @"\s+", " ");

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
