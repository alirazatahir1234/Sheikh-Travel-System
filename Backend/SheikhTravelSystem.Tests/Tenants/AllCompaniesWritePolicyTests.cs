using FluentAssertions;
using SheikhTravelSystem.Application.Common.Multitenancy;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>SG-06: "All companies" in the ERP header is read-only on the server too.</summary>
public class AllCompaniesWritePolicyTests
{
    [Theory]
    [InlineData("POST", "/api/vehicles")]
    [InlineData("PUT", "/api/drivers/12")]
    [InlineData("DELETE", "/api/trips/7")]
    [InlineData("PATCH", "/api/fleet/assignments/3")]
    [InlineData("POST", "/api/platform/branches")]      // company structure is company data
    [InlineData("POST", "/api/media/upload")]           // must not ride on the "/api/me" prefix
    public void AllScope_CompanyWrite_IsRejected(string method, string path)
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(
                canSwitchTenant: true, scopeHeader: "all", headerTenantId: null, method, path)
            .Should().BeTrue();
    }

    [Theory]
    [InlineData("GET", "/api/vehicles")]
    [InlineData("HEAD", "/api/vehicles")]
    [InlineData("OPTIONS", "/api/vehicles")]
    public void AllScope_Reads_AreAllowed(string method, string path)
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(true, "all", null, method, path).Should().BeFalse();
    }

    [Theory]
    [InlineData("/api/auth/logout")]
    [InlineData("/api/me")]
    [InlineData("/api/notifications/mark-all-read")]
    [InlineData("/api/ai/chat")]
    [InlineData("/api/platform/plans/4")]
    [InlineData("/api/platform/tenants/9/suspend")]
    public void AllScope_NonCompanyWrites_AreAllowed(string path)
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(true, "all", null, "POST", path).Should().BeFalse();
    }

    [Fact]
    public void ConcreteCompanyHeader_Wins_OverAllScope()
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(true, "all", headerTenantId: 5, "POST", "/api/vehicles")
            .Should().BeFalse();
    }

    [Fact]
    public void NonPlatformUser_IsNeverAffected()
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(false, "all", null, "POST", "/api/vehicles")
            .Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("company")]
    public void NoAllScopeHeader_IsNotAffected(string? header)
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(true, header, null, "POST", "/api/vehicles")
            .Should().BeFalse();
    }

    [Fact]
    public void AllScope_EndpointThatOptsIn_IsNotRejected()
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(
                true, "all", null, "POST", "/api/tenants/5/status", endpointAllowsAllScope: true)
            .Should().BeFalse();
    }

    [Fact]
    public void AllScope_SameTenantsWrite_WithoutOptIn_IsRejected_NoBlanketPrefix()
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(
                true, "all", null, "POST", "/api/tenants/5/status", endpointAllowsAllScope: false)
            .Should().BeTrue();
    }

    [Fact]
    public void AllScope_OwnCompanyWrite_UnderTenantsMe_IsRejected()
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(
                true, "all", null, "POST", "/api/tenants/me/x", endpointAllowsAllScope: false)
            .Should().BeTrue();
    }

    [Fact]
    public void ConcreteCompanyHeader_And_Get_StillPass_WithoutOptIn()
    {
        AllCompaniesWritePolicy.ShouldRejectWrite(true, "all", headerTenantId: 5, "POST", "/api/tenants/5/status")
            .Should().BeFalse();
        AllCompaniesWritePolicy.ShouldRejectWrite(true, "all", null, "GET", "/api/tenants/5")
            .Should().BeFalse();
    }

    [Fact]
    public void ScopeHeader_IsCaseInsensitive()
    {
        AllCompaniesWritePolicy.IsAllScope(" ALL ").Should().BeTrue();
    }
}
