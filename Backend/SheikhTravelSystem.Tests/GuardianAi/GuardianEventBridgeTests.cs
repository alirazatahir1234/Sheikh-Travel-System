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
}
