using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Tests.GuardianAi;

/// <summary>
/// Drives GuardianAutoArmingHostedService.ExecuteAsync for one scan tick and asserts it
/// calls MarkAutoArmedAsync for each candidate the repository returns, and publishes a
/// VehicleAutoArmed SignalR event per successful arm. The 30 s warm-up is skipped by
/// cancelling the token right after one iteration.
/// </summary>
public class GuardianAutoArmingHostedServiceTests
{
    [Fact]
    public async Task ExecuteAsync_ArmsEveryDueCandidate_AndPublishesOncePerArm()
    {
        var repo = new Mock<IGuardianSecurityRepository>(MockBehavior.Strict);
        var realtime = new Mock<IGuardianRealtimePublisher>(MockBehavior.Strict);
        var now = DateTime.UtcNow;

        var candidates = new List<AutoArmCandidateRow>
        {
            new(TenantId: 1, VehicleId: 11, AutoArmAt: now.AddMinutes(-1)),
            new(TenantId: 1, VehicleId: 12, AutoArmAt: now.AddMinutes(-2)),
            new(TenantId: 2, VehicleId: 21, AutoArmAt: now.AddMinutes(-5)),
        };

        repo.Setup(r => r.GetDueAutoArmCandidatesAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(candidates);
        repo.Setup(r => r.MarkAutoArmedAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        realtime.Setup(r => r.PublishAsync(It.IsAny<int>(), "ReceiveGuardianEvent", It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        await RunOneTickAsync(repo.Object, realtime.Object);

        repo.Verify(r => r.MarkAutoArmedAsync(1, 11, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.MarkAutoArmedAsync(1, 12, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        repo.Verify(r => r.MarkAutoArmedAsync(2, 21, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        realtime.Verify(r => r.PublishAsync(1, "ReceiveGuardianEvent", It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        realtime.Verify(r => r.PublishAsync(2, "ReceiveGuardianEvent", It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_SkipsPublish_WhenMarkAutoArmedReturnsFalse()
    {
        var repo = new Mock<IGuardianSecurityRepository>(MockBehavior.Strict);
        var realtime = new Mock<IGuardianRealtimePublisher>(MockBehavior.Strict);

        repo.Setup(r => r.GetDueAutoArmCandidatesAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<AutoArmCandidateRow>
            {
                new(TenantId: 1, VehicleId: 11, AutoArmAt: DateTime.UtcNow.AddMinutes(-1))
            });
        // Vehicle already armed by someone else — MarkAutoArmedAsync returns false and no SignalR fires.
        repo.Setup(r => r.MarkAutoArmedAsync(1, 11, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await RunOneTickAsync(repo.Object, realtime.Object);

        repo.Verify(r => r.MarkAutoArmedAsync(1, 11, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExecuteAsync_NoCandidates_IsANoOp()
    {
        var repo = new Mock<IGuardianSecurityRepository>(MockBehavior.Strict);
        var realtime = new Mock<IGuardianRealtimePublisher>(MockBehavior.Strict);

        repo.Setup(r => r.GetDueAutoArmCandidatesAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<AutoArmCandidateRow>());

        await RunOneTickAsync(repo.Object, realtime.Object);

        repo.Verify(r => r.GetDueAutoArmCandidatesAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        repo.Verify(r => r.MarkAutoArmedAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        realtime.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Boots the hosted service with warm-up skipped and a long interval, polls the mock
    /// until the first scan has run, then cancels so the loop exits cleanly.
    /// </summary>
    private static async Task RunOneTickAsync(
        IGuardianSecurityRepository repo, IGuardianRealtimePublisher realtime)
    {
        var services = new ServiceCollection();
        services.AddSingleton(repo);
        services.AddSingleton(realtime);
        var provider = services.BuildServiceProvider();

        var svc = new GuardianAutoArmingHostedService(
            provider,
            NullLogger<GuardianAutoArmingHostedService>.Instance,
            interval: TimeSpan.FromMinutes(1),
            warmup: TimeSpan.Zero);

        var cts = new CancellationTokenSource();
        await svc.StartAsync(cts.Token);

        // Wait up to 5 s for the first scan to run — warm-up is Zero so it fires immediately.
        var repoMock = Mock.Get(repo);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (repoMock.Invocations.Any(i => i.Method.Name == nameof(IGuardianSecurityRepository.GetDueAutoArmCandidatesAsync)))
                break;
            await Task.Delay(25);
        }
        repoMock.Invocations
            .Any(i => i.Method.Name == nameof(IGuardianSecurityRepository.GetDueAutoArmCandidatesAsync))
            .Should().BeTrue("the worker should run its first scan within 5 s");

        // Let the loop process its candidates fully.
        await Task.Delay(100);
        cts.Cancel();
        try
        {
            await svc.StopAsync(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
