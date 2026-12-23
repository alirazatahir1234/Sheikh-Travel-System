using FluentAssertions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

/// <summary>
/// SG-47: an exact yearly price per company (PKR 17,000 a year), and revenue figures that come from
/// the subscriptions and the payments: MRR = yearly / 12, ARR = the yearly value, collected = money in.
/// The price in these tests is sample data; no price is set in code.
/// </summary>
public class SubscriptionAnnualPricingTests
{
    private static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    private const decimal Year = 17_000m;

    /// <summary>A company on a flat plan billed once a year at <paramref name="yearly"/>.</summary>
    private static SubscriptionState Annual(
        SubscriptionStatus status = SubscriptionStatus.Active, decimal yearly = Year, int units = 25,
        string periodStart = "2026-12-01", string periodEnd = "2027-11-30", string? dueOn = null, decimal outstanding = 0m,
        int tenantId = 1)
        => SubscriptionDecisionsTests.State(
                status, dueOn: dueOn, periodStart: periodStart, periodEnd: periodEnd, paidThrough: dueOn is null ? periodEnd : null,
                unitPrice: 1_500m, units: units, minUnits: 1, cycle: BillingCycle.Yearly, outstanding: outstanding)
            with
            {
                TenantId = tenantId,
                PricingModel = SubscriptionPlanVersionSeed.PricingFlat,
                UnitPriceYearly = yearly
            };

    private static PlanVersionInfo FlatPlan(decimal? yearly) => new(
        9, "STARTER", "Starter", 3, "Published", SubscriptionPlanVersionSeed.PricingFlat, "PKR", 1_500m, 5m, 15m,
        true, false, true, 1, LifecycleRules.Default) { PriceYearly = yearly };

    // ── Price ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void A_yearly_price_is_charged_as_it_is_once_a_year_whatever_the_fleet_size_on_a_flat_plan()
    {
        FlatPlan(Year).PeriodAmount(units: 1, BillingCycle.Yearly).Should().Be(17_000m);
        FlatPlan(Year).PeriodAmount(units: 40, BillingCycle.Yearly).Should().Be(17_000m);
        FlatPlan(16_500m).PeriodAmount(units: 3, BillingCycle.Yearly).Should().Be(16_500m, "staff can change it to 16,500");
    }

    [Fact]
    public void A_yearly_price_is_never_discounted_again_or_rebuilt_from_the_monthly_price()
        => SubscriptionPricing.PeriodAmount(1_500m, 17_000m, 1, BillingCycle.Yearly, 15m, "PKR").Should().Be(17_000m);

    [Fact]
    public void Monthly_billing_and_plans_without_a_yearly_price_are_priced_as_before()
    {
        FlatPlan(Year).PeriodAmount(1, BillingCycle.Monthly).Should().Be(1_500m);
        FlatPlan(null).PeriodAmount(1, BillingCycle.Yearly).Should().Be(15_300m, "1,500 × 12 less 15%");
        FlatPlan(0m).PeriodAmount(1, BillingCycle.Yearly).Should().Be(15_300m, "0 means not set");
    }

    [Fact]
    public void A_per_vehicle_yearly_price_counts_vehicles()
        => (FlatPlan(10_000m) with { PricingModel = SubscriptionPlanVersionSeed.PricingPerUnit })
            .PeriodAmount(units: 5, BillingCycle.Yearly).Should().Be(50_000m);

    [Fact]
    public void A_subscription_keeps_its_own_yearly_price_when_the_plan_changes_later()
    {
        var s = Annual(yearly: Year);
        s.RecurringAmount.Should().Be(17_000m);
        s.MonthlyRecurring.Should().Be(1_416.67m);
    }

    // ── Invoices and dates ───────────────────────────────────────────────────────────────────

    [Fact]
    public void One_company_paying_17000_a_year_is_invoiced_17000_once_for_twelve_months()
    {
        var invoice = SubscriptionDecisions.RenewalInvoice(Annual(), D("2026-12-01"), D("2027-11-30"), D("2026-12-01"));

        invoice.Amount.Should().Be(17_000m);
        invoice.Lines.Should().ContainSingle().Which.Amount.Should().Be(17_000m);
        invoice.PeriodStart.Should().Be(D("2026-12-01"));
        invoice.PeriodEnd.Should().Be(D("2027-11-30"));
    }

