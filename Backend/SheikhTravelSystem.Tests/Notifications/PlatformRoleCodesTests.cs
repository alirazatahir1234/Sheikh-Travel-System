using FluentAssertions;
using SheikhTravelSystem.Application.Common.Security;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Locks in the shared role-code catalogue that both NotificationRecipientResolver and
/// NotificationHub use. A drift between either consumer and this constant would reintroduce
/// the "notifications never arrive for OWNER-only tenants" bug the branch is fixing.
/// </summary>
public class PlatformRoleCodesTests
{
    [Fact]
    public void Admin_includes_OWNER_because_every_tenant_is_seeded_with_it()
    {
        PlatformRoleCodes.Admin.Should().Contain("OWNER");
    }

    [Fact]
    public void Admin_covers_the_canonical_super_admin_and_tenant_admin_codes()
    {
        PlatformRoleCodes.Admin.Should().Contain(new[]
        {
            "SUPER_ADMIN", "TENANT_ADMIN", "OWNER", "FLEET_MANAGER", "DRIVER_MANAGER"
        });
    }

    [Fact]
    public void Dispatcher_covers_ops_desk_codes()
    {
        PlatformRoleCodes.Dispatcher.Should().Contain(new[] { "DISPATCHER", "GPS_OPERATOR" });
    }

    [Fact]
    public void DispatcherGroupMembership_is_case_insensitive()
    {
        PlatformRoleCodes.DispatcherGroupMembership.Contains("owner").Should().BeTrue();
        PlatformRoleCodes.DispatcherGroupMembership.Contains("OWNER").Should().BeTrue();
        PlatformRoleCodes.DispatcherGroupMembership.Contains("Owner").Should().BeTrue();
    }

    [Fact]
    public void DispatcherGroupMembership_includes_both_admin_and_dispatcher_codes()
    {
        // Admin codes
        PlatformRoleCodes.DispatcherGroupMembership.Contains("SUPER_ADMIN").Should().BeTrue();
        PlatformRoleCodes.DispatcherGroupMembership.Contains("TENANT_ADMIN").Should().BeTrue();
        PlatformRoleCodes.DispatcherGroupMembership.Contains("OWNER").Should().BeTrue();
        PlatformRoleCodes.DispatcherGroupMembership.Contains("FLEET_MANAGER").Should().BeTrue();
        PlatformRoleCodes.DispatcherGroupMembership.Contains("DRIVER_MANAGER").Should().BeTrue();
        // Dispatcher codes
        PlatformRoleCodes.DispatcherGroupMembership.Contains("DISPATCHER").Should().BeTrue();
        PlatformRoleCodes.DispatcherGroupMembership.Contains("GPS_OPERATOR").Should().BeTrue();
    }

    [Fact]
    public void DispatcherGroupMembership_excludes_driver_only_role()
    {
        PlatformRoleCodes.DispatcherGroupMembership.Contains("DRIVER").Should().BeFalse();
        PlatformRoleCodes.DispatcherGroupMembership.Contains("ACCOUNTANT").Should().BeFalse();
    }
}
