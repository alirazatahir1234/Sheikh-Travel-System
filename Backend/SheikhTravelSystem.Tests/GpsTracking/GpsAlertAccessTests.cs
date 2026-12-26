using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class GpsAlertAccessTests
{
    // The owner / fleet manager / GPS operator used to miss security, GPS-signal-health and
    // after-hours geofence alerts because their whitelist in GpsAlertAccess only covered
    // network loss (offline) and the plain geofence_enter/geofence_exit events.
    // These tests guard against that regression.

    [Theory]
    [InlineData("OWNER")]
    [InlineData("FLEET_MANAGER")]
    [InlineData("GPS_OPERATOR")]
    public void Operational_role_sees_security_alerts(string role)
    {
        var allowed = ReflectInvoke(role);
        allowed.Should().Contain(new[]
        {
            "tamper", "tampered", "tampering",
            "unauthorized_movement", "unauthorized_ignition",
            "panic", "sos", "tow"
        });
    }

    [Theory]
    [InlineData("OWNER")]
    [InlineData("FLEET_MANAGER")]
    [InlineData("GPS_OPERATOR")]
    public void Operational_role_sees_gps_signal_health_alerts(string role)
    {
        var allowed = ReflectInvoke(role);
        allowed.Should().Contain(new[]
        {
            "gps_lost", "gps_signal_loss", "gps_unreliable",
            "gps_not_fixed", "gps_spoofing_anomaly"
        });
    }

    [Theory]
    [InlineData("OWNER")]
    [InlineData("FLEET_MANAGER")]
    [InlineData("GPS_OPERATOR")]
    public void Operational_role_sees_geofence_after_hours_and_dwell_alerts(string role)
    {
        var allowed = ReflectInvoke(role);
        allowed.Should().Contain(new[]
        {
            "geofence_after_hours_exit", "after_hours_exit", "after_hours",
            "geofence_not_arrived", "not_arrived",
            "geofence_dwell", "dwell", "geofence_idle", "geofence_overspeed",
            "route_deviation"
        });
    }

    [Theory]
    [InlineData("OWNER")]
    [InlineData("FLEET_MANAGER")]
    [InlineData("GPS_OPERATOR")]
    public void Operational_role_sees_battery_and_power_alerts(string role)
    {
        var allowed = ReflectInvoke(role);
        allowed.Should().Contain(new[]
        {
            "power_cut", "low_battery",
            "battery", "battery_alert", "disconnected"
        });
    }

    [Theory]
    [InlineData("OWNER")]
    [InlineData("FLEET_MANAGER")]
    [InlineData("GPS_OPERATOR")]
    public void Operational_role_sees_fuel_and_maintenance_alerts(string role)
    {
        var allowed = ReflectInvoke(role);
        allowed.Should().Contain(new[]
        {
            "fuel_theft", "fuel_fraud", "fuel_station_stop",
            "engine_fault", "maintenance_due",
            "inspection_failed", "inspection_required"
        });
    }

    [Fact]
    public void Dispatcher_whitelist_is_unchanged()
    {
        var allowed = ReflectInvoke("DISPATCHER");
        allowed.Should().Contain(new[] { "eta_delay", "booking_cancellation", "driver_late" });
        // Dispatcher is not an operational monitor; should still NOT see device-security events.
        allowed.Should().NotContain(new[] { "tamper", "gps_lost", "sos" });
    }

    [Fact]
    public void Driver_whitelist_is_unchanged()
    {
        var allowed = ReflectInvoke("DRIVER");
        allowed.Should().Contain(new[] { "trip_assigned", "seatbelt", "rest_time" });
        allowed.Should().NotContain(new[] { "tamper", "sos", "offline" });
    }

    [Fact]
    public void Driver_manager_whitelist_is_unchanged()
    {
        var allowed = ReflectInvoke("DRIVER_MANAGER");
        allowed.Should().Contain(new[] { "driver_late", "driver_absent", "training_due" });
        allowed.Should().NotContain(new[] { "tamper", "gps_lost", "sos" });
    }

    [Fact]
    public void Tenant_admin_and_super_admin_see_everything()
    {
        AccessInvoke("TENANT_ADMIN").Should().BeNull();
        AccessInvoke("SUPER_ADMIN").Should().BeNull();
    }

    [Fact]
    public void Multi_role_merge_falls_through_for_tenant_admin()
    {
        // A user that is both DRIVER and TENANT_ADMIN sees all alerts (admin wins).
        MergedForRoles("DRIVER", "TENANT_ADMIN").Should().BeNull();
    }

    [Fact]
    public void Multi_role_merge_unions_whitelists()
    {
        var merged = MergedForRoles("DRIVER", "OWNER");
        merged.Should().NotBeNull();
        merged!.Should().Contain("tamper");          // owner
        merged.Should().Contain("rest_time");        // driver
    }

    [Fact]
    public void Owner_and_fleet_manager_and_gps_operator_share_the_same_whitelist()
    {
        var owner = ReflectInvoke("OWNER");
        var fleet = ReflectInvoke("FLEET_MANAGER");
        var ops = ReflectInvoke("GPS_OPERATOR");
        owner.Should().BeEquivalentTo(fleet);
        owner.Should().BeEquivalentTo(ops);
    }

    [Fact]
    public void Unknown_role_returns_null_without_opening_anything()
    {
        AccessInvoke("UNKNOWN_ROLE").Should().BeNull();
        AccessInvoke(null).Should().BeNull();
        AccessInvoke("").Should().BeNull();
    }

    private static IReadOnlyCollection<string> ReflectInvoke(string role)
    {
        var result = AccessInvoke(role);
        result.Should().NotBeNull();
        return result!;
    }

    private static IReadOnlyCollection<string>? AccessInvoke(string? role) =>
        GpsAlertAccess.AllowedEventTypes(role);

    private static IReadOnlyCollection<string>? MergedForRoles(params string[] roles) =>
        GpsAlertAccess.AllowedEventTypesForRoles(roles);
}