    [Fact]
    public void Manual_activation_runs_for_twelve_months_and_invoices_the_year()
    {
        var pending = Annual(SubscriptionStatus.Pending);

        var mutation = SubscriptionDecisions.Activate(pending, D("2026-12-17"), "Paid by bank transfer");

        mutation.Next.Status.Should().Be(SubscriptionStatus.Active);
        mutation.Next.CurrentPeriodStart.Should().Be(D("2026-12-17"));
        mutation.Next.CurrentPeriodEnd.Should().Be(D("2027-12-16"));
        mutation.Invoices!.Should().ContainSingle().Which.Amount.Should().Be(17_000m);
    }

    [Fact]
    public void Renewal_after_twelve_months_opens_the_next_year_with_one_invoice()
    {
        var s = Annual(periodStart: "2025-12-17", periodEnd: "2026-12-16");

        var mutation = SubscriptionDecisions.Tick(s, D("2026-12-17"), null)!;

        mutation.Next.CurrentPeriodStart.Should().Be(D("2026-12-17"));
        mutation.Next.CurrentPeriodEnd.Should().Be(D("2027-12-16"));
        mutation.Invoices!.Should().ContainSingle().Which.Amount.Should().Be(17_000m);
    }

    [Fact]
    public void Nothing_is_invoiced_in_the_middle_of_a_paid_year()
        => SubscriptionDecisions.Tick(Annual(), D("2027-03-15"), null).Should().BeNull();

    [Fact]
    public void A_year_without_auto_renew_expires_after_its_last_day_not_after_a_month()
    {
        var s = Annual() with { AutoRenew = false };

        SubscriptionEvaluator.Evaluate(s.Snapshot(), D("2027-01-15")).Should().Be(SubscriptionStatus.Active);
        SubscriptionEvaluator.Evaluate(s.Snapshot(), D("2027-11-30")).Should().Be(SubscriptionStatus.Active);
        SubscriptionEvaluator.Evaluate(s.Snapshot(), D("2027-12-01")).Should().Be(SubscriptionStatus.Expired);
    }

    [Fact]
    public void The_dates_card_says_when_it_expires_and_when_it_renews()
    {
        var dates = SubscriptionViewBuilder.Dates(Annual(), D("2026-12-17"));
        dates.ExpiresOn.Should().Be(D("2027-11-30"));
        dates.RenewsOn.Should().Be(D("2027-12-01"));

        SubscriptionViewBuilder.Dates(Annual() with { AutoRenew = false }, D("2026-12-17")).RenewsOn.Should().BeNull();
        SubscriptionViewBuilder.Dates(Annual(SubscriptionStatus.Trial) with { TrialEndsOn = D("2026-12-31") }, D("2026-12-17"))
            .ExpiresOn.Should().Be(D("2026-12-31"));
    }

    // ── Payment status and paid to date ───────────────────────────────────────────────────────

    private static SubscriptionPaymentDto Payment(decimal amount, string status = "Completed", int? invoiceId = 70, string currency = "PKR")
        => new(1, D("2026-12-02"), amount, currency, "Bank", "REF", invoiceId, "INV-70", null, false, "Staff", status);

    [Fact]
    public void Payment_status_reads_paid_due_partly_paid_or_overdue()
    {
        var today = D("2026-12-17");
        SubscriptionViewBuilder.PaymentStatus(Annual(), today, null, [Payment(17_000m)]).Should().Be(SubscriptionPaymentStatus.Paid);
        SubscriptionViewBuilder.PaymentStatus(Annual(), today, null, []).Should().Be(SubscriptionPaymentStatus.NothingDue);

        var due = Annual(dueOn: "2026-12-24", outstanding: 17_000m);
        SubscriptionViewBuilder.PaymentStatus(due, today, 70, []).Should().Be(SubscriptionPaymentStatus.Due);
        SubscriptionViewBuilder.PaymentStatus(due, today, 70, [Payment(5_000m)]).Should().Be(SubscriptionPaymentStatus.PartiallyPaid);

        var overdue = Annual(dueOn: "2026-12-10", outstanding: 17_000m);
        SubscriptionViewBuilder.PaymentStatus(overdue, today, 70, []).Should().Be(SubscriptionPaymentStatus.Overdue);
    }

    [Fact]
    public void Paid_to_date_counts_completed_payments_in_the_billing_currency_only()
        => SubscriptionViewBuilder.PaidToDate(Annual(),
            [Payment(17_000m), Payment(17_000m, "Refunded"), Payment(500m, "Pending"), Payment(90m, currency: "AED")])
            .Should().Be(17_000m);

