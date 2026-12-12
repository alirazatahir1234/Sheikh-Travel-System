using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.Infrastructure.SignalR;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// Pins down the hardened tenant-id lookup. Before this branch, a payload with no
/// `tenantId` property silently broadcast to tenant 1 — a cross-tenant landmine. Now a
/// missing/zero/non-int `tenantId` drops the publish and logs a warning, so a bad caller
/// surfaces instead of leaking data in production.
/// </summary>
public class NotificationRealtimePublisherTests
{
    [Fact]
    public async Task PublishToUserAsync_drops_silently_when_payload_has_no_tenantId()
    {
        var hub = new Mock<IHubContext<NotificationHub>>();
        var sut = new NotificationRealtimePublisher(hub.Object, NullLogger<NotificationRealtimePublisher>.Instance);

        await sut.PublishToUserAsync(42, new { message = "hi" }); // no tenantId

        hub.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task PublishToUserAsync_drops_when_tenantId_is_not_positive()
    {
        var hub = new Mock<IHubContext<NotificationHub>>();
        var sut = new NotificationRealtimePublisher(hub.Object, NullLogger<NotificationRealtimePublisher>.Instance);

        await sut.PublishToUserAsync(42, new { tenantId = 0, message = "hi" });
        await sut.PublishToUserAsync(42, new { tenantId = -3, message = "hi" });

        hub.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task PublishToDispatchersAsync_drops_silently_when_payload_has_no_tenantId()
    {
        var hub = new Mock<IHubContext<NotificationHub>>();
        var sut = new NotificationRealtimePublisher(hub.Object, NullLogger<NotificationRealtimePublisher>.Instance);

        await sut.PublishToDispatchersAsync(new { message = "hi" });

        hub.VerifyNoOtherCalls();
    }

    [Fact]
    public void TryGetTenantId_returns_true_and_the_value_when_present_and_positive()
    {
        var hub = new Mock<IHubContext<NotificationHub>>();
        var sut = new NotificationRealtimePublisher(hub.Object, NullLogger<NotificationRealtimePublisher>.Instance);

        sut.TryGetTenantId(new { tenantId = 7 }, "test", out var t1).Should().BeTrue();
        t1.Should().Be(7);
    }

    [Fact]
    public void TryGetTenantId_returns_false_on_missing_property()
    {
        var hub = new Mock<IHubContext<NotificationHub>>();
        var sut = new NotificationRealtimePublisher(hub.Object, NullLogger<NotificationRealtimePublisher>.Instance);

        sut.TryGetTenantId(new { message = "no tenant here" }, "test", out var t).Should().BeFalse();
        t.Should().Be(0);
    }

    [Fact]
    public void TryGetTenantId_returns_false_on_zero_or_negative()
    {
        var hub = new Mock<IHubContext<NotificationHub>>();
        var sut = new NotificationRealtimePublisher(hub.Object, NullLogger<NotificationRealtimePublisher>.Instance);

        sut.TryGetTenantId(new { tenantId = 0 }, "test", out _).Should().BeFalse();
        sut.TryGetTenantId(new { tenantId = -1 }, "test", out _).Should().BeFalse();
    }
}
