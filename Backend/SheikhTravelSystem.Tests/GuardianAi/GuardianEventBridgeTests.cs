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
    [InlineData("unknown_event", null)]
    public void MapGpsAlertToGuardianEventType_MapsExpectedTypes(string input, string? expected)
    {
        GuardianEventBridge.MapGpsAlertToGuardianEventType(input).Should().Be(expected);
    }
}
