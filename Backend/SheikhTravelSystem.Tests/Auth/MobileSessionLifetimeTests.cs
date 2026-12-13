using FluentAssertions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Auth.Commands;

namespace SheikhTravelSystem.Tests.Auth;

/// <summary>
/// Phones stay signed in: mobile / driver sessions get the long, sliding refresh lifetime;
/// the web ERP keeps its 7 days.
/// </summary>
public class MobileSessionLifetimeTests
{
    [Theory]
    [InlineData("mobile", "mobile")]
    [InlineData("MOBILE", "mobile")]
    [InlineData(" mobile ", "mobile")]
    [InlineData("driver", "driver")]
    [InlineData("web", null)]
    [InlineData("anything", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizeClientKind_accepts_only_known_phone_kinds(string? header, string? expected)
    {
        AuthSessionLimits.NormalizeClientKind(header).Should().Be(expected);
    }

    [Fact]
    public void Mobile_and_driver_get_the_mobile_lifetime_web_keeps_its_own()
    {
        AuthSessionLimits.RefreshDaysFor("mobile", "7", "90").Should().Be(90);
        AuthSessionLimits.RefreshDaysFor("driver", "7", "90").Should().Be(90);
        AuthSessionLimits.RefreshDaysFor("web", "7", "90").Should().Be(7);
        AuthSessionLimits.RefreshDaysFor(null, "7", "90").Should().Be(7);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1000")]
    public void Missing_or_invalid_config_falls_back_to_safe_defaults(string? raw)
    {
        AuthSessionLimits.RefreshDaysFor("mobile", raw, raw)
            .Should().Be(AuthSessionLimits.DefaultMobileRefreshDays);
        AuthSessionLimits.RefreshDaysFor("web", raw, raw)
            .Should().Be(AuthSessionLimits.DefaultWebRefreshDays);
    }

    [Fact]
    public void Commands_carry_the_client_kind_and_stay_backward_compatible()
    {
        new RefreshTokenCommand("t").ClientKind.Should().BeNull();
        new RefreshTokenCommand("t", "mobile").ClientKind.Should().Be("mobile");
        new LoginCommand("a@b.c", "p").ClientKind.Should().BeNull();
        new LoginCommand("a@b.c", "p", null, "mobile").ClientKind.Should().Be("mobile");
    }
}
