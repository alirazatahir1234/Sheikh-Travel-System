using FluentAssertions;
using SheikhTravelSystem.Application.Common;

namespace SheikhTravelSystem.Tests.Common;

public class SubscriptionBillingCycleTests
{
    [Theory]
    [InlineData("Monthly", "Monthly")]
    [InlineData("yearly", "Yearly")]
    [InlineData("Yearly", "Yearly")]
    [InlineData("annual", "Yearly")]
    public void TryNormalize_accepts_aliases(string input, string expected)
        => SubscriptionBillingCycle.TryNormalize(input).Should().Be(expected);

    [Fact]
    public void Default_IsYearly_for_new_companies()
        => SubscriptionBillingCycle.Default.Should().Be(SubscriptionBillingCycle.Yearly);

    [Fact]
    public void PeriodEnd_Yearly_is_the_day_before_the_same_date_next_year()
        => SubscriptionBillingCycle.PeriodEnd(new DateTime(2026, 11, 12), "Yearly")
            .Should().Be(new DateTime(2027, 11, 11));

    [Fact]
    public void PeriodEnd_Monthly_is_the_day_before_the_same_date_next_month()
        => SubscriptionBillingCycle.PeriodEnd(new DateTime(2026, 11, 12), "Monthly")
            .Should().Be(new DateTime(2026, 12, 11));

    [Theory]
    [InlineData("Monthly")]
    [InlineData("Yearly")]
    public void PeriodEnd_matches_the_subscription_engine(string cycle)
    {
        var start = new DateOnly(2026, 1, 31);
        var engine = SheikhTravelSystem.Application.Features.Subscriptions.Rules.BillingCycleText.PeriodEnd(
            start, SheikhTravelSystem.Application.Features.Subscriptions.Rules.BillingCycleText.ParseOr(cycle));
        SubscriptionBillingCycle.PeriodEnd(start.ToDateTime(TimeOnly.MinValue), cycle)
            .Should().Be(engine.ToDateTime(TimeOnly.MinValue));
    }
}
