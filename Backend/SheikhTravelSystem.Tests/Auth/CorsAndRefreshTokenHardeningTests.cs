using System.Text.RegularExpressions;
using FluentAssertions;
using SheikhTravelSystem.API.Authentication;

namespace SheikhTravelSystem.Tests.Auth;

public class CorsAndRefreshTokenHardeningTests
{
    [Theory]
    [InlineData("http://localhost:4200")]
    [InlineData("http://127.0.0.1:4300")]
    [InlineData("https://localhost:8443")]
    public void Localhost_origins_are_rejected_outside_development(string origin)
    {
        CorsOriginPolicy.IsAllowed(origin, allowLocalhost: false).Should().BeFalse();
        CorsOriginPolicy.IsAllowed(origin, allowLocalhost: true).Should().BeTrue();
    }

    [Theory]
    [InlineData("https://sheikhgo.com")]
    [InlineData("https://www.sheikhgo.com")]
    [InlineData("https://portal.sheikhgo.com")]
    [InlineData("https://sheikhgo-erp.vercel.app")]
    [InlineData("https://sheikhgo-erp-git-main-team.vercel.app")]
    public void Own_frontends_are_allowed_in_production(string origin)
    {
        CorsOriginPolicy.IsAllowed(origin, allowLocalhost: false).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://sheikhgo.com")]
    [InlineData("https://sheikhgo.com.evil.example")]
    [InlineData("https://evilsheikhgo.com")]
    [InlineData("https://random-app.vercel.app")]
    [InlineData("not a url")]
    public void Foreign_origins_are_rejected(string? origin)
    {
        CorsOriginPolicy.IsAllowed(origin, allowLocalhost: true).Should().BeFalse();
    }

    [Fact]
    public void Auth_sessions_never_write_a_plaintext_refresh_token_to_users()
    {
        // A plaintext copy on Users lets the legacy refresh path revive a revoked session.
        var root = FindBackendRoot();
        var offenders = Directory
            .EnumerateFiles(Path.Combine(root, "SheikhTravelSystem.Infrastructure", "Authentication"), "*.cs", SearchOption.AllDirectories)
            .Where(p => Regex.IsMatch(File.ReadAllText(p), @"SET\s+RefreshToken\s*=\s*@", RegexOptions.IgnoreCase))
            .Select(Path.GetFileName)
            .ToList();

        offenders.Should().BeEmpty();
    }

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(backend))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend root.");
    }
}
