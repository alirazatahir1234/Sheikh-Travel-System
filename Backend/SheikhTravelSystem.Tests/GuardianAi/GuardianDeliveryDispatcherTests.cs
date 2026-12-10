using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianDeliveryDispatcherTests
{
    [Fact]
    public async Task DispatchAsync_EmergencyContact_RoutesToRealSmsSender()
    {
        var smsSender = new Mock<INotificationChannelSender>();
        smsSender.SetupGet(s => s.Channel).Returns(NotificationChannels.Sms);
        smsSender.Setup(s => s.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChannelSendResult(true, "Sent", "OK", "LocalSms"));

        var voice = new Mock<IGuardianVoiceCallProvider>();
        var realtime = new Mock<IGuardianRealtimePublisher>();
        var dispatcher = new GuardianDeliveryDispatcher(
            [smsSender.Object], voice.Object, realtime.Object, NullLogger<GuardianDeliveryDispatcher>.Instance);

        var outcome = await dispatcher.DispatchAsync(
            new QueuedGuardianDelivery(1, 5, 10, null, "EmergencyContact", 4, "+923001112222", 1, "Unauthorized movement"));

        outcome.Success.Should().BeTrue();
        outcome.FinalStatus.Should().Be("Sent");
        outcome.ProviderReference.Should().Be("LocalSms");
        smsSender.Verify(s => s.SendAsync(It.Is<ChannelSendRequest>(r => r.Phone == "+923001112222"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DispatchAsync_Soc_PublishesToGuardianSignalRHub()
    {
        var voice = new Mock<IGuardianVoiceCallProvider>();
        var realtime = new Mock<IGuardianRealtimePublisher>();
        var dispatcher = new GuardianDeliveryDispatcher(
            [], voice.Object, realtime.Object, NullLogger<GuardianDeliveryDispatcher>.Instance);

        var outcome = await dispatcher.DispatchAsync(
            new QueuedGuardianDelivery(2, 5, 10, null, "Soc", 5, "sheikhgo-soc", 1, "Critical alert"));

        outcome.Success.Should().BeTrue();
        realtime.Verify(r => r.PublishAsync(5, "SocEscalationReceived", It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DispatchAsync_FailedSenderBeforeMaxAttempts_SchedulesRetryPending()
    {
        var waSender = new Mock<INotificationChannelSender>();
        waSender.SetupGet(s => s.Channel).Returns(NotificationChannels.WhatsApp);
        waSender.Setup(s => s.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChannelSendResult(false, "Failed", "Rate limited"));

        var voice = new Mock<IGuardianVoiceCallProvider>();
        var realtime = new Mock<IGuardianRealtimePublisher>();
        var dispatcher = new GuardianDeliveryDispatcher(
            [waSender.Object], voice.Object, realtime.Object, NullLogger<GuardianDeliveryDispatcher>.Instance);

        var outcome = await dispatcher.DispatchAsync(
            new QueuedGuardianDelivery(3, 5, 10, null, "WhatsApp", 2, "+923001112222", 1, "Alert"));

        outcome.Success.Should().BeFalse();
        outcome.FinalStatus.Should().Be("RetryPending");
        outcome.NextRetryAtUtc.Should().NotBeNull();
    }

    [Fact]
    public async Task DispatchAsync_Push_SendsToOwnerUserDevices()
    {
        var pushSender = new Mock<INotificationChannelSender>();
        pushSender.SetupGet(s => s.Channel).Returns(NotificationChannels.Push);
        pushSender.Setup(s => s.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChannelSendResult(true, "Sent", "OK", "Fcm"));

        var dispatcher = new GuardianDeliveryDispatcher(
            [pushSender.Object], new Mock<IGuardianVoiceCallProvider>().Object,
            new Mock<IGuardianRealtimePublisher>().Object, NullLogger<GuardianDeliveryDispatcher>.Instance);

        var outcome = await dispatcher.DispatchAsync(
            new QueuedGuardianDelivery(4, 5, 10, null, "Push", 1, "owner@fleet.pk", 1, "High risk on LEA-123", RecipientUserId: 77));

        outcome.Success.Should().BeTrue();
        pushSender.Verify(s => s.SendAsync(
            It.Is<ChannelSendRequest>(r => r.UserId == 77 && r.TenantId == 5 && r.Message == "High risk on LEA-123"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DispatchAsync_PushWithoutOwnerUser_FailsInsteadOfFakingSent()
    {
        var pushSender = new Mock<INotificationChannelSender>();
        pushSender.SetupGet(s => s.Channel).Returns(NotificationChannels.Push);

        var dispatcher = new GuardianDeliveryDispatcher(
            [pushSender.Object], new Mock<IGuardianVoiceCallProvider>().Object,
            new Mock<IGuardianRealtimePublisher>().Object, NullLogger<GuardianDeliveryDispatcher>.Instance);

        var outcome = await dispatcher.DispatchAsync(
            new QueuedGuardianDelivery(5, 5, 10, null, "Push", 1, "vehicle-owner", 1, "Alert"));

        outcome.Success.Should().BeFalse();
        outcome.FinalStatus.Should().Be("Failed");
        pushSender.Verify(s => s.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DispatchAsync_UnconfiguredSender_MarksUnconfiguredWithoutSchedulingRetry()
    {
        var smsSender = new Mock<INotificationChannelSender>();
        smsSender.SetupGet(s => s.Channel).Returns(NotificationChannels.Sms);
        smsSender.Setup(s => s.SendAsync(It.IsAny<ChannelSendRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChannelSendResult(false, "Unconfigured", "SMS provider is in Console mode.", "Console"));

        var dispatcher = new GuardianDeliveryDispatcher(
            [smsSender.Object], new Mock<IGuardianVoiceCallProvider>().Object,
            new Mock<IGuardianRealtimePublisher>().Object, NullLogger<GuardianDeliveryDispatcher>.Instance);

        var outcome = await dispatcher.DispatchAsync(
            new QueuedGuardianDelivery(6, 5, 10, null, "Sms", 2, "+923001112222", 1, "Alert"));

        outcome.Success.Should().BeFalse();
        outcome.FinalStatus.Should().Be("Unconfigured");
        outcome.NextRetryAtUtc.Should().BeNull();
    }

    [Theory]
    [InlineData("+923001112222", "***222")]
    [InlineData("0300-123-4567", "***567")]
    [InlineData("123", "***")]
    [InlineData("", "(none)")]
    [InlineData(null, "(none)")]
    public void PhoneMasker_MaskLastThree_HidesAllButLastThreeDigits(string? input, string expected)
    {
        PhoneMasker.MaskLastThree(input).Should().Be(expected);
    }
}
