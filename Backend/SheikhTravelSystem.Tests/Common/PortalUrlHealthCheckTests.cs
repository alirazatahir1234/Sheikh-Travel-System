using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Moq;
using SheikhTravelSystem.Infrastructure.Health;

namespace SheikhTravelSystem.Tests.Common;

/// <summary>
/// X6: every invite and reset email link is built from Notifications:Email:PortalUrl. A localhost or
/// http value in Production shows on /health/detail (Degraded) without touching /health or /health/ready.
/// </summary>
public class PortalUrlHealthCheckTests
{
    private static async Task<HealthCheckResult> Run(string? portalUrl, string environment)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [PortalUrlHealthCheck.ConfigKey] = portalUrl })
            .Build();
        var env = new Mock<IHostEnvironment>();
        env.SetupGet(e => e.EnvironmentName).Returns(environment);
        var check = new PortalUrlHealthCheck(configuration, env.Object);
        return await check.CheckHealthAsync(new HealthCheckContext());
    }

    [Theory]
    [InlineData("http://localhost:4200")]
    [InlineData("https://localhost:4200")]
    [InlineData("https://127.0.0.1")]
    [InlineData("http://www.sheikhgo.com")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Production_with_a_wrong_value_is_Degraded(string? portalUrl)
    {
        (await Run(portalUrl, Environments.Production)).Status.Should().Be(HealthStatus.Degraded);
    }

    [Fact]
    public async Task Production_with_the_public_https_host_is_Healthy()
    {
        (await Run("https://www.sheikhgo.com", Environments.Production)).Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task Development_with_localhost_is_Healthy()
    {
        (await Run("http://localhost:4200", Environments.Development)).Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task Description_shows_no_more_than_scheme_and_host()
    {
        var result = await Run("http://localhost:4200/reset?token=not-a-real-token#x", Environments.Production);

        result.Description.Should().Contain("http://localhost");
        result.Description.Should().NotContain("4200")
            .And.NotContain("reset")
            .And.NotContain("token")
            .And.NotContain("#");
    }

    [Fact]
    public void Health_and_ready_leave_the_detail_only_check_out()
    {
        var detailOnly = new HealthCheckRegistration(
            "portal-url", _ => Mock.Of<IHealthCheck>(), HealthStatus.Degraded, [PortalUrlHealthCheck.DetailOnlyTag]);
        var ordinary = new HealthCheckRegistration("sql", _ => Mock.Of<IHealthCheck>(), null, null);

        PortalUrlHealthCheck.ExcludeDetailOnly(detailOnly).Should().BeFalse();
        PortalUrlHealthCheck.ExcludeDetailOnly(ordinary).Should().BeTrue();
    }

    [Fact]
    public void Program_maps_health_and_ready_with_the_predicate_and_detail_without_it()
    {
        var program = ReadSource("SheikhTravelSystem.API", "Program.cs");

        MapBlock(program, "\"/health\"").Should().Contain("Predicate = PortalUrlHealthCheck.ExcludeDetailOnly");
        MapBlock(program, "\"/health/ready\"").Should().Contain("Predicate = PortalUrlHealthCheck.ExcludeDetailOnly");
        MapBlock(program, "\"/health/detail\"").Should().NotContain("Predicate");
        program.Should().Contain("AddCheck<PortalUrlHealthCheck>(");
        program.Should().Contain("tags: [PortalUrlHealthCheck.DetailOnlyTag]");
    }

    [Fact]
    public void Committed_appsettings_PortalUrl_is_https_and_not_localhost()
    {
        using var doc = JsonDocument.Parse(ReadSource("SheikhTravelSystem.API", "appsettings.json"),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var value = doc.RootElement.GetProperty("Notifications").GetProperty("Email").GetProperty("PortalUrl").GetString();

        PortalUrlHealthCheck.Evaluate(value, isProduction: true).Healthy.Should().BeTrue(value);
        value.Should().StartWith("https://").And.NotContain("localhost");
    }

    private static string MapBlock(string program, string route)
    {
        var start = program.IndexOf($"app.MapHealthChecks({route}", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, route);
        var end = program.IndexOf("});", start, StringComparison.Ordinal);
        return program[start..end];
    }

    private static string ReadSource(params string[] parts)
    {
        var path = Path.Combine(new[] { AppContext.BaseDirectory, "..", "..", "..", ".." }.Concat(parts).ToArray());
        return File.ReadAllText(Path.GetFullPath(path));
    }
}
