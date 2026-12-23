using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Users.Commands;

namespace SheikhTravelSystem.Tests.Users;

public class ResetUserPasswordCommandTests
{
    private const int UserId = 42;
    private const int TenantId = 7;

    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IPlatformScope> _scope = new();
    private readonly Mock<IAuthSessionService> _sessions = new();

    public ResetUserPasswordCommandTests()
    {
        _users.Setup(u => u.GetTenantIdAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(TenantId);
        _hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns<string>(p => "hashed:" + p);
    }

    private ResetUserPasswordCommandHandler Handler() =>
        new(_users.Object, _hasher.Object, _scope.Object, _sessions.Object);

    [Fact]
    public async Task Null_new_password_generates_a_random_temporary_password_and_ends_sessions()
    {
        var result = await Handler().Handle(new ResetUserPasswordCommand(UserId), CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data.Should().NotBeNull();
        result.Data!.Generated.Should().BeTrue();
        result.Data.TemporaryPassword.Should().HaveLength(TemporaryPasswordGenerator.Length);

        _scope.Verify(s => s.EnsureTenantAccess(TenantId), Times.Once);
        _users.Verify(
            u => u.AdminResetPasswordAsync(
                UserId,
                TenantId,
                "hashed:" + result.Data.TemporaryPassword,
                It.IsAny<CancellationToken>()),
            Times.Once);
        _sessions.Verify(
            s => s.RevokeAllForUserAsync(UserId, AuthSessionLimits.RevokeReasonPasswordReset, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Custom_password_hashes_the_supplied_password_marks_generated_false_and_ends_sessions()
    {
        const string customPassword = "MyCustomPassword#2026";

        var result = await Handler().Handle(new ResetUserPasswordCommand(UserId, customPassword), CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data.Should().NotBeNull();
        result.Data!.Generated.Should().BeFalse();
        result.Data.TemporaryPassword.Should().Be(customPassword);

        _scope.Verify(s => s.EnsureTenantAccess(TenantId), Times.Once);
        _users.Verify(
            u => u.AdminResetPasswordAsync(
                UserId,
                TenantId,
                "hashed:" + customPassword,
                It.IsAny<CancellationToken>()),
            Times.Once);
        _sessions.Verify(
            s => s.RevokeAllForUserAsync(UserId, AuthSessionLimits.RevokeReasonPasswordReset, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Cross_tenant_caller_cannot_reset_another_companys_user_password()
    {
        _scope.Setup(s => s.EnsureTenantAccess(TenantId)).Throws(new ForbiddenException());

        var act = () => Handler().Handle(new ResetUserPasswordCommand(UserId, "CustomPass123"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        _users.Verify(
            u => u.AdminResetPasswordAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _sessions.Verify(
            s => s.RevokeAllForUserAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Secret123", true)]
    [InlineData("123456", true)]
    [InlineData("", false)]
    [InlineData("      ", false)]
    [InlineData("12345", false)]
    public void Validator_allows_null_for_random_and_enforces_custom_password_rules(string? newPassword, bool expectedValid)
    {
        var validator = new ResetUserPasswordCommandValidator();
        var validation = validator.Validate(new ResetUserPasswordCommand(UserId, newPassword));
        validation.IsValid.Should().Be(expectedValid);
    }
}
