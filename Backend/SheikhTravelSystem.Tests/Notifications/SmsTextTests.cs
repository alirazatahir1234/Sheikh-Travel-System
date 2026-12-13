using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

public class SmsTextTests
{
    [Fact]
    public void Compose_PutsTheTitleAboveAPlainMessage()
        => SmsText.Compose("Ignition ON", "Vehicle LEB-8825: ignition / ACC turned ON.")
            .Should().Be("Ignition ON\nVehicle LEB-8825: ignition / ACC turned ON.");

    [Fact]
    public void Compose_SendsABrandedMessageAsItIs()
        => SmsText.Compose("Ignition ON", "SheikhGo: LEB-8825 Ignition ON 14:32 12-Dec.")
            .Should().Be("SheikhGo: LEB-8825 Ignition ON 14:32 12-Dec.");

    [Fact]
    public void Compose_UsesTheTitleWhenThereIsNoMessage()
        => SmsText.Compose("Ignition ON", "  ").Should().Be("Ignition ON");

    [Fact]
    public void ToPlainPunctuation_KeepsTheSmsInTheGsmAlphabet()
    {
        var text = SmsText.ToPlainPunctuation("Driver’s car — exited “Office”… → north");
        text.Should().Be("Driver's car - exited \"Office\"... -> north");
        SmsText.IsGsm(text).Should().BeTrue();
    }

    [Fact]
    public void CountSegments_OnePlainSmsHolds160Characters()
    {
        SmsText.CountSegments(new string('a', 160)).Should().Be(1);
        SmsText.CountSegments(new string('a', 161)).Should().Be(2);
        SmsText.CountSegments(new string('a', 306)).Should().Be(2);
        SmsText.CountSegments(new string('a', 307)).Should().Be(3);
    }

    [Fact]
    public void CountSegments_OneUrduCharacterMakesIt70PerSms()
    {
        var urdu = "گاڑی" + new string('a', 66); // 70 characters
        SmsText.IsGsm(urdu).Should().BeFalse();
        SmsText.CountSegments(urdu).Should().Be(1);
        SmsText.CountSegments(urdu + "a").Should().Be(2);
    }

    [Fact]
    public void CountSegments_BracketsTakeTwoSlots()
        => SmsText.CountSegments(new string('[', 81)).Should().Be(2);
}
