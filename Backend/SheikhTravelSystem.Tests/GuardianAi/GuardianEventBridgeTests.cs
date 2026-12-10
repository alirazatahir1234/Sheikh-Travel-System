using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianEventBridgeTests
{
    [Theory]
    [InlineData("ignition_on", "unauthorized_ignition")]
    [InlineData("powerCut", "power_disconnection")]
    [InlineData("tampering", "device_tamper")]
    [InlineData("geofenceExit", "geofence_exit")]
    [InlineData("deviceOffline", "device_offline")]
    [InlineData("lowBattery", "low_backup_battery")]
    // Spellings GpsAlertWriter actually stores (TraccarAlertEventMapper output).
    [InlineData("vehicle_offline", "device_offline")]
    [InlineData("offline", "device_offline")]
    [InlineData("power_cut", "power_disconnection")]
    [InlineData("gps_lost", "gps_signal_loss")]
    [InlineData("low_battery", "low_backup_battery")]
    [InlineData("tamper", "device_tamper")]
    [InlineData("tow", "towing")]
    [InlineData("geofence_exit", "geofence_exit")]
    [InlineData("parking_geofence_exit", "parking_geofence_exit")]
    [InlineData("ignition_off", "ignition_off")]
    [InlineData("ignitionOff", "ignition_off")]
    [InlineData("alarm", null)]
    [InlineData("overspeed", null)]
    [InlineData("unknown_event", null)]
    public void MapGpsAlertToGuardianEventType_MapsExpectedTypes(string input, string? expected)
    {
        GuardianEventBridge.MapGpsAlertToGuardianEventType(input).Should().Be(expected);
    }

    [Fact]
    public void IsEnabledForProfile_RespectsVehicleSwitches()
    {
        var powerCutOff = new GuardianProfileSwitches(true, true, false, true, true, true);

        GuardianEventBridge.IsEnabledForProfile("power_disconnection", powerCutOff).Should().BeFalse();
        GuardianEventBridge.IsEnabledForProfile("unauthorized_ignition", powerCutOff).Should().BeTrue();
        GuardianEventBridge.IsEnabledForProfile("towing", powerCutOff).Should().BeTrue();
    }

    [Theory]
    [InlineData("unauthorized_ignition", true)]
    [InlineData("power_disconnection", false)]
    [InlineData("device_tamper", false)]
    [InlineData("towing", false)]
    [InlineData("geofence_exit", false)]
    [InlineData("device_offline", false)]
    [InlineData("gps_signal_loss", false)]
    [InlineData("low_backup_battery", false)]
    public void RequiresArmOrAfterHours_OnlyGatesIgnitionAlerts(string guardianEventType, bool expected)
    {
        GuardianEventBridge.RequiresArmOrAfterHours(guardianEventType).Should().Be(expected);
    }
}