    // ── Revenue figures ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void One_company_at_17000_a_year_is_mrr_1416_67_and_arr_17000()
    {
        var kpis = SubscriptionViewBuilder.Kpis([Annual()], Now, null);

        kpis.Mrr.Should().ContainSingle().Which.Should().Be(new CurrencyAmountDto("PKR", 1_416.67m));
        kpis.Arr.Should().ContainSingle().Which.Should().Be(new CurrencyAmountDto("PKR", 17_000m));
    }

    [Fact]
    public void Ten_companies_at_17000_a_year_are_mrr_14166_67_and_arr_170000()
    {
        var states = Enumerable.Range(1, 10).Select(i => Annual(tenantId: i)).ToList();

        var kpis = SubscriptionViewBuilder.Kpis(states, Now, null);

        kpis.Mrr.Single().Amount.Should().Be(14_166.67m, "added before rounding, not 10 × 1,416.67");
        kpis.Arr.Single().Amount.Should().Be(170_000m);
    }

    [Fact]
    public void Trials_pending_and_expired_subscriptions_are_not_recurring_revenue()
    {
        var kpis = SubscriptionViewBuilder.Kpis(
            [Annual(tenantId: 1), Annual(SubscriptionStatus.Trial, tenantId: 2), Annual(SubscriptionStatus.Pending, tenantId: 3),
             Annual(SubscriptionStatus.Expired, tenantId: 4)], Now, null);

        kpis.Arr.Single().Amount.Should().Be(17_000m);
        kpis.Expired.Should().Be(1);
    }

    [Fact]
    public void Monthly_and_yearly_companies_add_up_in_one_mrr_and_arr()
    {
        var monthly = SubscriptionDecisionsTests.State(SubscriptionStatus.Active, dueOn: null, unitPrice: 1_500m, units: 2, minUnits: 1)
            with { TenantId = 2 };

        var kpis = SubscriptionViewBuilder.Kpis([Annual(), monthly], Now, null);

        kpis.Mrr.Single().Amount.Should().Be(4_416.67m);  // 1,416.67 + 3,000
        kpis.Arr.Single().Amount.Should().Be(53_000m);    // 17,000 + 36,000
    }

    [Fact]
    public void Collected_and_pending_come_from_payments_and_open_invoices_per_currency()
    {
        var pending = Annual(dueOn: "2026-12-24", outstanding: 17_000m, tenantId: 2);

        var kpis = SubscriptionViewBuilder.Kpis([Annual(), pending], Now, null,
            [new CollectedTotal("PKR", 17_000m, 34_000m), new CollectedTotal("AED", 0m, 1_200m)]);

        kpis.CollectedThisMonth.Should().ContainSingle().Which.Should().Be(new CurrencyAmountDto("PKR", 17_000m));
        kpis.CollectedAllTime.Should().BeEquivalentTo([new CurrencyAmountDto("PKR", 34_000m), new CurrencyAmountDto("AED", 1_200m)]);
        kpis.Outstanding.Single().Amount.Should().Be(17_000m);
    }

    [Fact]
    public void An_annual_payment_is_not_shown_as_monthly_cash()
    {
        // The money collected is the year's 17,000; the monthly figure is only MRR.
        var kpis = SubscriptionViewBuilder.Kpis([Annual()], Now, null, [new CollectedTotal("PKR", 17_000m, 17_000m)]);
        kpis.CollectedThisMonth.Single().Amount.Should().Be(17_000m);
        kpis.Mrr.Single().Amount.Should().Be(1_416.67m);
    }

    [Fact]
    public void This_month_starts_at_midnight_Pakistan_time()
    {
        var (start, startUtc) = SubscriptionViewBuilder.RevenueMonth(new DateTimeOffset(2026, 11, 30, 19, 30, 0, TimeSpan.Zero));
        start.Should().Be(D("2026-12-01"), "19:30 UTC on 30 Nov is already 1 Dec in Pakistan");
        startUtc.Should().Be(new DateTime(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc));
    }

    // ── Defaults ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void New_companies_are_offered_yearly_billing_first()
        => new SheikhTravelSystem.Application.Features.Tenants.ProvisionTenantCommand().BillingCycle
            .Should().Be(SubscriptionBillingCycle.Yearly);
}
