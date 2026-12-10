using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Pins down the "which pipeline owns this event" matrix. One GPS event must never
/// produce two customer SMS with different wording, and the ERP ignition notification
/// must keep firing for unarmed vehicles (the common case).
/// </summary>
public class NotificationRouterTests
{
    // ─── Ignition ON ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("ignition_on")]
    [InlineData("ignitionon")]
    [InlineData("unauthorized_ignition")]
    public void Armed_vehicle_ignition_on_with_toggle_on_suppresses_ERP(string eventType)
    {
        NotificationRouter.EvaluateRule(
                eventType,
                isArmed: true,
                alertOnUnauthorizedIgnition: true,
                alertOnGeofenceExit: true,
                alertOnOffline: true)
            .Should().BeTrue("Guardian raises its own unauthorized-ignition alert on an armed vehicle");
    }

    [Theory]
    [InlineData("ignition_on")]
    [InlineData("ignitionon")]
    public void Disarmed_vehicle_ignition_on_lets_ERP_fire(string eventType)
    {
        NotificationRouter.EvaluateRule(
                eventType,
                isArmed: false,
                alertOnUnauthorizedIgnition: true,
                alertOnGeofenceExit: true,
                alertOnOffline: true)
            .Should().BeFalse("Guardian only fires for ignition on an armed vehicle; ERP handles the common case");
    }

    [Fact]
    public void Armed_vehicle_with_ignition_toggle_off_lets_ERP_fire()
    {
        NotificationRouter.EvaluateRule(
                "ignition_on",
                isArmed: true,
                alertOnUnauthorizedIgnition: false, // tenant/admin disabled Guardian's ignition alert
                alertOnGeofenceExit: true,
                alertOnOffline: true)
            .Should().BeFalse("Guardian is off for this event; ERP must still notify");
    }

    // ─── Ignition OFF (never suppressed — Guardian only uses it to schedule auto-arm) ───

    [Theory]
    [InlineData("ignition_off")]
    [InlineData("ignitionoff")]
    public void Ignition_off_is_never_suppressed_even_on_armed_vehicle(string eventType)
    {
        NotificationRouter.EvaluateRule(
                eventType,
                isArmed: true,
                alertOnUnauthorizedIgnition: true,
                alertOnGeofenceExit: true,
                alertOnOffline: true)
            .Should().BeFalse("Guardian uses ignition_off only to schedule auto-arm, never to notify");
    }

    // ─── Geofence exit ───────────────────────────────────────────────────────

    [Theory]
    [InlineData("geofence_exit")]
    [InlineData("geofenceexit")]
    [InlineData("parking_geofence_exit")]
    public void Armed_vehicle_geofence_exit_with_toggle_on_suppresses_ERP(string eventType)
    {
        NotificationRouter.EvaluateRule(
                eventType, isArmed: true,
                alertOnUnauthorizedIgnition: true,
                alertOnGeofenceExit: true,
                alertOnOffline: true)
            .Should().BeTrue();
    }

    [Fact]
    public void Disarmed_vehicle_geofence_exit_lets_ERP_fire()
    {
        NotificationRouter.EvaluateRule(
                "geofence_exit", isArmed: false,
                alertOnUnauthorizedIgnition: true,
                alertOnGeofenceExit: true,
                alertOnOffline: true)
            .Should().BeFalse();
    }

    // ─── Vehicle offline ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("vehicle_offline")]
    [InlineData("device_offline")]
    [InlineData("gps_offline")]
    [InlineData("deviceoffline")]
    [InlineData("offline")]
    public void Armed_vehicle_offline_with_toggle_on_suppresses_ERP(string eventType)
    {
        NotificationRouter.EvaluateRule(
                eventType, isArmed: true,
                alertOnUnauthorizedIgnition: true,
                alertOnGeofenceExit: true,
                alertOnOffline: true)
            .Should().BeTrue();
    }

    [Fact]
    public void Armed_vehicle_offline_with_toggle_off_lets_ERP_fire()
    {
        NotificationRouter.EvaluateRule(
                "vehicle_offline", isArmed: true,
                alertOnUnauthorizedIgnition: true,
                alertOnGeofenceExit: true,
                alertOnOffline: false)
            .Should().BeFalse();
    }

    // ─── Events Guardian never touches — ERP always wins ───────────────────

    [Theory]
    [InlineData("harsh_braking")]
    [InlineData("sos")]
    [InlineData("speed_exceeded")]
    [InlineData("fleet_anomaly")]
    [InlineData("driver_fatigue")]
    [InlineData("vehicle_document_expiry")]
    [InlineData("trip_started")]
    public void ERP_only_events_are_never_suppressed(string eventType)
    {
        NotificationRouter.EvaluateRule(
                eventType, isArmed: true,
                alertOnUnauthorizedIgnition: true,
                alertOnGeofenceExit: true,
                alertOnOffline: true)
            .Should().BeFalse();
        CouldGuardianHandle(eventType).Should().BeFalse();
    }

    // ─── CouldGuardianHandle fast-reject ───────────────────────────────────

    [Theory]
    [InlineData("ignition_on", true)]
    [InlineData("ignition_off", true)]
    [InlineData("geofence_exit", true)]
    [InlineData("vehicle_offline", true)]
    [InlineData("harsh_braking", false)]
    [InlineData("sos", false)]
    [InlineData("", false)]
    public void CouldGuardianHandle_is_the_short_circuit_set(string eventType, bool expected)
        => CouldGuardianHandle(eventType).Should().Be(expected);

    private static bool CouldGuardianHandle(string e) => NotificationRouter.CouldGuardianHandle(e);
}
