using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Settlements.DTOs;
using SheikhTravelSystem.Application.Features.Settlements.Queries;

namespace SheikhTravelSystem.Tests.Settlements;

public class OwnerEarningsQueryTests
{
    [Fact]
    public async Task GetOwnerEarnings_returns_repository_result_scoped_to_tenant()
    {
        var repo = new Mock<IDriverSettlementRepository>();
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(5);

        var from = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 11, 30, 23, 59, 59, DateTimeKind.Utc);
        var expected = new OwnerEarningsSummaryDto(
            FromDate: from,
            ToDate: to,
            GrossTripRevenue: 100_000,
            DriverShare: 30_000,
            OwnerRemaining: 65_000,
            FuelCost: 5_000,
            CompletedTripCount: 42,
            SettlementCount: 3,
            DriverShareSource: "Settlement",
            TodayOwnerRemaining: 1_000,
            ThisWeekOwnerRemaining: 7_000,
            ThisMonthOwnerRemaining: 65_000,
            Daily: Array.Empty<OwnerEarningsDayDto>(),
            DailyDriverShareIsEstimate: true);

        repo.Setup(r => r.GetOwnerEarningsAsync(5, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var handler = new GetOwnerEarningsQueryHandler(repo.Object, tenant.Object);
        var result = await handler.Handle(new GetOwnerEarningsQuery(from, to), CancellationToken.None);

        result.Success.Should().BeTrue();
        result.Data.Should().Be(expected);
        // Tenant isolation: repo was called with the tenant id from ITenantContext, not a caller-supplied value.
        repo.Verify(r => r.GetOwnerEarningsAsync(5, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetOwnerEarnings_different_tenant_does_not_see_data()
    {
        var repo = new Mock<IDriverSettlementRepository>();
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(7);

        repo.Setup(r => r.GetOwnerEarningsAsync(7, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OwnerEarningsSummaryDto(
                DateTime.UtcNow, DateTime.UtcNow, 0, 0, 0, 0, 0, 0,
                "None", 0, 0, 0, Array.Empty<OwnerEarningsDayDto>(), false));

        var handler = new GetOwnerEarningsQueryHandler(repo.Object, tenant.Object);
        await handler.Handle(new GetOwnerEarningsQuery(null, null), CancellationToken.None);

        // Verifies the handler passes tenantId=7 (from ITenantContext), never tenant 5's id.
        repo.Verify(r => r.GetOwnerEarningsAsync(5, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
        repo.Verify(r => r.GetOwnerEarningsAsync(7, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
