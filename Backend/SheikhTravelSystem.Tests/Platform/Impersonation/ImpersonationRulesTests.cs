using System.IdentityModel.Tokens.Jwt;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Domain.Entities;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Authentication;

namespace SheikhTravelSystem.Tests.Platform.ImpersonationTests;

public class ImpersonationRulesTests
{
    [Theory]
    [InlineData("GET", "/api/vehicles")]
    [InlineData("HEAD", "/api/vehicles")]
    [InlineData("OPTIONS", "/api/vehicles")]
    [InlineData("POST", "/api/impersonation/stop")]
    public void Reads_and_stop_are_allowed(string method, string path)
        => Impersonation.Refuse(method, path, 7, null).Should().BeNull();

    [Theory]
    [InlineData("POST", "/api/vehicles")]
    [InlineData("PUT", "/api/vehicles/3")]
    [InlineData("PATCH", "/api/vehicles/3")]
    [InlineData("DELETE", "/api/vehicles/3")]
    // Logout without a session id would end every session of the viewed user.
    [InlineData("POST", "/api/auth/logout")]
    [InlineData("POST", "/api/auth/refresh-token")]
    [InlineData("POST", "/api/auth/reset-password")]
    [InlineData("DELETE", "/api/impersonation/stop")]
    [InlineData("POST", "/api/impersonation/stop-everything")]
    public void Writes_are_refused(string method, string path)
        => Impersonation.Refuse(method, path, 7, null).Should().Be(Impersonation.ReadOnlyMessage);

    [Fact]
    public void Live_channels_are_refused_even_for_reads()
        => Impersonation.Refuse("GET", "/hubs/tracking", 7, null).Should().NotBeNull();

    [Fact]
    public void Another_company_header_is_refused_and_the_same_one_is_not()
    {
        Impersonation.Refuse("GET", "/api/vehicles", 7, 8).Should().NotBeNull();
        Impersonation.Refuse("GET", "/api/vehicles", 7, 7).Should().BeNull();
    }

    [Fact]
    public void Only_the_users_own_view_permissions_survive()
    {
        var result = Impersonation.ReadOnlyPermissions(
        [
            "Vehicle.View", "Platform.Users.View", "Driver.ViewPerformance",
            "Vehicle.Create", "Vehicle.Delete", "Report.Export", "Travel.Traveler.ViewPII",
            "Platform.Tenants.View", "Platform.Tenants.DataRead", "Gps.Command.View", "Platform.Subscriptions.View"
        ]);

        result.Should().BeEquivalentTo("Vehicle.View", "Platform.Users.View", "Driver.ViewPerformance");
    }

    [Fact]
    public void Accounts_that_reach_other_companies_count_as_platform_staff()
    {
        Impersonation.IsPlatformStaff([PlatformPermissions.TenantsDataRead]).Should().BeTrue();
        Impersonation.IsPlatformStaff([PlatformPermissions.TenantsImpersonate]).Should().BeTrue();
        Impersonation.IsPlatformStaff(["Vehicle.View", "Platform.Users.View"]).Should().BeFalse();
    }

    [Fact]
    public void Token_carries_no_auth_session_and_no_added_permissions()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JwtSettings:Secret"] = new string('k', 64),
            ["JwtSettings:Issuer"] = "test",
            ["JwtSettings:Audience"] = "test"
        }).Build();
        var sessionId = Guid.NewGuid();
        var expires = DateTime.UtcNow.AddMinutes(Impersonation.Minutes);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(new JwtTokenService(configuration).GenerateImpersonationToken(
            new User { Id = 55, TenantId = 7, FullName = "Viewed", Email = "viewed@example.test", Role = UserRole.Admin },
            // A tenant admin with nothing viewable must not be topped up from the role templates.
            new UserAccessContext(55, 7, [PlatformRoles.TenantAdmin], []),
            sessionId, 2, expires));

        jwt.Claims.Should().NotContain(c => c.Type == AuthSessionLimits.ClaimSessionId);
        jwt.Claims.Should().NotContain(c => c.Type == "permission");
        jwt.Claims.Should().NotContain(c => c.Type == "driver_id");
        jwt.Claims.Single(c => c.Type == Impersonation.SessionClaim).Value.Should().Be(sessionId.ToString("D"));
        jwt.Claims.Single(c => c.Type == Impersonation.ActorClaim).Value.Should().Be("2");
        jwt.Claims.Single(c => c.Type == "tenant_id").Value.Should().Be("7");
        jwt.ValidTo.Should().BeCloseTo(expires, TimeSpan.FromSeconds(2));
    }
}
