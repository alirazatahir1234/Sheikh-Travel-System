using FluentAssertions;
using SheikhTravelSystem.Application.Features.DriverApp.Commands;
using Xunit;

namespace SheikhTravelSystem.Tests.DriverApp;

public class DriverLoginCommandValidatorTests
{
    private readonly DriverLoginCommandValidator _login = new();
    private readonly DriverForgotPasswordCommandValidator _forgot = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("acme-transport")]
    public void Login_without_or_with_a_normal_company_code_is_valid(string? code)
        => _login.Validate(new DriverLoginCommand("03001234567", "pw", code)).IsValid.Should().BeTrue();

    [Fact]
    public void Login_with_a_company_code_over_100_characters_is_invalid()
        => _login.Validate(new DriverLoginCommand("03001234567", "pw", new string('a', 101))).IsValid.Should().BeFalse();

    [Theory]
    [InlineData("", "pw")]
    [InlineData("03001234567", "")]
    public void Login_needs_a_phone_and_a_password(string phone, string password)
        => _login.Validate(new DriverLoginCommand(phone, password)).IsValid.Should().BeFalse();

    [Fact]
    public void Login_with_a_phone_over_30_characters_is_invalid()
        => _login.Validate(new DriverLoginCommand(new string('3', 31), "pw")).IsValid.Should().BeFalse();

    [Fact]
    public void Forgot_password_accepts_an_optional_company_code_up_to_100_characters()
    {
        _forgot.Validate(new DriverForgotPasswordCommand("03001234567")).IsValid.Should().BeTrue();
        _forgot.Validate(new DriverForgotPasswordCommand("03001234567", "acme")).IsValid.Should().BeTrue();
        _forgot.Validate(new DriverForgotPasswordCommand("03001234567", new string('a', 101))).IsValid.Should().BeFalse();
    }
}
