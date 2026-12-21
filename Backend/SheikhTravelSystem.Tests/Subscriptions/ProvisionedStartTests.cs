using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

public class ProvisionedStartTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);
    private const int InvoiceLeadDays = 7;

    [Fact]
    public void Null_start_gives_today()
    {
        var result = ProvisionedStart.Resolve(null, Today, BillingCycle.Monthly, InvoiceLeadDays, trialDays: 0);
        Assert.Equal(Today, result);
    }

    [Fact]
    public void Monthly_20_days_back_allowed()
    {
        var start = Today.AddDays(-20);
        var result = ProvisionedStart.Resolve(start, Today, BillingCycle.Monthly, InvoiceLeadDays, trialDays: 0);
        Assert.Equal(start, result);
    }

    [Fact]
    public void Monthly_start_where_period_end_minus_lead_equals_today_is_refused()
    {
        // Monthly period end = start + 1 month - 1 day.
        // We want periodEnd - 7 == today, i.e. start + 1 month - 1 day - 7 == today.
        // start = today - 1 month + 1 day + 7 = today - ~22 days (depends on month length).
        // Let's compute: periodEnd = start.AddMonths(1).AddDays(-1). We need periodEnd - 7 <= today.
        // Start = Nov 28, periodEnd = Dec 27, Dec 27 - 7 = Dec 20 = today. Boundary: refused.
        var start = new DateOnly(2026, 11, 28);
        var ex = Assert.Throws<SubscriptionRuleException>(
            () => ProvisionedStart.Resolve(start, Today, BillingCycle.Monthly, InvoiceLeadDays, trialDays: 0));
        Assert.Contains("too far back", ex.Message);
    }

    [Fact]
    public void Yearly_31_days_back_allowed()
    {
        var start = Today.AddDays(-31);
        var result = ProvisionedStart.Resolve(start, Today, BillingCycle.Yearly, InvoiceLeadDays, trialDays: 0);
        Assert.Equal(start, result);
    }

    [Fact]
    public void Yearly_32_days_back_refused()
    {
        var start = Today.AddDays(-32);
        var ex = Assert.Throws<SubscriptionRuleException>(
            () => ProvisionedStart.Resolve(start, Today, BillingCycle.Yearly, InvoiceLeadDays, trialDays: 0));
        Assert.Contains("31 days", ex.Message);
    }

    [Fact]
    public void One_day_ahead_treated_as_today()
    {
        var start = Today.AddDays(1);
        var result = ProvisionedStart.Resolve(start, Today, BillingCycle.Monthly, InvoiceLeadDays, trialDays: 0);
        Assert.Equal(Today, result);
    }

    [Fact]
    public void Two_days_ahead_refused()
    {
        var start = Today.AddDays(2);
        var ex = Assert.Throws<SubscriptionRuleException>(
            () => ProvisionedStart.Resolve(start, Today, BillingCycle.Monthly, InvoiceLeadDays, trialDays: 0));
        Assert.Contains("future", ex.Message);
    }

    [Fact]
    public void Trial_plan_with_start_older_than_trial_refused()
    {
        // 14-day trial, start 15 days ago: trial would end yesterday.
        var start = Today.AddDays(-15);
        var ex = Assert.Throws<SubscriptionRuleException>(
            () => ProvisionedStart.Resolve(start, Today, BillingCycle.Monthly, InvoiceLeadDays, trialDays: 14));
        Assert.Contains("trial", ex.Message);
    }

    [Fact]
    public void Trial_plan_with_recent_start_allowed()
    {
        // 14-day trial, start 5 days ago: trial ends in 9 days.
        var start = Today.AddDays(-5);
        var result = ProvisionedStart.Resolve(start, Today, BillingCycle.Monthly, InvoiceLeadDays, trialDays: 14);
        Assert.Equal(start, result);
    }
}
