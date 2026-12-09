using FluentAssertions;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianArmingModesTests
{
    [Theory]
    [InlineData("Automatic", true)]
    [InlineData("ManualArmed", true)]
    [InlineData("ManualDisarmed", true)]
    [InlineData("automatic", false)]
    [InlineData("Manual", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValid_AcceptsOnlyCanonicalValues(string? value, bool expected)
    {
        GuardianArmingModes.IsValid(value).Should().Be(expected);
    }

    [Theory]
    [InlineData("Automatic", "Automatic")]
    [InlineData("ManualArmed", "ManualArmed")]
    [InlineData("ManualDisarmed", "ManualDisarmed")]
    [InlineData("automatic", "ManualDisarmed")]
    [InlineData(null, "ManualDisarmed")]
    [InlineData("", "ManualDisarmed")]
    [InlineData("TheftMode", "ManualDisarmed")]
    public void Normalize_FallsBackToManualDisarmed(string? input, string expected)
    {
        GuardianArmingModes.Normalize(input).Should().Be(expected);
    }

    [Fact]
    public void Normalize_UsesExplicitFallback()
    {
        GuardianArmingModes.Normalize("Bogus", fallback: GuardianArmingModes.ManualArmed)
            .Should().Be(GuardianArmingModes.ManualArmed);
    }
}
