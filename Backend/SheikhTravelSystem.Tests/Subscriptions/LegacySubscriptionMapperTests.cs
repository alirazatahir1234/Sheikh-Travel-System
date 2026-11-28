using FluentAssertions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

/// <summary>
/// The data migration's mapping, checked against the design's own expectation:
/// "Sheikh Travel Active/Expired -> Restricted (suspends 2026-12-02)".
/// </summary>
public class LegacySubscriptionMapperTests
{
    private static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");
    private static DateTime T(string iso) => DateTime.Parse(iso, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);

    private static readonly DateOnly Today = D("2026-11-28");

    private static LegacySubscription Legacy(
        string? status = "Active", string? cycle = "Monthly", bool autoRenew = true,
        string? start = "2026-06-09", string? end = null, string? trialEnd = null,
        string? paidThrough = null, decimal? monthlyAmount = null)
        => new(7, status, cycle, autoRenew,
            start is null ? null : T(start), end is null ? null : T(end),
            trialEnd is null ? null : T(trialEnd), paidThrough is null ? null : T(paidThrough), monthlyAmount);

    private static LegacyInvoice Paid(int id, string number, string issued, decimal amount = 25_000m)
        => new(id, number, amount, "Paid", T(issued), T(issued).AddDays(14), T(issued).AddDays(3), null, null);

    /// <summary>The four invoices the design lists for Sheikh Travel.</summary>
    private static List<LegacyInvoice> SheikhTravelInvoices() =>
    [
        Paid(1, "INV-0001-202604", "2026-04-09"),
        Paid(2, "INV-0001-202605", "2026-05-09"),
        Paid(3, "INV-0001-202606", "2026-06-09"),
        new(4, "SUB-0001-20261103173041", 165_000m, "Overdue", T("2026-11-03T17:30:41Z"), T("2026-11-17T17:30:41Z"),
            null, T("2026-11-09"), T("2026-12-09"))
    ];

    [Fact]
    public void The_designs_example_tenant_becomes_restricted_and_suspends_on_2_Dec()
    {
        // The live screen showed "Expired / login blocked", "Active" and a Yearly cycle at once.
        var mapped = LegacySubscriptionMapper.Map(
            Legacy(status: "Expired", cycle: "Yearly", paidThrough: "2026-08-09"),
            SheikhTravelInvoices(), LifecycleRules.Default, Today);

        mapped.Status.Should().Be(SubscriptionStatus.Restricted);
        mapped.Cycle.Should().Be(BillingCycle.Monthly, "the open invoice covers one month");
        mapped.CurrentPeriodStart.Should().Be(D("2026-11-09"));
        mapped.CurrentPeriodEnd.Should().Be(D("2026-12-08"));
        mapped.PaidThrough.Should().Be(D("2026-11-08"));
        mapped.OldestUnpaidDueOn.Should().Be(D("2026-11-17"));
        mapped.StatusChangedOn.Should().Be(D("2026-11-25"), "read-only started the day after grace ended");
        mapped.RecurringPeriodAmount.Should().Be(165_000m);
        mapped.IsManualHold.Should().BeFalse();
    }

    [Fact]
    public void Old_invoices_get_an_inclusive_monthly_service_period_and_new_status_names()
    {
        var mapped = LegacySubscriptionMapper.Map(Legacy(), SheikhTravelInvoices(), LifecycleRules.Default, Today);

        var june = mapped.Invoices.Single(i => i.Id == 3);
        june.PeriodStart.Should().Be(D("2026-06-09"));
        june.PeriodEnd.Should().Be(D("2026-07-08"));
        june.Status.Should().Be("Paid");
        june.AmountPaid.Should().Be(25_000m);

        var open = mapped.Invoices.Single(i => i.Id == 4);
        open.Status.Should().Be("Open", "overdue is derived from the due date, not stored");
        open.AmountPaid.Should().Be(0m);
        open.PeriodEnd.Should().Be(D("2026-12-08"));
        open.DueOn.Should().Be(D("2026-11-17"));
    }

    [Fact]
    public void An_admin_suspension_is_kept_as_a_manual_hold()
    {
        var mapped = LegacySubscriptionMapper.Map(
            Legacy(status: "Suspended"), [Paid(1, "INV-0007-202611", "2026-11-10")], LifecycleRules.Default, Today);

        mapped.Status.Should().Be(SubscriptionStatus.Suspended);
        mapped.IsManualHold.Should().BeTrue();
    }

