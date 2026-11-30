using FluentAssertions;
using MediatR;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Domain.Entities;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Tests.Platform.ImpersonationTests;

public class ImpersonationHandlerTests
{
    private const int Operator = 2;
    private readonly Mock<IImpersonationRepository> _repository = new();
    private readonly Mock<IPlatformScope> _scope = new();
    private readonly Mock<ICurrentUserService> _currentUser = new();
    private readonly Mock<IUserAccessService> _access = new();
    private readonly Mock<IJwtTokenService> _tokens = new();

    public ImpersonationHandlerTests()
    {
        _currentUser.Setup(c => c.UserId).Returns(Operator);
        _repository.Setup(r => r.GetCandidateAsync(7, 55, Operator, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ImpersonationCandidate
            {
                UserId = 55, TenantId = 7, FullName = "Viewed", Email = "viewed@example.test",
                Role = (int)UserRole.Admin, TenantName = "Fleet Co"
            });
        Grants("Vehicle.View", "Vehicle.Create");
        _tokens.Setup(t => t.GenerateImpersonationToken(
                It.IsAny<User>(), It.IsAny<UserAccessContext>(), It.IsAny<Guid>(), Operator, It.IsAny<DateTime>()))
            .Returns("token");
    }

    private void Grants(params string[] permissions) =>
        _access.Setup(a => a.ResolveAsync(55, 7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserAccessContext(55, 7, [PlatformRoles.TenantAdmin], permissions));

    private Task<ApiResponse<ImpersonationStartedDto>> Start(int tenantId = 7, int userId = 55) =>
        new StartImpersonationCommandHandler(
                _repository.Object, _scope.Object, _currentUser.Object, _access.Object, _tokens.Object)
            .Handle(new StartImpersonationCommand(tenantId, userId, "Customer cannot see trips"), CancellationToken.None);

    private void NothingWasStarted()
    {
        _repository.Verify(r => r.StartAsync(It.IsAny<ImpersonationStart>(), It.IsAny<CancellationToken>()), Times.Never);
        _tokens.Verify(t => t.GenerateImpersonationToken(
            It.IsAny<User>(), It.IsAny<UserAccessContext>(), It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task Starts_a_thirty_minute_view_with_view_permissions_only()
    {
        var result = await Start();

        result.Success.Should().BeTrue();
        result.Data!.User.Permissions.Should().BeEquivalentTo("Vehicle.View");
        result.Data.ExpiresAtUtc.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(30), TimeSpan.FromMinutes(1));
        _repository.Verify(r => r.StartAsync(
            It.Is<ImpersonationStart>(s => s.ActorUserId == Operator && s.TenantId == 7 && s.TargetUserId == 55),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task No_token_when_the_session_and_audit_row_cannot_be_written()
    {
        _repository.Setup(r => r.StartAsync(It.IsAny<ImpersonationStart>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("audit down"));

        await FluentActions.Awaiting(() => Start()).Should().ThrowAsync<InvalidOperationException>();

        _tokens.Verify(t => t.GenerateImpersonationToken(
            It.IsAny<User>(), It.IsAny<UserAccessContext>(), It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task Refuses_a_company_the_caller_may_not_reach()
    {
        _scope.Setup(s => s.EnsureTenantAccess(7)).Throws(new ForbiddenException("Cross-tenant access is not allowed."));

        await FluentActions.Awaiting(() => Start()).Should().ThrowAsync<ForbiddenException>();
        NothingWasStarted();
    }

    [Fact]
    public async Task Refuses_the_platform_company_and_acting_as_yourself()
    {
        await FluentActions.Awaiting(() => Start(tenantId: PlatformTenant.Id)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => Start(userId: Operator)).Should().ThrowAsync<ForbiddenException>();
        NothingWasStarted();
    }

    [Fact]
    public async Task Refuses_a_user_of_another_company_or_a_driver()
    {
        // The repository only returns active non-drivers of the company asked for.
        await FluentActions.Awaiting(() => Start(userId: 99)).Should().ThrowAsync<NotFoundException>();
        NothingWasStarted();
    }

    [Fact]
    public async Task Refuses_platform_staff()
    {
        Grants(PlatformPermissions.TenantsDataRead);

        await FluentActions.Awaiting(() => Start()).Should().ThrowAsync<ForbiddenException>();
        NothingWasStarted();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   short   ")]
    public void A_reason_is_required(string reason)
        => new StartImpersonationCommandValidator()
            .Validate(new StartImpersonationCommand(7, 55, reason)).IsValid.Should().BeFalse();

    private record ChangeSomethingCommand : IRequest<bool>;
    private record ReadSomethingQuery : IRequest<bool>;

    private static Task<bool> Run<T>(T request, Guid? session) where T : IRequest<bool>
    {
        var context = new Mock<IImpersonationContext>();
        context.Setup(c => c.SessionId).Returns(session);
        return new ImpersonationReadOnlyBehavior<T, bool>(context.Object)
            .Handle(request, () => Task.FromResult(true), CancellationToken.None);
    }

    [Fact]
    public async Task No_command_runs_while_acting_but_queries_do()
    {
        await FluentActions.Awaiting(() => Run(new ChangeSomethingCommand(), Guid.NewGuid()))
            .Should().ThrowAsync<ForbiddenException>();
        (await Run(new ReadSomethingQuery(), Guid.NewGuid())).Should().BeTrue();
        (await Run(new ChangeSomethingCommand(), null)).Should().BeTrue();
    }

    [Fact]
    public void Stop_is_not_blocked_for_a_read_only_company()
        => SubscriptionReadOnlyRules.IsGuardedWrite(typeof(StopImpersonationCommand)).Should().BeFalse();
}
