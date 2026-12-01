using FluentAssertions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

public class SubscriptionPricingTests
{
    private static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");

    [Fact]
    public void Immediate_plan_change_is_prorated_by_day()
    {
        // Design S8: Starter 10 x 1,500 -> Pro 10 x 2,500, period 21 Nov - 20 Dec, changed on 28 Nov.
        var quote = SubscriptionPricing.QuoteImmediateChange(
            D("2026-11-21"), D("2026-12-20"), D("2026-11-28"),
            oldPeriodAmount: 15_000m, newPeriodAmount: 25_000m, "PKR");

        quote.DaysInPeriod.Should().Be(30);
        quote.DaysLeft.Should().Be(23);
        quote.CreditUnused.Should().Be(11_500m);
        quote.ChargeNew.Should().Be(19_167m);
        quote.NetDue.Should().Be(7_667m);
    }

    [Fact]
    public void A_downgrade_gives_a_negative_net_that_becomes_a_credit_note()
    {
        var quote = SubscriptionPricing.QuoteImmediateChange(
            D("2026-11-21"), D("2026-12-20"), D("2026-11-28"),
            oldPeriodAmount: 25_000m, newPeriodAmount: 15_000m, "PKR");

        quote.NetDue.Should().Be(-7_667m);
    }

    [Fact]
    public void A_change_after_the_period_end_charges_nothing()
    {
        var quote = SubscriptionPricing.QuoteImmediateChange(
            D("2026-11-21"), D("2026-12-20"), D("2026-12-25"), 15_000m, 25_000m, "PKR");

        quote.DaysLeft.Should().Be(0);
        quote.NetDue.Should().Be(0m);
    }

    [Theory]
    [InlineData(BillingCycle.Monthly, 0, 2_500)]
    [InlineData(BillingCycle.Quarterly, 5, 7_125)]
    [InlineData(BillingCycle.Yearly, 15, 25_500)]
    public void Cycle_price_per_vehicle_applies_the_cycle_discount(BillingCycle cycle, int discountPct, int expected)
        => SubscriptionPricing.UnitPriceForCycle(2_500m, cycle, discountPct, "PKR").Should().Be(expected);

    [Fact]
    public void A_yearly_subscription_counts_one_twelfth_towards_monthly_revenue()
    {
        var yearly = SubscriptionPricing.PeriodAmount(2_500m, 15, BillingCycle.Yearly, 15m, "PKR");

        yearly.Should().Be(382_500m);
        SubscriptionPricing.MonthlyEquivalent(yearly, BillingCycle.Yearly, "PKR").Should().Be(31_875m);
    }

    [Theory]
    [InlineData(30, 2, 30)]  // minimum commitment
    [InlineData(5, 12, 12)]  // more active licences than the minimum
    [InlineData(0, 0, 1)]    // never bill zero units
    public void Billable_units_are_the_larger_of_minimum_and_active_licences(int minUnits, int active, int expected)
        => SubscriptionPricing.BillableUnits(minUnits, active).Should().Be(expected);

    [Fact]
    public void Rupees_are_whole_numbers_and_other_currencies_keep_cents()
    {
        SubscriptionPricing.Round(19_166.67m, "PKR").Should().Be(19_167m);
        SubscriptionPricing.Round(19_166.675m, "USD").Should().Be(19_166.68m);
    }

    [Theory]
    [InlineData("2026-11-09", BillingCycle.Monthly, "2026-12-08")]
    [InlineData("2026-11-09", BillingCycle.Quarterly, "2027-02-08")]
    [InlineData("2026-01-01", BillingCycle.Yearly, "2026-12-31")]
    public void A_service_period_ends_the_day_before_the_next_one_starts(string start, BillingCycle cycle, string end)
        => BillingCycleText.PeriodEnd(D(start), cycle).Should().Be(D(end));

    [Theory]
    [InlineData("Yearly", BillingCycle.Yearly)]
    [InlineData("annual", BillingCycle.Yearly)]
    [InlineData("Quarterly", BillingCycle.Quarterly)]
    [InlineData("", BillingCycle.Monthly)]
    [InlineData("weekly", BillingCycle.Monthly)]
    public void Billing_cycle_text_falls_back_to_monthly(string text, BillingCycle expected)
        => BillingCycleText.ParseOr(text).Should().Be(expected);
}

