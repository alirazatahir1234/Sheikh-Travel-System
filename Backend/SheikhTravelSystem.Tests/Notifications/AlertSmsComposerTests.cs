using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

public class AlertSmsComposerTests
{
    private static readonly DateTime At = new(2026, 12, 12, 14, 32, 0);

    [Fact]
    public void Compose_TellsPlateEventTimePlaceDriverAndMapLinkInOneSms()
    {
        var sms = AlertSmsComposer.Compose(new AlertSmsFacts(
            "LEB-8825", "Ignition ON", At,
            Place: "Model Town, Lahore, Punjab, Pakistan",
            DriverName: "Ali",
            Latitude: 31.48123, Longitude: 74.32061));

        sms.Should().Be(
            "SheikhGo: LEB-8825 Ignition ON 14:32 12-Dec. Near Model Town, Lahore. Driver Ali. https://maps.google.com/?q=31.4812,74.3206");
        sms.Length.Should().BeLessOrEqualTo(160);
        SmsText.IsComplete(sms).Should().BeTrue("the sender must send it as it is, without a title line above it");
    }

    [Fact]
    public void Compose_NamesTheZoneForAGeofenceCrossing()
    {
        var sms = AlertSmsComposer.Compose(new AlertSmsFacts(
            "LEB-8825", "EXITED \"Office Zone\"", At, DriverName: "Ali", SpeedKmh: 42,
            Latitude: 31.48, Longitude: 74.32));

        sms.Should().StartWith("SheikhGo: LEB-8825 EXITED \"Office Zone\" 14:32 12-Dec.");
        sms.Should().Contain("Driver Ali.").And.Contain("42 km/h.").And.EndWith("https://maps.google.com/?q=31.48,74.32");
    }

    [Fact]
    public void Compose_WithOnlyThePlateAndTheEvent_StillSaysWhatAndWhen()
        => AlertSmsComposer.Compose(new AlertSmsFacts("LEB-8825", "Ignition OFF.", At))
            .Should().Be("SheikhGo: LEB-8825 Ignition OFF 14:32 12-Dec.");

    [Fact]
    public void Compose_NeverGoesOverOneSms_AndDropsTheLeastUsefulPartsFirst()
    {
        var sms = AlertSmsComposer.Compose(new AlertSmsFacts(
            "LEB-8825",
            "drove 96 km/h inside Main Warehouse North Gate Loading Area (limit 40 km/h)",
            At,
            Place: "Plot 14, Sundar Industrial Estate, Raiwind Road, Lahore",
            DriverName: "Muhammad Abdullah Khan Niazi",
            SpeedKmh: 96,
            Latitude: 31.2811, Longitude: 74.1612));

        sms.Length.Should().BeLessOrEqualTo(160);
        sms.Should().StartWith("SheikhGo: LEB-8825 drove 96 km/h inside Main Warehouse");
        sms.Should().Contain("14:32 12-Dec.");
        sms.Should().Contain("https://maps.google.com/?q=31.2811,74.1612", "the map link is kept before the place, driver and speed");
    }

    [Fact]
    public void Compose_CutsAVeryLongEventInsteadOfLosingTheTime()
    {
        var sms = AlertSmsComposer.Compose(new AlertSmsFacts("LEB-8825", new string('x', 300), At));

        sms.Length.Should().BeLessOrEqualTo(160);
        sms.Should().EndWith(".. 14:32 12-Dec.");
    }

    [Fact]
    public void Compose_LeavesOutAMapLinkForATrackerWithNoFix()
        => AlertSmsComposer.Compose(new AlertSmsFacts("LEB-8825", "POWER CUT", At, Latitude: 0, Longitude: 0))
            .Should().NotContain("maps.google.com");

    [Fact]
    public void Compose_UsesPlainPunctuationSoItStaysOneSms()
    {
        var sms = AlertSmsComposer.Compose(new AlertSmsFacts("LEB-8825", "EXITED “Office” — gate", At));

        SmsText.IsGsm(sms).Should().BeTrue();
        sms.Should().Contain("EXITED \"Office\" - gate");
    }

    [Fact]
    public void Compose_AVehicleWithNoPlateIsStillNamed()
        => AlertSmsComposer.Compose(new AlertSmsFacts("  ", "Ignition ON", At))
            .Should().Be("SheikhGo: Vehicle Ignition ON 14:32 12-Dec.");
}
