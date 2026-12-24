using FluentAssertions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

/// <summary>
/// Paid modules next to a plan: 10 vehicles on Pro (2,500 each) plus TravelNexus at 6,000 and Cargo at 8,000
/// a month, period 1 - 30 Nov. One subscription, one renewal date, one invoice with a line per module.
/// </summary>
public class PaidModuleDecisionsTests
{
    private const string Travel = TenantModuleCatalog.TravelAgencyModuleCode;
    private const string Cargo = TenantModuleCatalog.CargoClearanceModuleCode;

    private static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");

    private static SubscriptionState Active(params SubscriptionAddOn[] addOns) => SubscriptionDecisionsTests.State(
        SubscriptionStatus.Active, dueOn: null, periodStart: "2026-11-01", periodEnd: "2026-11-30", paidThrough: "2026-11-30",
        unitPrice: 2_500m, units: 10, minUnits: 10)
        with { PlanCode = "PRO", PlanName = "Pro", PlanVersionId = 5, AddOns = addOns };

    private static SubscriptionAddOn TravelAddOn(string? endsOn = null) => new(Travel, 6_000m, null, D("2026-11-01"), endsOn is null ? null : D(endsOn));
    private static SubscriptionAddOn CargoAddOn() => new(Cargo, 8_000m, null, D("2026-11-01"));

    private static PlanVersionInfo Plan(
        int id = 5, string code = "PRO", string name = "Pro", string pricing = SubscriptionPlanVersionSeed.PricingPerUnit,
        decimal price = 2_500m, string currency = "PKR", string[]? modules = null, AddOnPrice[]? addOns = null)
        => new(id, code, name, 2, "Published", pricing, currency, price, 5m, 15m, true, true, true, 1, LifecycleRules.Default)
        {
            Modules = modules ?? ["DASHBOARD", "ACCESS", "FLEET", "GPS"],
            AddOnPrices = addOns ?? [new AddOnPrice(Travel, 6_000m), new AddOnPrice(Cargo, 8_000m)]
        };

    [Fact]
    public void The_recurring_amount_is_the_plan_plus_every_paid_module_that_renews()
    {
        Active().RecurringAmount.Should().Be(25_000m);
        Active(TravelAddOn()).RecurringAmount.Should().Be(31_000m);
        Active(TravelAddOn(), CargoAddOn()).RecurringAmount.Should().Be(39_000m);
        Active(TravelAddOn(endsOn: "2026-11-30")).RecurringAmount.Should().Be(25_000m, "it is not billed again");
    }

    [Fact]
    public void The_renewal_invoice_has_the_plan_and_one_line_per_paid_module()
    {
        var invoice = SubscriptionDecisions.RenewalInvoice(Active(TravelAddOn(), CargoAddOn()), D("2026-12-01"), D("2026-12-31"), D("2026-11-24"));

        invoice.Amount.Should().Be(39_000m);
        invoice.Lines.Select(l => l.Amount).Should().Equal(25_000m, 6_000m, 8_000m);
        invoice.Lines[1].Description.Should().StartWith("TravelNexus");
    }

    [Fact]
    public void A_yearly_module_costs_twelve_months_less_the_plan_discount_or_its_own_yearly_price()
    {
        var yearly = Active() with { Cycle = BillingCycle.Yearly };
        yearly.AddOnAmount(TravelAddOn()).Should().Be(61_200m, "6,000 x 12 less 15%");
        yearly.AddOnAmount(TravelAddOn() with { PriceYearly = 60_000m }).Should().Be(60_000m);
    }

    [Fact]
    public void Adding_a_module_mid_period_invoices_only_the_days_left()
    {
        var mutation = SubscriptionDecisions.AddPaidModule(Active(), D("2026-11-16"), Plan(), "travel_agency", "Customer asked");

        mutation.Next.AddOns.Should().ContainSingle(a => a.ModuleCode == Travel && a.PriceMonthly == 6_000m && a.Renews);
        mutation.SyncModules.Should().BeTrue();
        var invoice = mutation.Invoices.Should().ContainSingle().Subject;
        invoice.Amount.Should().Be(3_000m, "15 of 30 days");
        invoice.CurrencyCode.Should().Be("PKR");
        mutation.Next.RecurringAmount.Should().Be(31_000m);
    }

