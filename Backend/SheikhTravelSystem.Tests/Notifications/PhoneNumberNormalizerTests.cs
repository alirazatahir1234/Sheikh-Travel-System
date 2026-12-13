using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Tests.Notifications;

public class PhoneNumberNormalizerTests
{
    [Theory]
    [InlineData("03012345678", "+923012345678")]
    [InlineData("0301 2345678", "+923012345678")]
    [InlineData("0301-234-5678", "+923012345678")]
    [InlineData("3012345678", "+923012345678")]
    [InlineData("923012345678", "+923012345678")]
    [InlineData("+923012345678", "+923012345678")]
    [InlineData("+92 301 2345678", "+923012345678")]
    [InlineData("00923012345678", "+923012345678")]
    [InlineData(" (0301) 2345678 ", "+923012345678")]
    public void ToE164_ReadsEveryWayAPakistaniNumberIsTyped(string typed, string expected)
        => PhoneNumberNormalizer.ToE164(typed).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("0301-CALL-ME")]
    [InlineData("12345")]
    [InlineData("030123456")]          // one digit short
    [InlineData("030123456789")]       // one digit too many
    [InlineData("+9230123456")]        // country code with a short number
    [InlineData("+1234567890123456")]  // longer than any phone number
    public void ToE164_RejectsWhatIsNotAPhoneNumber(string? typed)
        => PhoneNumberNormalizer.ToE164(typed).Should().BeNull();

    [Fact]
    public void ToE164_KeepsAForeignNumberThatCarriesItsCountryCode()
        => PhoneNumberNormalizer.ToE164("+971501234567").Should().Be("+971501234567");

    [Fact]
    public void ToE164_UsesTheGivenCountryForANationalNumber()
        => PhoneNumberNormalizer.ToE164("0501234567", "971").Should().Be("+971501234567");

    [Fact]
    public void ToE164_SameNumberTypedTwoWaysIsOneRecipient()
        => PhoneNumberNormalizer.ToE164("0301 2345678")
            .Should().Be(PhoneNumberNormalizer.ToE164("+92-301-2345678"));

    [Theory]
    [InlineData("E164", "+923012345678")]
    [InlineData(null, "+923012345678")]
    [InlineData("Digits", "923012345678")]
    [InlineData("Local", "03012345678")]
    public void Format_WritesTheNumberTheWayTheGatewayWantsIt(string? format, string expected)
        => PhoneNumberNormalizer.Format("+923012345678", format).Should().Be(expected);

    [Theory]
    [InlineData("+923012345678", "***678")]
    [InlineData("03", "***")]
    [InlineData(null, "***")]
    public void Mask_ShowsOnlyTheLastThreeDigits(string? phone, string expected)
        => PhoneNumberNormalizer.Mask(phone).Should().Be(expected);
}
