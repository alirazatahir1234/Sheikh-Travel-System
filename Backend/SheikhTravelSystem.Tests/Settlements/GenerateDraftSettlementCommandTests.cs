using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Settlements.Commands;
using SheikhTravelSystem.Application.Features.Settlements.DTOs;

namespace SheikhTravelSystem.Tests.Settlements;

public class GenerateDraftSettlementCommandTests
{
    [Fact]
    public async Task Handle_computes_payable_and_passes_tenantId()
    {
        var repo = new Mock<IDriverSettlementRepository>();
        var tenant = new Mock<ITenantContext>();
        var user = new Mock<ICurrentUserService>();
        tenant.Setup(t => t.GetRequiredTenantId()).Returns(4);
        user.SetupGet(u => u.UserId).Returns(8);

        var start = new DateTime(2026, 10, 1);
        var end = new DateTime(2026, 10, 15);
        var totals = new SettlementTotals
        {
            GrossCollected = 1000m,
            FuelDeducted = 200m,
            AllowanceAmount = 50m
        };

        repo.Setup(r => r.DriverExistsAsync(12, 4, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        repo.Setup(r => r.CalculateTotalsAsync(4, 12, start, end, It.IsAny<CancellationToken>()))
            .ReturnsAsync(totals);
        repo.Setup(r => r.BuildLinesAsync(4, 12, start, end, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SettlementLineInput>());
        repo.Setup(r => r.CreateDraftAsync(
                4, 8, 12, start, end, totals, 10m, 860m,
                It.IsAny<IReadOnlyList<SettlementLineInput>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(99);

        var handler = new GenerateDraftSettlementCommandHandler(repo.Object, tenant.Object, user.Object);
        var result = await handler.Handle(
            new GenerateDraftSettlementCommand(12, start, end, 10m), CancellationToken.None);

        // payable = 1000 - 200 + 50 + 10 = 860
        result.Success.Should().BeTrue();
        result.Data.Should().Be(99);
        repo.Verify(r => r.CreateDraftAsync(
            4, 8, 12, start, end, totals, 10m, 860m,
            It.IsAny<IReadOnlyList<SettlementLineInput>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void DriverSettlementRepository_source_contains_tenant_guards()
    {
        var root = FindRepoRoot();
        var path = Path.Combine(root, "Backend", "SheikhTravelSystem.Infrastructure",
            "Persistence", "Repositories", "DriverSettlementRepository.cs");
        var text = File.ReadAllText(path);
        text.Should().Contain("s.TenantId = @TenantId");
        text.Should().Contain("INSERT INTO DriverSettlements");
        text.Should().Contain("WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0");
        text.Should().Contain("b.DriverId = @DriverId");
    }

    [Fact]
    public void PeriodWindow_is_half_open_so_the_next_midnight_belongs_to_the_next_period()
    {
        var (from, toExclusive) = SheikhTravelSystem.Infrastructure.Persistence.Repositories.DriverSettlementRepository
            .PeriodWindow(new DateTime(2026, 10, 1, 9, 30, 0), new DateTime(2026, 10, 15, 18, 0, 0));

        from.Should().Be(new DateTime(2026, 10, 1));
        toExclusive.Should().Be(new DateTime(2026, 10, 16));

        // A fuel receipt dated 16 Oct (stored at midnight) is the next period's, never this one's.
        var nextPeriod = SheikhTravelSystem.Infrastructure.Persistence.Repositories.DriverSettlementRepository
            .PeriodWindow(new DateTime(2026, 10, 16), new DateTime(2026, 10, 31));
        var receipt = new DateTime(2026, 10, 16);
        (receipt >= from && receipt < toExclusive).Should().BeFalse();
        (receipt >= nextPeriod.From && receipt < nextPeriod.ToExclusive).Should().BeTrue();

        // The last moment of the last day is still inside.
        var lastMoment = new DateTime(2026, 10, 15, 23, 59, 59, 997);
        (lastMoment >= from && lastMoment < toExclusive).Should().BeTrue();
    }

    [Fact]
    public void Period_queries_use_the_half_open_window_not_an_end_of_day_BETWEEN()
    {
        var root = FindRepoRoot();
        var path = Path.Combine(root, "Backend", "SheikhTravelSystem.Infrastructure",
            "Persistence", "Repositories", "DriverSettlementRepository.cs");
        var text = File.ReadAllText(path);

        // Totals and lines of a draft: everything between CalculateTotalsAsync and CreateDraftAsync.
        var start = text.IndexOf("Task<SettlementTotals> CalculateTotalsAsync", StringComparison.Ordinal);
        var end = text.IndexOf("Task<int> CreateDraftAsync", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0);
        end.Should().BeGreaterThan(start);
        var periodQueries = text[start..end];

        periodQueries.Should().NotContain("AddTicks(-1)");
        periodQueries.Should().NotContain("BETWEEN @From AND @To");
        periodQueries.Should().Contain("b.PickupTime >= @From AND b.PickupTime < @ToExclusive");
        periodQueries.Should().Contain("COALESCE(FuelDate, CreatedAt) >= @From AND COALESCE(FuelDate, CreatedAt) < @ToExclusive");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Backend")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Repo root not found");
    }
}