    [Fact]
    public void Adding_a_module_after_the_renewal_invoice_went_out_also_bills_that_period()
    {
        var state = Active() with { NextPeriodInvoiced = true };
        var invoice = SubscriptionDecisions.AddPaidModule(state, D("2026-11-28"), Plan(), Travel, "x").Invoices.Single();

        invoice.Lines.Select(l => l.Amount).Should().Equal(600m, 6_000m);
        invoice.Amount.Should().Be(6_600m);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Trial)]
    [InlineData(SubscriptionStatus.Pending)]
    public void Nothing_is_invoiced_before_the_company_pays_for_its_plan(SubscriptionStatus status)
        => SubscriptionDecisions.AddPaidModule(Active() with { Status = status }, D("2026-11-16"), Plan(), Travel, "x").Invoices.Should().BeEmpty();

    [Fact]
    public void A_module_that_cannot_be_sold_is_refused_with_the_reason()
    {
        void Refused(SubscriptionState state, PlanVersionInfo plan, string because)
            => FluentActions.Invoking(() => SubscriptionDecisions.AddPaidModule(state, D("2026-11-16"), plan, Travel, "x"))
                .Should().Throw<SubscriptionRuleException>().WithMessage(because);

        Refused(Active(TravelAddOn()), Plan(), "*already a paid module*");
        Refused(Active(), Plan(modules: ["GPS", Travel]), "*already part of the Pro plan*");
        Refused(Active(), Plan(addOns: []), "*no price*");
        Refused(Active(), Plan(addOns: [new AddOnPrice(Travel, 0m)]), "*no price*");
        Refused(Active() with { Status = SubscriptionStatus.Suspended }, Plan(), "*Suspended*");
        Refused(Active() with { CancelAtPeriodEnd = true }, Plan(), "*Undo the cancellation*");
        Refused(Active() with { PendingPlanVersionId = 9 }, Plan(), "*plan change is waiting*");
        Refused(Active() with { CurrencyCode = "USD" }, Plan(), "*billed in USD*");
    }

    [Fact]
    public void Ending_a_module_keeps_it_until_the_paid_period_ends_and_then_drops_it()
    {
        var ending = SubscriptionDecisions.EndPaidModule(Active(TravelAddOn(), CargoAddOn()), D("2026-11-16"), Travel, "Not needed");
        ending.Invoices.Should().BeEmpty();
        ending.Next.AddOns.Single(a => a.ModuleCode == Travel).EndsOn.Should().Be(D("2026-11-30"));
        ending.Next.AddOns.Single(a => a.ModuleCode == Travel).IsInForce(D("2026-11-30")).Should().BeTrue();

        var renewed = SubscriptionDecisions.Tick(ending.Next, D("2026-12-01"), null);
        renewed.Next.AddOns.Select(a => a.ModuleCode).Should().Equal(Cargo);
        renewed.SyncModules.Should().BeTrue();
        renewed.Invoices.Where(i => i.Kind == InvoiceDraft.KindInvoice).Should().OnlyContain(i => i.Amount == 33_000m);
    }

    [Fact]
    public void Ending_a_module_after_the_next_period_was_invoiced_credits_that_period()
    {
        var state = Active(TravelAddOn()) with { NextPeriodInvoiced = true };
        var note = SubscriptionDecisions.EndPaidModule(state, D("2026-11-28"), Travel, "x").Invoices.Single();
        note.Kind.Should().Be(InvoiceDraft.KindCreditNote);
        note.Amount.Should().Be(6_000m);
    }

    [Fact]
    public void Ending_during_a_trial_takes_effect_today_and_adding_an_ending_module_resumes_it_free_of_charge()
    {
        SubscriptionDecisions.EndPaidModule(Active(TravelAddOn()) with { Status = SubscriptionStatus.Trial }, D("2026-11-16"), Travel, "x")
            .Next.AddOns.Should().BeEmpty();

        var resumed = SubscriptionDecisions.AddPaidModule(Active(TravelAddOn("2026-11-30")), D("2026-11-20"), Plan(), Travel, "x");
        resumed.Invoices.Should().BeEmpty("the period is already paid");
        resumed.Next.AddOns.Single().Renews.Should().BeTrue();
    }

    [Fact]
    public void Moving_to_a_plan_that_includes_the_module_credits_it_and_stops_charging_for_it()
    {
        var target = Plan(id: 9, code: "MAX", name: "Max", price: 4_000m, modules: ["GPS", "FLEET", Travel]);
        var mutation = SubscriptionDecisions.ChangePlan(
            Active(TravelAddOn(), CargoAddOn()), D("2026-11-16"), target, BillingCycle.Monthly, 10, immediately: true, "Upgrade");

        mutation.Next.AddOns.Select(a => a.ModuleCode).Should().Equal(Cargo);
        mutation.Next.RecurringAmount.Should().Be(48_000m);
        mutation.Invoices.Sum(i => i.Kind == InvoiceDraft.KindCreditNote ? -i.Amount : i.Amount)
            .Should().Be(20_000m - 12_500m - 3_000m, "half a period of the new plan, less the old plan and less TravelNexus");
    }

    [Fact]
    public void A_flat_plan_without_gps_does_not_ask_about_vehicles()
    {
        var travelOnly = Plan(id: 12, code: ProductPlanSeed.TravelStarter, name: "TravelNexus Starter",
            pricing: SubscriptionPlanVersionSeed.PricingFlat, price: 8_000m, modules: ["DASHBOARD", "ACCESS", Travel]);
        var inUse = Active() with { UnitsInUse = 7 };

        FluentActions.Invoking(() => SubscriptionDecisions.ChangePlan(inUse, D("2026-11-16"), travelOnly, BillingCycle.Monthly, 1, true, "x"))
            .Should().NotThrow();
        FluentActions.Invoking(() => SubscriptionDecisions.ChangePlan(inUse, D("2026-11-16"), Plan(id: 8), BillingCycle.Monthly, 5, true, "x"))
            .Should().Throw<SubscriptionRuleException>("a GPS plan still covers every vehicle in use");
    }

    // ── What the company ends up with ───────────────────────────────────────────────────────

    private static IReadOnlySet<string> Licensed(string[] plan, SubscriptionAddOn[] addOns, params (string Kind, string Key)[] overrides)
        => EntitlementBuilder.LicensedModules(new EntitlementData(
            Active(addOns), plan.Select(m => new PlanModuleRecord(m, false)).ToList(), [],
            overrides.Select((o, i) => new OverrideRecord(i, 1, o.Kind, o.Key, null, D("2026-11-01"), null, OverrideRecord.StatusActive,
                "x", null, null, default, null, null, null)).ToList(),
            new UsageCounts(0, 0, 0, 0, 0), null, null, 0m, null), D("2026-11-16"));

    [Fact]
    public void Each_product_plan_gives_its_product_and_the_foundation_only()
    {
        foreach (var plan in ProductPlanSeed.All)
        {
            var product = plan.PlanCode.StartsWith("CARGO") ? Cargo : Travel;
            Licensed(plan.Modules, []).Should().BeEquivalentTo("DASHBOARD", "ACCESS", product);
        }
    }

    [Fact]
    public void Gps_brings_fleet_and_alerts_go_with_gps()
    {
        Licensed(["GPS", "ALERTS", "ALERT_SOS"], []).Should().Contain(["FLEET", "DASHBOARD", "ACCESS", "ALERTS", "ALERT_SOS"]);
        Licensed(["GPS", "FLEET", "ALERTS", "ALERT_SOS", "CRM"], [], (OverrideRecord.KindRemoveModule, "GPS"))
            .Should().BeEquivalentTo("DASHBOARD", "ACCESS", "FLEET", "CRM");
        Licensed(["GPS", "ALERT_SOS"], []).Should().NotContain("ALERTS", "a switched-off parent stays off");
    }

    [Fact]
    public void A_paid_module_works_while_it_is_in_force()
    {
        Licensed(["GPS"], [TravelAddOn()]).Should().Contain(Travel);
        Licensed(["GPS"], [TravelAddOn(endsOn: "2026-11-10")]).Should().NotContain(Travel);
    }

    [Fact]
    public void An_unpaid_travel_or_cargo_company_can_still_open_its_records()
        => EntitlementResolver.EffectiveModules(new HashSet<string> { Travel, Cargo, "ACCESS" }, SubscriptionStatus.Restricted)
            .Should().Contain([Travel, Cargo]);
}
