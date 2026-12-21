using FluentAssertions;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// Pins the Fleet Alerts write guard: no tenant → 409 (ConflictException), not 500.
/// Mirrors the /platform/tenants and company-switch rule that writes refuse the
/// "All companies" header state instead of silently targeting one company.
/// </summary>
public class SimAlertTenantGuardTests
{
    [Fact]
    public void RequireTenantForWrite_returns_tenant_id_when_a_tenant_is_set()
    {
        var ctx = new FakeTenantContext(tenantId: 42, isBypass: false);

        SimAlertWriteGuard.RequireTenantForWrite(ctx, "saving a notification rule")
            .Should().Be(42);
    }

    [Fact]
    public void RequireTenantForWrite_throws_Conflict_when_no_tenant_is_picked()
    {
        var ctx = new FakeTenantContext(tenantId: null, isBypass: false);

        Action act = () => SimAlertWriteGuard.RequireTenantForWrite(ctx, "saving a notification rule");

        act.Should().Throw<ConflictException>()
            .WithMessage("*Pick a company*");
    }

    [Fact]
    public void RequireTenantForWrite_throws_Conflict_when_in_cross_tenant_bypass()
    {
        // All-companies mode: tenantId may be ambiently set, but writes must still 409.
        var ctx = new FakeTenantContext(tenantId: 42, isBypass: true);

        Action act = () => SimAlertWriteGuard.RequireTenantForWrite(ctx, "adding a contact");

        act.Should().Throw<ConflictException>()
            .WithMessage("*Pick a company*");
    }

    private sealed class FakeTenantContext(int? tenantId, bool isBypass) : ITenantContext
    {
        public int? TenantId { get; private set; } = tenantId;
        public string? TenantSlug { get; private set; }
        public bool IsCrossTenantBypass { get; private set; } = isBypass;

        public void SetTenant(int t, string? slug = null) { TenantId = t; TenantSlug = slug; }
        public void SetCrossTenantBypass(bool enabled) => IsCrossTenantBypass = enabled;
        public int GetRequiredTenantId() => TenantId
            ?? throw new InvalidOperationException("no tenant");
    }
}
