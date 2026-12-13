using FluentAssertions;
using SheikhTravelSystem.Application.Features.Notifications.Queries;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// SG-06: the unread-count cache key is per user (so mark-read invalidation keeps working);
/// the stored value names the company it was counted for, so a platform operator who switches
/// company never gets the previous company's count back.
/// </summary>
public class UnreadCountCacheTenantTests
{
    [Fact]
    public void SameCompany_ReadsCachedCount()
    {
        var stored = GetUnreadNotificationCountQueryHandler.CachedValue(tenantId: 3, count: 17);

        GetUnreadNotificationCountQueryHandler.TryReadCachedCount(stored, tenantId: 3, out var count)
            .Should().BeTrue();
        count.Should().Be(17);
    }

    [Fact]
    public void OtherCompany_IsACacheMiss()
    {
        var stored = GetUnreadNotificationCountQueryHandler.CachedValue(tenantId: 3, count: 17);

        GetUnreadNotificationCountQueryHandler.TryReadCachedCount(stored, tenantId: 4, out _)
            .Should().BeFalse();
        // "t3:" must not match tenant 31's prefix either way.
        GetUnreadNotificationCountQueryHandler.TryReadCachedCount(stored, tenantId: 31, out _)
            .Should().BeFalse();
    }

    [Theory]
    [InlineData("17")]      // legacy value written before SG-06 — no company recorded
    [InlineData("")]
    [InlineData(null)]
    [InlineData("t3:abc")]
    public void LegacyOrBadValue_IsACacheMiss(string? stored)
    {
        GetUnreadNotificationCountQueryHandler.TryReadCachedCount(stored, tenantId: 3, out _)
            .Should().BeFalse();
    }
}