public class EntitlementResolverTests
{
    private static readonly string[] Plan = ["DASHBOARD", "FLEET", "GPS", "ALERTS", "ALERT_SOS", "RENTAL", "CRM", "ACCESS"];

    [Fact]
    public void Licensed_modules_are_the_plan_plus_added_minus_removed()
    {
        var licensed = EntitlementResolver.LicensedModules(Plan, addOverrides: ["TRAVEL_AGENCY"], removeOverrides: ["crm"]);

        licensed.Should().Contain("TRAVEL_AGENCY").And.NotContain("CRM");
        licensed.Should().HaveCount(Plan.Length);
    }

    [Fact]
    public void A_restricted_tenant_keeps_core_modules_alerts_and_billing()
    {
        var licensed = EntitlementResolver.LicensedModules(Plan, [], []);

        EntitlementResolver.EffectiveModules(licensed, SubscriptionStatus.Restricted)
            .Should().BeEquivalentTo(["DASHBOARD", "FLEET", "GPS", "ALERTS", "ALERT_SOS", "ACCESS", "BILLING"]);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Suspended)]
    [InlineData(SubscriptionStatus.Expired)]
    [InlineData(SubscriptionStatus.Pending)]
    public void A_blocked_tenant_has_billing_and_nothing_else(SubscriptionStatus status)
        => EntitlementResolver.EffectiveModules(EntitlementResolver.LicensedModules(Plan, [], []), status)
            .Should().BeEquivalentTo(["BILLING"]);

    [Fact]
    public void A_terminated_tenant_has_no_modules_at_all()
        => EntitlementResolver.EffectiveModules(EntitlementResolver.LicensedModules(Plan, [], []), SubscriptionStatus.Terminated)
            .Should().BeEmpty();

    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.PastDue)]
    [InlineData(SubscriptionStatus.Trial)]
    [InlineData(SubscriptionStatus.Cancelled)]
    public void Full_access_states_get_every_licensed_module(SubscriptionStatus status)
        => EntitlementResolver.EffectiveModules(EntitlementResolver.LicensedModules(Plan, [], []), status)
            .Should().BeEquivalentTo([.. Plan, "BILLING"]);

    [Theory]
    [InlineData("RENTAL", SubscriptionStatus.Restricted, "Restricted")]
    [InlineData("GPS", SubscriptionStatus.Restricted, null)]
    [InlineData("ALERT_POWER_CUT", SubscriptionStatus.Restricted, null)]
    [InlineData("GPS", SubscriptionStatus.Suspended, "Suspended")]
    [InlineData("BILLING", SubscriptionStatus.Suspended, null)]
    [InlineData("RENTAL", SubscriptionStatus.PastDue, null)]
    public void A_licensed_module_reports_why_it_is_blocked(string module, SubscriptionStatus status, string? reason)
        => EntitlementResolver.BlockedReason(module, status).Should().Be(reason);

    [Fact]
    public void An_override_wins_over_the_plan_limit_even_when_it_means_unlimited()
    {
        EntitlementResolver.Limit(planLimit: 2_000, hasOverride: true, overrideValue: 3_000).Should().Be(3_000);
        EntitlementResolver.Limit(planLimit: 25, hasOverride: true, overrideValue: null).Should().BeNull();
        EntitlementResolver.Limit(planLimit: 25, hasOverride: false, overrideValue: null).Should().Be(25);
    }

    [Theory]
    [InlineData(29, 1, 30, false)]
    [InlineData(30, 1, 30, true)]
    [InlineData(500, 1, null, false)] // unlimited
    public void Capacity_is_checked_against_the_effective_limit(int used, int adding, int? limit, bool exceeds)
        => EntitlementResolver.WouldExceed(used, adding, limit).Should().Be(exceeds);

    [Theory]
    [InlineData(18, 20, true)]
    [InlineData(17, 20, false)]
    [InlineData(5, null, false)]
    public void Usage_warns_from_ninety_percent(int used, int? limit, bool near)
        => EntitlementResolver.IsNearLimit(used, limit).Should().Be(near);
}

public class SubscriptionBannerBuilderTests
{
    private static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");

