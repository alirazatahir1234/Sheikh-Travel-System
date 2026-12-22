using FluentAssertions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Auth.Commands;
using SheikhTravelSystem.Application.Features.Users.Commands;

namespace SheikhTravelSystem.Tests.Auth;

/// <summary>
/// QA R3-SEC-04: the ERP states the password rule next to every "new password" field
/// (Frontend/sheikhgo-erp/src/app/core/auth/password-policy.ts: floor 6, default minimum 8).
/// If one of these numbers changes here, change that file in the same branch.
/// </summary>
public class PasswordPolicyHintTests
{
    private const int FloorStatedInErp = 6;
    private const string DefaultMinimumStatedInErp = "8";

    [Fact]
    public void Default_company_minimum_length_is_the_one_the_ERP_states()
    {
        var seed = SecurityPolicyRegistrySeed.All.Single(p => p.PolicyKey == SecurityPolicyKeys.PasswordMinLength);

        seed.DefaultValue.Should().Be(DefaultMinimumStatedInErp);
    }

    [Fact]
    public void Reset_password_floor_is_the_one_the_ERP_states()
    {
        var validator = new ResetPasswordWithTokenCommandValidator();

        validator.Validate(new ResetPasswordWithTokenCommand("token", new string('a', FloorStatedInErp - 1)))
            .IsValid.Should().BeFalse();
        validator.Validate(new ResetPasswordWithTokenCommand("token", new string('a', FloorStatedInErp)))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public void Change_password_floor_is_the_one_the_ERP_states()
    {
        var validator = new ChangePasswordCommandValidator();

        validator.Validate(new ChangePasswordCommand(1, "current-one", new string('a', FloorStatedInErp - 1)))
            .IsValid.Should().BeFalse();
        validator.Validate(new ChangePasswordCommand(1, "current-one", new string('a', FloorStatedInErp)))
            .IsValid.Should().BeTrue();
    }
}
