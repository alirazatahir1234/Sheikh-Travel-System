using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// The ranking ends at "now" when no dates are given. A key to the tick never repeated, so every
/// screen load paid for the full trips fan-out (~51 s). Keys are now to the minute.
/// </summary>
public class DriverScoreRankingCacheKeyTests
{
    [Fact]
    public async Task Requests_seconds_apart_in_the_same_minute_share_one_cache_key()
    {
        var (handler, cache) = Build();
        var from = new DateTime(2026, 11, 23, 10, 15, 5, DateTimeKind.Utc);
        var to = new DateTime(2026, 11, 30, 10, 15, 5, DateTimeKind.Utc);

        await handler.Handle(new GetDriverScoreRankingQuery(from, to), CancellationToken.None);
        await handler.Handle(new GetDriverScoreRankingQuery(from.AddSeconds(40), to.AddSeconds(40)), CancellationToken.None);

        cache.Keys.Should().HaveCount(2);
        cache.Keys[0].Should().Be(cache.Keys[1]);
        cache.Keys[0].Should().Contain("2026-11-30T10:15:00.0000000Z");
    }

    [Fact]
    public async Task Default_window_key_has_no_seconds()
    {
        var (handler, cache) = Build();

        await handler.Handle(new GetDriverScoreRankingQuery(null, null), CancellationToken.None);

        cache.Keys.Single().Should().MatchRegex(@"gps:driver-ranking:9:\S+:00\.0000000Z:\S+:00\.0000000Z:");
    }

    [Fact]
    public async Task Different_minutes_keep_different_keys()
    {
        var (handler, cache) = Build();
        var to = new DateTime(2026, 11, 30, 10, 15, 59, DateTimeKind.Utc);

        await handler.Handle(new GetDriverScoreRankingQuery(to.AddDays(-7), to), CancellationToken.None);
        await handler.Handle(new GetDriverScoreRankingQuery(to.AddDays(-7).AddSeconds(1), to.AddSeconds(1)), CancellationToken.None);

        cache.Keys[0].Should().NotBe(cache.Keys[1]);
    }

    private static (GetDriverScoreRankingQueryHandler Handler, KeyCache Cache) Build()
    {
        var repo = new Mock<IGpsTrackingRepository>();
        repo.Setup(r => r.GetDriverScoreRankingAsync(It.IsAny<GetDriverScoreRankingQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<List<DriverScoreDto>>.SuccessResponse([]));
        var scoring = new Mock<IDriverPerformanceScoringRepository>();
        scoring.Setup(s => s.GetOrCreateWeightsAsync(9, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DriverScoreWeightsDto(0.5m, 0.25m, 0.25m));
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(9);
        var cache = new KeyCache();
        return (new GetDriverScoreRankingQueryHandler(repo.Object, scoring.Object, tenant.Object, cache), cache);
    }

    private sealed class KeyCache : IAppCache
    {
        public List<string> Keys { get; } = [];

        public Task<T> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T>> factory, CancellationToken cancellationToken = default)
        {
            Keys.Add(key);
            return factory(cancellationToken);
        }

        public void Remove(string key) { }
        public void RemoveByPrefix(string prefix) { }
    }
}
