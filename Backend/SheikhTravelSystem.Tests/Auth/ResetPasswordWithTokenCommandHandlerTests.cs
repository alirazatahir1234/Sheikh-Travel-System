using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Auth.Commands;

namespace SheikhTravelSystem.Tests.Auth;

/// <summary>
/// QA R3-SEC-03 (reset flow): a password reset through the emailed link, or the forced change at
/// first sign-in, must end every session opened with the old password. A reset by staff already
/// did; the user's own reset left a stolen session signed in.
/// </summary>
public class ResetPasswordWithTokenCommandHandlerTests
{
    private const int UserId = 41;
    private const int TenantId = 5;
    private const string Token = "reset-token";

    private readonly Mock<IAuthRepository> _authRepository = new();
    private readonly Mock<IPasswordHasher> _passwordHasher = new();
    private readonly Mock<ISecurityEngine> _securityEngine = new();
    private readonly Mock<IAuthSessionService> _authSessions = new();
    private readonly List<string> _calls = [];

    public ResetPasswordWithTokenCommandHandlerTests()
    {
        _authRepository
            .Setup(r => r.FindUserByValidPasswordResetTokenAsync(
                ForgotPasswordCommandHandler.Sha256(Token), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthPasswordResetTarget(UserId, TenantId, "old-hash"));
        _authRepository
            .Setup(r => r.ResetPasswordAsync(UserId, "new-hash", It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("password"))
            .Returns(Task.CompletedTask);
        _authSessions
            .Setup(s => s.RevokeAllForUserAsync(UserId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("sessions"))
            .Returns(Task.CompletedTask);
        _passwordHasher.Setup(h => h.Hash(It.IsAny<string>())).Returns("new-hash");
        _passwordHasher.Setup(h => h.Verify(It.IsAny<string>(), "old-hash")).Returns(false);
        _securityEngine
            .Setup(s => s.GetEffectiveMapAsync(TenantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string>());
        _securityEngine
            .Setup(s => s.GetInt(It.IsAny<IReadOnlyDictionary<string, string>>(), SecurityPolicyKeys.PasswordMinLength, It.IsAny<int>()))
            .Returns(8);
    }

    private ResetPasswordWithTokenCommandHandler CreateHandler() => new(
        _authRepository.Object,
        _passwordHasher.Object,
        _securityEngine.Object,
        _authSessions.Object,
        NullLogger<ResetPasswordWithTokenCommandHandler>.Instance);

    [Fact]
    public async Task A_successful_reset_ends_every_session_of_that_user_then_sets_the_password()
    {
        var result = await CreateHandler().Handle(
            new ResetPasswordWithTokenCommand(Token, "a-new-password"), CancellationToken.None);

        result.Success.Should().BeTrue();
        _authSessions.Verify(
            s => s.RevokeAllForUserAsync(UserId, AuthSessionLimits.RevokeReasonPasswordReset, It.IsAny<CancellationToken>()),
            Times.Once);
        _calls.Should().Equal("sessions", "password");
    }

    [Fact]
    public async Task If_sessions_cannot_be_ended_the_password_is_not_changed()
    {
        _authSessions
            .Setup(s => s.RevokeAllForUserAsync(UserId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database unavailable"));

        var act = () => CreateHandler().Handle(
            new ResetPasswordWithTokenCommand(Token, "a-new-password"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _authRepository.Verify(
            r => r.ResetPasswordAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("wrong-token", "a-new-password", "invalid or has expired")]
    [InlineData(Token, "short7!", "at least 8 characters")]
    public async Task A_refused_reset_touches_neither_sessions_nor_password(string token, string newPassword, string because)
    {
        var result = await CreateHandler().Handle(
            new ResetPasswordWithTokenCommand(token, newPassword), CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain(because);
        _calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Reusing_the_current_password_is_refused_and_keeps_the_sessions()
    {
        _passwordHasher.Setup(h => h.Verify("a-new-password", "old-hash")).Returns(true);

        var result = await CreateHandler().Handle(
            new ResetPasswordWithTokenCommand(Token, "a-new-password"), CancellationToken.None);

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("different from the current password");
        _calls.Should().BeEmpty();
    }
}
