using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications.Commands;
using SheikhTravelSystem.Application.Features.Subscriptions;

namespace SheikhTravelSystem.Tests.Notifications;

public class UnregisterDeviceTokenTests
{
    [Fact]
    public async Task Handler_deactivates_the_callers_token_in_the_callers_tenant()
    {
        var tokens = new Mock<IDeviceTokenService>();
        tokens.Setup(t => t.DeactivateAsync(4, 21, "fcm-token-abc", It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var handler = new UnregisterDeviceTokenCommandHandler(tokens.Object);
        var result = await handler.Handle(
            new UnregisterDeviceTokenCommand(4, 21, "  fcm-token-abc  "), CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data.Should().BeTrue();
        tokens.Verify(t => t.DeactivateAsync(4, 21, "fcm-token-abc", It.IsAny<CancellationToken>()), Times.Once);
        tokens.Verify(t => t.DeactivateAsync(
            It.Is<int>(id => id != 4), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handler_is_idempotent_when_nothing_was_active()
    {
        var tokens = new Mock<IDeviceTokenService>();
        tokens.Setup(t => t.DeactivateAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var handler = new UnregisterDeviceTokenCommandHandler(tokens.Object);
        var first = await handler.Handle(new UnregisterDeviceTokenCommand(4, 21, "gone"), CancellationToken.None);
        var second = await handler.Handle(new UnregisterDeviceTokenCommand(4, 21, "gone"), CancellationToken.None);

        first.Success.Should().BeTrue();
        second.Success.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 21, "tok")]
    [InlineData(4, 0, "tok")]
    [InlineData(4, 21, "")]
    [InlineData(4, 21, "   ")]
    public void Validator_rejects_missing_tenant_user_or_token(int tenantId, int userId, string token)
    {
        var result = new UnregisterDeviceTokenCommandValidator()
            .Validate(new UnregisterDeviceTokenCommand(tenantId, userId, token));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_rejects_a_token_longer_than_512()
    {
        var result = new UnregisterDeviceTokenCommandValidator()
            .Validate(new UnregisterDeviceTokenCommand(4, 21, new string('x', 513)));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_accepts_a_normal_request()
    {
        var result = new UnregisterDeviceTokenCommandValidator()
            .Validate(new UnregisterDeviceTokenCommand(4, 21, new string('x', 512)));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Unregister_keeps_working_while_a_company_is_read_only()
    {
        SubscriptionReadOnlyRules.IsGuardedWrite(typeof(UnregisterDeviceTokenCommand)).Should().BeFalse();
    }

    [Fact]
    public void DeactivateAsync_sql_is_scoped_to_the_callers_tenant_and_user()
    {
        var root = FindBackendRoot();
        var path = Directory.EnumerateFiles(root, "PresenceAndTokens.cs", SearchOption.AllDirectories).First();
        var src = File.ReadAllText(path);

        var start = src.IndexOf("public async Task<int> DeactivateAsync(", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0);
        var body = src[start..src.IndexOf("cancellationToken: cancellationToken));", start, StringComparison.Ordinal)];

        body.Should().Contain("INNER JOIN Users u ON u.Id = t.UserId");
        body.Should().Contain("u.TenantId = @TenantId");
        body.Should().Contain("t.UserId = @UserId");
        body.Should().Contain("t.Token = @Token");
        body.Should().Contain("t.IsActive = 1");
    }

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(backend))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend root.");
    }
}
