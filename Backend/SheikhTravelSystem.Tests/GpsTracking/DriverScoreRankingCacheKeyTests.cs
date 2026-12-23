using FluentAssertions;
using MediatR;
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

    /// <summary>
    /// The trips are clamped to the caller's scope, so a branch manager must never be handed the
    /// company-wide ranking an admin cached moments earlier (or the other way round).
    /// </summary>
    [Fact]
    public async Task Branch_manager_and_company_admin_never_share_a_cache_key()
    {
        var (admin, adminCache) = Build(Scope(DataScopeMode.Company, companyWide: true));
        var (branch, branchCache) = Build(Scope(DataScopeMode.Branch, companyWide: false, branches: [4]));
        var (other, otherCache) = Build(Scope(DataScopeMode.Branch, companyWide: false, branches: [5]));
        var to = new DateTime(2026, 12, 24, 10, 15, 0, DateTimeKind.Utc);
        var query = new GetDriverScoreRankingQuery(to.AddDays(-7), to);

        await admin.Handle(query, CancellationToken.None);
        await branch.Handle(query, CancellationToken.None);
        await other.Handle(query, CancellationToken.None);

        new[] { adminCache.Keys.Single(), branchCache.Keys.Single(), otherCache.Keys.Single() }
            .Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Company_wide_ranking_of_a_scoped_driver_shares_the_admin_key()
    {
        var (admin, adminCache) = Build(Scope(DataScopeMode.Company, companyWide: true));
        var (driver, driverCache) = Build(Scope(DataScopeMode.Branch, companyWide: false, branches: [4]));
        var to = new DateTime(2026, 12, 24, 10, 15, 0, DateTimeKind.Utc);

        await admin.Handle(new GetDriverScoreRankingQuery(to.AddDays(-7), to), CancellationToken.None);
        await driver.Handle(new GetDriverScoreRankingQuery(to.AddDays(-7), to, CompanyWide: true), CancellationToken.None);

        driverCache.Keys.Single().Should().Be(adminCache.Keys.Single());
    }

    [Fact]
    public async Task Own_score_is_ranked_company_wide_and_returns_only_the_driver_s_row()
    {
        GetDriverScoreRankingQuery? sent = null;
        var mediator = new Mock<IMediator>();
        mediator.Setup(m => m.Send(It.IsAny<GetDriverScoreRankingQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ApiResponse<List<DriverScoreDto>>>, CancellationToken>((q, _) => sent = (GetDriverScoreRankingQuery)q)
            .ReturnsAsync(ApiResponse<List<DriverScoreDto>>.SuccessResponse([Row(1, 1), Row(7, 2), Row(3, 3)]));
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.DriverId).Returns(7);

        var result = await new GetMyDriverPerformanceQueryHandler(mediator.Object, user.Object)
            .Handle(new GetMyDriverPerformanceQuery(null, null), CancellationToken.None);

        sent!.CompanyWide.Should().BeTrue();
        result.Data!.DriverId.Should().Be(7);
        result.Data.Rank.Should().Be(2);
    }

    private static DriverScoreDto Row(int driverId, int rank) => new(
        driverId, $"Driver {driverId}", 80, "Good", new DriverScoreFactorsDto(1, 1, 0, 0, 0, 0, null),
        IsPartial: false, Rank: rank, TotalDrivers: 3);

    private static DataScopeResult Scope(DataScopeMode mode, bool companyWide, int[]? branches = null) =>
        new(UserId: 1, TenantId: 9, mode, companyWide, branches ?? [], [], null, null, "test");

    private static (GetDriverScoreRankingQueryHandler Handler, KeyCache Cache) Build(DataScopeResult? scope = null)
    {
        var user = new Mock<ICurrentUserService>();
        user.Setup(u => u.UserId).Returns(1);
        var engine = new Mock<IDataScopeEngine>();
        engine.Setup(e => e.ResolveAsync(1, 9, It.IsAny<CancellationToken>()))
            .ReturnsAsync(scope ?? Scope(DataScopeMode.Company, companyWide: true));
        var repo = new Mock<IGpsTrackingRepository>();
        repo.Setup(r => r.GetDriverScoreRankingAsync(It.IsAny<GetDriverScoreRankingQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApiResponse<List<DriverScoreDto>>.SuccessResponse([]));
        var scoring = new Mock<IDriverPerformanceScoringRepository>();
        scoring.Setup(s => s.GetOrCreateWeightsAsync(9, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DriverScoreWeightsDto(0.5m, 0.25m, 0.25m));
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(9);
        var cache = new KeyCache();
        return (new GetDriverScoreRankingQueryHandler(repo.Object, scoring.Object, tenant.Object, user.Object, engine.Object, cache), cache);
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