    [Fact]
    public void A_cancelled_subscription_keeps_access_to_the_end_of_its_period_with_renewal_off()
    {
        var mapped = LegacySubscriptionMapper.Map(
            Legacy(status: "Cancelled"), [Paid(1, "INV-0007-202611", "2026-11-10")], LifecycleRules.Default, Today);

        mapped.Status.Should().Be(SubscriptionStatus.Cancelled);
        mapped.CancelAtPeriodEnd.Should().BeTrue();
        mapped.AutoRenew.Should().BeFalse();
        mapped.CurrentPeriodEnd.Should().Be(D("2026-12-09"));
    }

    [Fact]
    public void A_trial_without_payment_stays_a_trial_until_its_end_date()
    {
        var mapped = LegacySubscriptionMapper.Map(
            Legacy(status: "Trial", start: "2026-11-17", trialEnd: "2026-12-01"), [], LifecycleRules.Default, Today);

        mapped.Status.Should().Be(SubscriptionStatus.Trial);
        mapped.TrialEndsOn.Should().Be(D("2026-12-01"));
        mapped.PaidThrough.Should().BeNull();
    }

    [Fact]
    public void A_trial_that_ended_unpaid_is_expired()
    {
        var mapped = LegacySubscriptionMapper.Map(
            Legacy(status: "Trial", start: "2026-10-01", trialEnd: "2026-10-15"), [], LifecycleRules.Default, Today);

        mapped.Status.Should().Be(SubscriptionStatus.Expired);
        mapped.StatusChangedOn.Should().Be(D("2026-10-16"));
    }

    [Fact]
    public void An_active_tenant_without_invoices_keeps_running_in_the_period_that_contains_today()
    {
        var mapped = LegacySubscriptionMapper.Map(
            Legacy(start: "2026-06-21", end: "2026-07-21", monthlyAmount: 15_000m), [], LifecycleRules.Default, Today);

        mapped.Status.Should().Be(SubscriptionStatus.Active);
        mapped.CurrentPeriodStart.Should().Be(D("2026-11-21"));
        mapped.CurrentPeriodEnd.Should().Be(D("2026-12-20"));
        mapped.RecurringPeriodAmount.Should().Be(15_000m);
    }

    [Fact]
    public void An_expired_tenant_with_nothing_owed_is_not_revived_by_the_migration()
    {
        var mapped = LegacySubscriptionMapper.Map(
            Legacy(status: "Expired", start: "2026-10-15"),
            [Paid(1, "INV-0007-202610", "2026-10-15")], LifecycleRules.Default, Today);

        mapped.Status.Should().Be(SubscriptionStatus.Expired);
        mapped.AutoRenew.Should().BeFalse();
        mapped.CurrentPeriodEnd.Should().Be(D("2026-11-14"));
        mapped.StatusChangedOn.Should().Be(D("2026-11-15"));
    }

    [Fact]
    public void A_void_invoice_is_ignored_for_periods_and_dunning()
    {
        var voided = new LegacyInvoice(9, "SUB-0007-1", 50_000m, "Void", T("2026-10-01"), T("2026-10-15"), null, T("2026-10-01"), T("2026-11-01"));

        var mapped = LegacySubscriptionMapper.Map(
            Legacy(start: "2026-11-10", end: "2026-12-10"), [voided], LifecycleRules.Default, Today);

        mapped.Status.Should().Be(SubscriptionStatus.Active);
        mapped.OldestUnpaidDueOn.Should().BeNull();
        mapped.Invoices.Single().Status.Should().Be("Void");
    }

    [Fact]
    public void An_invoice_just_past_due_is_past_due_with_full_access()
    {
        var open = new LegacyInvoice(5, "SUB-0007-2", 50_000m, "Pending", T("2026-11-09"), T("2026-11-23"), null, T("2026-11-16"), T("2026-12-16"));

        var mapped = LegacySubscriptionMapper.Map(Legacy(), [open], LifecycleRules.Default, Today);

        mapped.Status.Should().Be(SubscriptionStatus.PastDue);
        mapped.StatusChangedOn.Should().Be(D("2026-11-24"));
        SubscriptionEvaluator.AccessFor(mapped.Status).Should().Be(AccessLevel.Full);
    }
}
