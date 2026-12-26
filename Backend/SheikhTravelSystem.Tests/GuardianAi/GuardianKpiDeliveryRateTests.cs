using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

/// <summary>
/// QA R3-SEC-08: the "alert delivery" KPI read 30%, or even 0%, while escalation deliveries were simply still on
/// their way, because every row counted in the denominator. Only finished deliveries are measured now.
/// <see cref="RateFor"/> counts rows the way the KPI query does: COUNT where Status IN each status list.
/// </summary>
public class GuardianKpiDeliveryRateTests
{
    private static decimal RateFor(params (string Status, int Count)[] rows) =>
        GuardianSecurityRepository.DeliveryRatePercent(
            delivered: rows.Where(r => GuardianSecurityRepository.DeliveredDeliveryStatuses.Contains(r.Status)).Sum(r => r.Count),
            finished: rows.Where(r => GuardianSecurityRepository.FinishedDeliveryStatuses.Contains(r.Status)).Sum(r => r.Count));

    [Theory]
    [InlineData("Pending")]
    [InlineData("Queued")]
    [InlineData("Dispatching")]
    [InlineData("RetryPending")]
    public void A_delivery_still_on_its_way_is_not_measured(string status)
    {
        GuardianSecurityRepository.FinishedDeliveryStatuses.Should().NotContain(status);
        GuardianSecurityRepository.DeliveredDeliveryStatuses.Should().NotContain(status);
    }

    [Fact]
    public void Every_delivered_status_is_also_a_finished_one() =>
        GuardianSecurityRepository.FinishedDeliveryStatuses.Should()
            .Contain(GuardianSecurityRepository.DeliveredDeliveryStatuses);

    [Fact]
    public void Deliveries_in_flight_do_not_pull_the_rate_down() =>
        // Was 3 / 10 = 30% although nothing had failed.
        RateFor(("Sent", 3), ("Queued", 4), ("Dispatching", 1), ("RetryPending", 2)).Should().Be(100m);

    [Fact]
    public void Nothing_finished_yet_reads_100_not_0() =>
        RateFor(("Queued", 5), ("RetryPending", 2)).Should().Be(100m);

    [Fact]
    public void No_deliveries_at_all_reads_100() =>
        RateFor().Should().Be(100m);

    [Theory]
    [InlineData("Failed")]
    [InlineData("NoAnswer")]
    [InlineData("Unconfigured")]
    public void A_finished_delivery_that_reached_nobody_counts_against_the_rate(string status) =>
        RateFor(("Sent", 3), (status, 1), ("Queued", 6)).Should().Be(75m);

    [Fact]
    public void An_acknowledged_delivery_counts_as_delivered() =>
        RateFor(("Acknowledged", 1), ("Failed", 2)).Should().Be(33.3m);
}