    private static readonly BannerInvoice Invoice = new("INV-2026-000141", 165_000m, "PKR", D("2026-11-17"));

    private static SubscriptionBanner? Banner(SubscriptionStatus status, string today, string? trialEndsOn = null, BannerInvoice? invoice = null)
    {
        var snapshot = new SubscriptionSnapshot(
            1, 7, status, LifecycleRules.Default, D("2026-11-09"), D("2026-12-08"), D("2026-11-08"),
            trialEndsOn is null ? null : D(trialEndsOn), invoice?.DueOn ?? Invoice.DueOn, null,
            AutoRenew: true, CancelAtPeriodEnd: status == SubscriptionStatus.Cancelled, IsManualHold: false,
            ManualHoldFrom: null, StatusChangedOn: D("2026-11-09"), TimeZoneId: "Asia/Karachi");
        var timeline = SubscriptionEvaluator.Timeline(snapshot, D(today));
        return SubscriptionBannerBuilder.Build(
            status, timeline, LifecycleRules.Default, D(today), snapshot.CurrentPeriodEnd,
            snapshot.TrialEndsOn, invoice ?? Invoice, 165_000m, "PKR");
    }

    [Fact]
    public void Trial_banner_names_the_end_date_and_can_be_dismissed()
    {
        var banner = Banner(SubscriptionStatus.Trial, "2026-11-28", trialEndsOn: "2026-12-01")!;

        banner.BillingMessage.Should().Be("Your trial ends on 1 Dec. Choose a plan to keep tracking without interruption.");
        banner.Dismissible.Should().BeTrue();
    }

    [Fact]
    public void Active_banner_appears_inside_the_reminder_window_and_shows_the_amount_to_billing_users_only()
    {
        var banner = Banner(SubscriptionStatus.Active, "2026-11-12")!;

        banner.Code.Should().Be("INVOICE_DUE");
        banner.BillingMessage.Should().Be("Invoice INV-2026-000141 for PKR 165,000 is due on 17 Nov.");
        banner.UserMessage.Should().NotContain("165,000").And.Contain("17 Nov");
    }

    [Fact]
    public void Active_with_an_invoice_due_far_ahead_shows_no_banner()
        => Banner(SubscriptionStatus.Active, "2026-11-05").Should().BeNull();

    [Fact]
    public void Past_due_banner_counts_the_days_and_names_the_read_only_date()
    {
        var banner = Banner(SubscriptionStatus.PastDue, "2026-11-20")!;

        banner.BillingMessage.Should().Be("Payment is 3 days overdue. Your account becomes read-only on 25 Nov.");
        banner.Dismissible.Should().BeFalse();
    }

    [Fact]
    public void Restricted_banner_names_the_suspension_date()
    {
        var banner = Banner(SubscriptionStatus.Restricted, "2026-11-28")!;

        banner.BillingMessage.Should().Be(
            "Read-only: live map and vehicle records still work. Service will be suspended on 2 Dec.");
        banner.SuspendsOn.Should().Be(D("2026-12-02"));
    }

    [Fact]
    public void Two_days_before_suspension_the_banner_turns_into_a_final_notice()
    {
        var banner = Banner(SubscriptionStatus.Restricted, "2026-11-30")!;

        banner.Code.Should().Be("SUSPENSION_SOON");
        banner.BillingMessage.Should().Be("Suspension in 2 days. Settle PKR 165,000 or contact billing to keep access.");
        banner.UserMessage.Should().NotContain("165,000");
    }

    [Fact]
    public void Cancelled_banner_names_the_last_day()
        => Banner(SubscriptionStatus.Cancelled, "2026-11-28")!.BillingMessage
            .Should().Be("Your subscription ends on 8 Dec.");

    [Fact]
    public void A_date_in_another_year_carries_the_year()
        => SubscriptionBannerBuilder.Day(D("2027-01-01"), D("2026-11-28")).Should().Be("1 Jan 2027");

    [Theory]
    [InlineData(165000, "PKR", "PKR 165,000")]
    [InlineData(1234.5, "usd", "USD 1,234.50")]
    public void Money_is_written_as_code_then_amount(decimal amount, string currency, string expected)
        => SubscriptionBannerBuilder.Money(amount, currency).Should().Be(expected);
}
