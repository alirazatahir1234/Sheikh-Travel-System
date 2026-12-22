using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Auth.Commands;
using SheikhTravelSystem.Application.Features.DriverApp.Commands;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Tests.Auth;

/// <summary>
/// QA R3-SEC-03: what the sign-in endpoint gives away. An unknown account and a wrong password
/// must be indistinguishable (same message, same password-hash work), and a locked account must
/// be told how long to wait in words a person in any time zone reads correctly.
/// </summary>
public class LoginCommandHandlerSecurityTests
{
    private const string Email = "someone@example.test";
    private const string Password = "not-the-password";

    private readonly Mock<IAuthRepository> _authRepository = new();
    private readonly Mock<IPasswordHasher> _passwordHasher = new();
    private readonly Mock<ISecurityEngine> _securityEngine = new();
    private readonly Mock<IAuditEngine> _auditEngine = new();

    private LoginCommandHandler CreateHandler() => new(
        _authRepository.Object,
        _passwordHasher.Object,
        Mock.Of<IJwtTokenService>(),
        Mock.Of<IAuthSessionService>(),
        Mock.Of<IUserAccessService>(),
        Mock.Of<IUserPresenceService>(),
        _securityEngine.Object,
        _auditEngine.Object,
        Mock.Of<IPlatformRepository>(),
        Mock.Of<IEntitlementService>(),
        new ConfigurationBuilder().Build(),
        NullLogger<LoginCommandHandler>.Instance);

    private static AuthLoginUser ExistingUser(DateTime? lockoutEndUtc = null) => new(
        Id: 7,
        TenantId: 3,
        FullName: "Some One",
        Email: Email,
        PasswordHash: "stored-hash",
        Phone: "",
        Role: UserRole.Admin,
        IsActive: true,
        RefreshToken: null,
        RefreshTokenExpiryTime: null,
        CreatedAt: DateTime.UtcNow.AddDays(-30),
        UpdatedAt: null,
        IsDeleted: false,
        FailedLoginAttempts: 0,
        LockoutEndUtc: lockoutEndUtc,
        PasswordChangedAt: null);

    private void GivenAccount(AuthLoginUser? user)
    {
        _authRepository
            .Setup(r => r.FindActiveUserByEmailOrPhoneAsync(Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _securityEngine
            .Setup(s => s.GetEffectiveMapAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string>());
        _securityEngine
            .Setup(s => s.IsClientIpAllowed(It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<string>()))
            .Returns(true);
    }

    [Fact]
    public async Task Unknown_account_still_spends_one_password_check()
    {
        GivenAccount(null);

        var result = await CreateHandler().Handle(new LoginCommand(Email, Password), CancellationToken.None);

        result.Success.Should().BeFalse();
        // Without this check the answer for an unknown email comes back a whole bcrypt round
        // sooner than for a real one, which tells an attacker which emails have accounts.
        _passwordHasher.Verify(
            h => h.Verify(Password, DriverLoginCommandHandler.DummyPasswordHash), Times.Once);
        _passwordHasher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Unknown_account_is_refused_even_if_the_hasher_throws()
    {
        GivenAccount(null);
        _passwordHasher
            .Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>()))
            .Throws(new InvalidOperationException("bad salt"));

        var result = await CreateHandler().Handle(new LoginCommand(Email, Password), CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Message.Should().Be("Invalid email or password.");
    }

    [Fact]
    public async Task Unknown_account_and_wrong_password_get_the_same_answer()
    {
        GivenAccount(null);
        var unknown = await CreateHandler().Handle(new LoginCommand(Email, Password), CancellationToken.None);

        GivenAccount(ExistingUser());
        _passwordHasher.Setup(h => h.Verify(Password, "stored-hash")).Returns(false);
        var wrongPassword = await CreateHandler().Handle(new LoginCommand(Email, Password), CancellationToken.None);

        unknown.Success.Should().BeFalse();
        wrongPassword.Success.Should().BeFalse();
        wrongPassword.Message.Should().Be(unknown.Message);
        wrongPassword.Code.Should().Be(unknown.Code);
        wrongPassword.Data.Should().BeNull();
        unknown.Data.Should().BeNull();
    }

    [Fact]
    public async Task Locked_account_is_told_the_minutes_left_not_a_utc_timestamp()
    {
        var lockoutEnd = DateTime.UtcNow.AddMinutes(14).AddSeconds(30);
        GivenAccount(ExistingUser(lockoutEnd));

        var result = await CreateHandler().Handle(new LoginCommand(Email, Password), CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("locked for about 15 minutes");
        // The old text was "Account locked. Try again after 2026-12-22 10:15:00Z."
        result.Message.Should().NotContain(lockoutEnd.Year.ToString());
        result.Message.Should().NotMatchRegex(@"\d{2}:\d{2}");
        // A locked account never reaches the password check.
        _passwordHasher.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(1, "about 1 minute.")]
    [InlineData(59, "about 1 minute.")]
    [InlineData(61, "about 2 minutes.")]
    [InlineData(900, "about 15 minutes.")]
    public void LockedOutMessage_rounds_the_wait_up_to_whole_minutes(int secondsLeft, string expected)
    {
        var now = new DateTime(2026, 1, 5, 10, 0, 0, DateTimeKind.Utc);

        var message = LoginCommandHandler.LockedOutMessage(now.AddSeconds(secondsLeft), now);

        message.Should().Contain(expected);
    }
}
