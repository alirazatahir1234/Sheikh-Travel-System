using FluentAssertions;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

/// <summary>
/// The admin commands and the engine pass as pure decisions. Figures are the design's:
/// Sheikh Travel (Enterprise, 30 units x 5,500, invoice due 17 Nov) and Chand Travels
/// (Starter, 10 units x 1,500, period 21 Nov - 20 Dec).
/// </summary>
public class SubscriptionDecisionsTests
{
    private static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");
    private static readonly DateOnly Today = D("2026-11-28");

    internal static SubscriptionState State(
        SubscriptionStatus status = SubscriptionStatus.Restricted,
        string? dueOn = "2026-11-17",
        string periodStart = "2026-11-09",
        string periodEnd = "2026-12-08",
        string? paidThrough = "2026-11-08",
        string? trialEndsOn = null,
        decimal unitPrice = 5_500m,
        int units = 30,
        int minUnits = 30,
        int unitsInUse = 2,
        bool autoRenew = true,
        bool cancelAtPeriodEnd = false,
        bool manualHold = false,
        string statusChangedOn = "2026-11-25",
        decimal outstanding = 165_000m,
        string tenantCode = "SK-0001",
        int? terminationRequestedBy = null,
        int? pendingPlanVersionId = null,
        BillingCycle cycle = BillingCycle.Monthly)
        => new(
            Id: 11, TenantId: 1, TenantName: "Sheikh Travel", TenantCode: tenantCode, Status: status,
            PlanVersionId: 6, PlanCode: "ENTERPRISE", PlanName: "Enterprise", PlanVersion: 2,
            PricingModel: SubscriptionPlanVersionSeed.PricingPerUnit, Cycle: cycle, CurrencyCode: "PKR",
            UnitPrice: unitPrice, MinUnits: minUnits, LicensedUnits: units,
            QuarterlyDiscountPct: 5m, YearlyDiscountPct: 15m,
            CurrentPeriodStart: D(periodStart), CurrentPeriodEnd: D(periodEnd),
            PaidThrough: paidThrough is null ? null : D(paidThrough),
            TrialEndsOn: trialEndsOn is null ? null : D(trialEndsOn),
            GraceExtendedUntil: null, AutoRenew: autoRenew, CancelAtPeriodEnd: cancelAtPeriodEnd,
            IsManualHold: manualHold, ManualHoldFrom: null, ManualHoldReason: null, IngestDaysOverride: null,
            TimeZoneId: "Asia/Karachi",
            StatusChangedAtUtc: D(statusChangedOn).ToDateTime(new TimeOnly(6, 0), DateTimeKind.Utc),
            PendingPlanVersionId: pendingPlanVersionId, PendingCycle: null, PendingUnits: null,
            TerminationRequestedByUserId: terminationRequestedBy, TerminationRequestedAtUtc: null, TerminationReason: null,
            Rules: LifecycleRules.Default,
            OldestUnpaidDueOn: dueOn is null ? null : D(dueOn),
            Outstanding: dueOn is null ? 0m : outstanding, OpenInvoiceCount: dueOn is null ? 0 : 1,
            UnitsInUse: unitsInUse, RowVersion: [1]);

    private static SubscriptionState Chand() => State(
        SubscriptionStatus.Active, dueOn: null, periodStart: "2026-11-21", periodEnd: "2026-12-20",
        paidThrough: "2026-12-20", unitPrice: 1_500m, units: 10, minUnits: 5, unitsInUse: 2, tenantCode: "CHAND_TRAVELS")
        with { PlanCode = "STARTER", PlanName = "Starter", PlanVersionId = 4 };

    private static PlanVersionInfo Pro(string status = "Published", int minUnits = 10) => new(
        5, "PRO", "Pro", 2, status, SubscriptionPlanVersionSeed.PricingPerUnit, "PKR", 2_500m, 5m, 15m,
        true, true, true, minUnits, LifecycleRules.Default);

    private static SubscriptionStatus After(SubscriptionMutation mutation, DateOnly? on = null)
        => SubscriptionEvaluator.Evaluate(mutation.Next.Snapshot(), on ?? Today);

    // ── Suspend / reactivate ────────────────────────────────────────────────────────────────

    [Fact]
    public void Suspend_puts_a_manual_hold_that_the_evaluator_reads_as_suspended()
    {
        var mutation = SubscriptionDecisions.Suspend(State(), Today, effectiveOn: null, keepIngestDays: 30, "Non-payment");

        mutation.Next.IsManualHold.Should().BeTrue();
        mutation.Next.ManualHoldReason.Should().Be("Non-payment");
        mutation.Next.IngestDaysOverride.Should().Be(30);
        After(mutation).Should().Be(SubscriptionStatus.Suspended);
    }

    [Fact]
    public void A_suspension_for_a_later_date_keeps_today_s_status()
    {
        var mutation = SubscriptionDecisions.Suspend(Chand(), Today, effectiveOn: D("2026-12-05"), null, "Customer request");

        After(mutation).Should().Be(SubscriptionStatus.Active);
        After(mutation, D("2026-12-05")).Should().Be(SubscriptionStatus.Suspended);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Pending)]
    [InlineData(SubscriptionStatus.Expired)]
    [InlineData(SubscriptionStatus.Terminated)]
    public void Only_a_live_subscription_can_be_suspended(SubscriptionStatus status)
    {
        var act = () => SubscriptionDecisions.Suspend(State(status), Today, null, null, "x");

        act.Should().Throw<InvalidSubscriptionTransitionException>();
    }

    [Fact]
    public void Reactivate_lifts_the_hold_and_the_status_follows_what_is_owed()
    {
        var held = State(SubscriptionStatus.Suspended, manualHold: true);

        var mutation = SubscriptionDecisions.Reactivate(held, Today, "Paid by cheque");

        mutation.Next.IsManualHold.Should().BeFalse();
        After(mutation).Should().Be(SubscriptionStatus.Restricted, "the invoice from 17 Nov is still unpaid");
    }

    [Fact]
    public void Reactivate_refuses_a_suspension_that_came_from_non_payment()
    {
        var act = () => SubscriptionDecisions.Reactivate(State(SubscriptionStatus.Suspended), Today, "x");

        act.Should().Throw<SubscriptionRuleException>().WithMessage("*not on a manual hold*");
    }

    // ── Extend ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void A_grace_extension_gives_full_access_back_and_moves_the_dates()
    {
        var mutation = SubscriptionDecisions.Extend(
            State(), Today, ExtensionType.Grace, D("2026-12-05"), canExtendLong: false, "Customer promised payment");

        After(mutation).Should().Be(SubscriptionStatus.PastDue);
        var timeline = mutation.Next.Timeline(Today);
        timeline.ReadOnlyFrom.Should().Be(D("2026-12-06"));
        timeline.SuspendsOn.Should().Be(D("2026-12-13"));
        mutation.Invoices.Should().BeNullOrEmpty("the invoice stays open");
    }

    [Fact]
    public void More_than_seven_days_needs_the_long_extension_permission()
    {
        var act = () => SubscriptionDecisions.Extend(
            State(), Today, ExtensionType.Grace, D("2026-12-09"), canExtendLong: false, "x");
        var allowed = SubscriptionDecisions.Extend(
            State(), Today, ExtensionType.Grace, D("2026-12-09"), canExtendLong: true, "x");

        act.Should().Throw<ForbiddenException>();
        allowed.Next.Timeline(Today).SuspendsOn.Should().Be(D("2026-12-17"));
    }

    [Fact]
    public void A_complimentary_period_moves_paid_through_and_issues_a_zero_credit_note()
    {
        var mutation = SubscriptionDecisions.Extend(
            Chand(), Today, ExtensionType.Complimentary, D("2026-12-27"), canExtendLong: true, "Outage compensation");

        mutation.Next.PaidThrough.Should().Be(D("2026-12-27"));
        mutation.Next.CurrentPeriodEnd.Should().Be(D("2026-12-27"));
        var note = mutation.Invoices!.Single();
        note.Kind.Should().Be(InvoiceDraft.KindCreditNote);
        note.Amount.Should().Be(0m);
    }

    [Fact]
    public void Grace_cannot_be_extended_when_nothing_is_overdue()
    {
        var act = () => SubscriptionDecisions.Extend(Chand(), Today, ExtensionType.Grace, D("2026-12-01"), true, "x");

        act.Should().Throw<SubscriptionRuleException>().WithMessage("*Nothing is overdue*");
    }

    [Fact]
    public void Extending_a_trial_moves_its_end_date()
    {
        var trial = State(SubscriptionStatus.Trial, dueOn: null, paidThrough: null, trialEndsOn: "2026-12-01");

        var mutation = SubscriptionDecisions.Extend(trial, Today, ExtensionType.Grace, D("2026-12-05"), false, "Evaluating");

        mutation.Next.TrialEndsOn.Should().Be(D("2026-12-05"));
        After(mutation, D("2026-12-05")).Should().Be(SubscriptionStatus.Trial);
    }

    // ── Change plan ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void An_immediate_plan_change_invoices_the_prorated_difference()
    {
        var mutation = SubscriptionDecisions.ChangePlan(Chand(), Today, Pro(), BillingCycle.Monthly, 10, immediately: true, "Upgrade");

        var invoice = mutation.Invoices!.Single();
        invoice.Kind.Should().Be(InvoiceDraft.KindInvoice);
        invoice.Amount.Should().Be(7_667m);
        invoice.DueOn.Should().Be(Today, "a plan change is due on receipt");
        invoice.Lines.Select(l => l.Amount).Should().Equal(-11_500m, 19_167m);
        invoice.Lines.Sum(l => l.Amount).Should().Be(invoice.Amount);

        mutation.Next.PlanCode.Should().Be("PRO");
        mutation.Next.UnitPrice.Should().Be(2_500m);
        mutation.Next.RecurringAmount.Should().Be(25_000m);
        mutation.Next.CurrentPeriodEnd.Should().Be(D("2026-12-20"), "the period does not move");
        mutation.SyncModules.Should().BeTrue();
    }

    [Fact]
    public void A_plan_change_at_renewal_is_stored_and_charges_nothing_now()
    {
        var mutation = SubscriptionDecisions.ChangePlan(Chand(), Today, Pro(), BillingCycle.Monthly, 10, immediately: false, "Upgrade");

        mutation.Next.PendingPlanVersionId.Should().Be(5);
        mutation.Next.PlanCode.Should().Be("STARTER");
        mutation.Invoices.Should().BeNullOrEmpty();
        mutation.SyncModules.Should().BeFalse();
    }

    [Fact]
    public void A_downgrade_now_issues_a_credit_note()
    {
        var onPro = Chand() with { PlanCode = "PRO", PlanName = "Pro", PlanVersionId = 5, UnitPrice = 2_500m };
        var starter = Pro() with { Id = 4, PlanCode = "STARTER", PlanName = "Starter", UnitPriceMonthly = 1_500m, MinUnits = 5 };

        var mutation = SubscriptionDecisions.ChangePlan(onPro, Today, starter, BillingCycle.Monthly, 10, true, "Downgrade");

        var note = mutation.Invoices!.Single();
        note.Kind.Should().Be(InvoiceDraft.KindCreditNote);
        note.Amount.Should().Be(7_667m);
    }

    [Fact]
    public void Changing_the_cycle_now_starts_a_new_period_today()
    {
        var mutation = SubscriptionDecisions.ChangePlan(Chand(), Today, Pro(), BillingCycle.Yearly, 10, true, "Yearly prepay");

        mutation.Next.CurrentPeriodStart.Should().Be(Today);
        mutation.Next.CurrentPeriodEnd.Should().Be(D("2027-11-27"));
        // 10 x 2,500 x 12 x 0.85 = 255,000 charged, 11,500 of unused Starter credited.
        mutation.Invoices!.Single().Amount.Should().Be(243_500m);
    }

    [Theory]
    [InlineData(9, "*at least 10 vehicles*")]
    public void Units_below_the_plan_minimum_are_refused(int units, string message)
    {
        var act = () => SubscriptionDecisions.ChangePlan(Chand(), Today, Pro(), BillingCycle.Monthly, units, true, "x");

        act.Should().Throw<SubscriptionRuleException>().WithMessage(message);
    }

    [Fact]
    public void Units_below_what_is_in_use_are_refused()
    {
        var busy = Chand() with { UnitsInUse = 12 };

        var act = () => SubscriptionDecisions.ChangePlan(busy, Today, Pro(), BillingCycle.Monthly, 10, true, "x");

        act.Should().Throw<SubscriptionRuleException>().WithMessage("*12 vehicles are in use*");
    }

    [Fact]
    public void A_draft_plan_version_cannot_be_assigned()
    {
        var act = () => SubscriptionDecisions.ChangePlan(Chand(), Today, Pro(status: "Draft"), BillingCycle.Monthly, 10, true, "x");

        act.Should().Throw<SubscriptionRuleException>().WithMessage("*published*");
    }

    [Fact]
    public void A_trial_changes_plan_without_any_invoice()
    {
        var trial = Chand() with { Status = SubscriptionStatus.Trial, TrialEndsOn = D("2026-12-01"), PaidThrough = null };

        var mutation = SubscriptionDecisions.ChangePlan(trial, Today, Pro(), BillingCycle.Monthly, 10, true, "Chosen plan");

        mutation.Next.PlanCode.Should().Be("PRO");
        mutation.Invoices.Should().BeNullOrEmpty();
    }

    // ── Cancel / terminate ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Cancel_at_period_end_can_be_undone_before_the_end()
    {
        var cancelled = SubscriptionDecisions.CancelAtPeriodEnd(Chand(), Today, "Closing the business");
        After(cancelled).Should().Be(SubscriptionStatus.Cancelled);
        cancelled.Next.AutoRenew.Should().BeFalse();

        var undone = SubscriptionDecisions.UndoCancel(cancelled.Next, Today, "Changed their mind");
        After(undone).Should().Be(SubscriptionStatus.Active);
        undone.Next.AutoRenew.Should().BeTrue();

        var tooLate = () => SubscriptionDecisions.UndoCancel(cancelled.Next, D("2026-12-21"), "x");
        tooLate.Should().Throw<SubscriptionRuleException>().WithMessage("*already ended*");
    }

    [Fact]
    public void Terminate_needs_the_tenant_code_typed()
    {
        var expired = State(SubscriptionStatus.Expired, dueOn: null, statusChangedOn: "2026-08-01");

        var act = () => SubscriptionDecisions.Terminate(expired, Today, DateTime.UtcNow, 7, "wrong", "x");

        act.Should().Throw<SubscriptionRuleException>().WithMessage("*SK-0001*");
    }

    [Fact]
    public void Terminate_is_a_request_first_and_only_a_second_person_carries_it_out()
    {
        var expired = State(SubscriptionStatus.Expired, dueOn: null, autoRenew: false,
            periodStart: "2026-07-02", periodEnd: "2026-08-01", statusChangedOn: "2026-08-02");

        var request = SubscriptionDecisions.Terminate(expired, Today, DateTime.UtcNow, actorUserId: 7, "sk-0001", "Left the platform");
        request.Next.Status.Should().Be(SubscriptionStatus.Expired);
        request.Next.TerminationRequestedByUserId.Should().Be(7);
        request.ReleaseDevices.Should().BeFalse();

        var sameUser = () => SubscriptionDecisions.Terminate(request.Next, Today, DateTime.UtcNow, 7, "SK-0001", "x");
        sameUser.Should().Throw<SubscriptionRuleException>().WithMessage("*second approver*");

        var approved = SubscriptionDecisions.Terminate(request.Next, Today, DateTime.UtcNow, actorUserId: 8, "SK-0001", "Confirmed");
        approved.Next.Status.Should().Be(SubscriptionStatus.Terminated);
        approved.ReleaseDevices.Should().BeTrue();
    }

    [Fact]
    public void Terminate_waits_for_the_retention_period()
    {
        var recentlyExpired = State(SubscriptionStatus.Expired, dueOn: null, autoRenew: false,
            periodStart: "2026-10-15", periodEnd: "2026-11-13", statusChangedOn: "2026-11-14");

        var act = () => SubscriptionDecisions.Terminate(recentlyExpired, Today, DateTime.UtcNow, 7, "SK-0001", "x");

        act.Should().Throw<SubscriptionRuleException>().WithMessage("*12 Feb 2027*");
    }

    [Fact]
    public void An_active_subscription_cannot_be_terminated()
    {
        var act = () => SubscriptionDecisions.Terminate(Chand(), Today, DateTime.UtcNow, 7, "CHAND_TRAVELS", "x");

        act.Should().Throw<InvalidSubscriptionTransitionException>();
    }

    // ── Trial / activate ────────────────────────────────────────────────────────────────────

    [Fact]
    public void Start_trial_uses_the_plan_s_trial_days()
    {
        var pending = State(SubscriptionStatus.Pending, dueOn: null, paidThrough: null);

        var mutation = SubscriptionDecisions.StartTrial(pending, Today, trialDays: null, "New signup");

        mutation.Next.Status.Should().Be(SubscriptionStatus.Trial);
        mutation.Next.TrialEndsOn.Should().Be(D("2026-12-12"));
        SubscriptionStateMachine.CanMove(SubscriptionStatus.Pending, mutation.Next.Status).Should().BeTrue();
    }

    [Fact]
    public void Activating_a_trial_starts_a_period_today_and_raises_its_invoice()
    {
        var trial = State(SubscriptionStatus.Trial, dueOn: null, paidThrough: null, trialEndsOn: "2026-12-01");

        var mutation = SubscriptionDecisions.Activate(trial, Today, "Converted");

        mutation.Next.Status.Should().Be(SubscriptionStatus.Active);
        mutation.Next.TrialEndsOn.Should().BeNull();
        mutation.Next.CurrentPeriodStart.Should().Be(Today);
        mutation.Next.CurrentPeriodEnd.Should().Be(D("2026-12-27"));
        var invoice = mutation.Invoices!.Single();
        invoice.Source.Should().Be(InvoiceDraft.SourceRenewal);
        invoice.Amount.Should().Be(165_000m);
        invoice.DueOn.Should().Be(D("2026-12-12"));
    }

    [Fact]
    public void Activate_refuses_while_an_old_invoice_is_past_its_grace()
    {
        var expired = State(SubscriptionStatus.Expired, dueOn: "2026-10-01");

        var act = () => SubscriptionDecisions.Activate(expired, Today, "x");

        act.Should().Throw<SubscriptionRuleException>().WithMessage("*still unpaid*");
    }

    [Fact]
    public void An_active_subscription_cannot_be_activated_again()
    {
        var act = () => SubscriptionDecisions.Activate(Chand(), Today, "x");

        act.Should().Throw<InvalidSubscriptionTransitionException>();
    }

    // ── Engine ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void The_engine_raises_the_next_invoice_seven_days_before_the_period_ends()
    {
        var sheikh = State();

        SubscriptionDecisions.Tick(sheikh, D("2026-11-30"), null).Should().BeNull("the lead time is not reached");

        var tick = SubscriptionDecisions.Tick(sheikh, D("2026-12-01"), null)!;
        var invoice = tick.Invoices!.Single();
        invoice.PeriodStart.Should().Be(D("2026-12-09"));
        invoice.PeriodEnd.Should().Be(D("2027-01-08"));
        invoice.Amount.Should().Be(165_000m);
        invoice.IssuedOn.Should().Be(D("2026-12-01"));
        invoice.DueOn.Should().Be(D("2026-12-15"));
        tick.Next.CurrentPeriodEnd.Should().Be(D("2026-12-08"), "the period itself rolls on the day after it ends");
    }

    [Fact]
    public void The_engine_rolls_the_period_the_day_after_it_ends()
    {
        var tick = SubscriptionDecisions.Tick(Chand(), D("2026-12-21"), null)!;

        tick.Next.CurrentPeriodStart.Should().Be(D("2026-12-21"));
        tick.Next.CurrentPeriodEnd.Should().Be(D("2027-01-20"));
        tick.Events.Should().Contain(e => e.EventType == "Renewed");
    }

    [Fact]
    public void A_scheduled_plan_change_is_applied_when_the_period_rolls()
    {
        var scheduled = Chand() with { PendingPlanVersionId = 5, PendingUnits = 12 };

        var tick = SubscriptionDecisions.Tick(scheduled, D("2026-12-21"), Pro())!;

        tick.Next.PlanCode.Should().Be("PRO");
        tick.Next.LicensedUnits.Should().Be(12);
        tick.Next.PendingPlanVersionId.Should().BeNull();
        tick.SyncModules.Should().BeTrue();
        tick.Invoices!.First().Amount.Should().Be(30_000m, "12 x 2,500 on the new plan");
    }

    [Fact]
    public void The_invoice_raised_ahead_of_a_scheduled_change_already_uses_the_new_plan()
    {
        var scheduled = Chand() with { PendingPlanVersionId = 5, PendingUnits = 10 };

        var tick = SubscriptionDecisions.Tick(scheduled, D("2026-12-13"), Pro())!;

        tick.Invoices!.Single().Amount.Should().Be(25_000m);
        tick.Next.PlanCode.Should().Be("STARTER", "the plan itself changes only at renewal");
    }

    [Theory]
    [InlineData(SubscriptionStatus.Suspended, true, false, false)]
    [InlineData(SubscriptionStatus.Active, false, false, false)] // auto-renew off
    [InlineData(SubscriptionStatus.Active, true, true, false)]   // cancel at period end
    [InlineData(SubscriptionStatus.Active, true, false, true)]   // manual hold
    [InlineData(SubscriptionStatus.Trial, true, false, false)]
    [InlineData(SubscriptionStatus.Expired, true, false, false)]
    public void A_subscription_that_does_not_renew_gets_no_invoice(
        SubscriptionStatus status, bool autoRenew, bool cancel, bool hold)
    {
        var state = Chand() with { Status = status, AutoRenew = autoRenew, CancelAtPeriodEnd = cancel, IsManualHold = hold };

        SubscriptionDecisions.Tick(state, D("2026-12-21"), null).Should().BeNull();
    }

    // ── Notices ─────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("2026-11-10", "subscription_invoice_reminder")] // 7 days before
    [InlineData("2026-11-14", "subscription_invoice_reminder")] // 3 days before
    [InlineData("2026-11-17", "subscription_invoice_reminder")] // due today
    public void Reminders_go_out_on_the_configured_days(string today, string code)
    {
        var active = State(SubscriptionStatus.Active);

        var notices = SubscriptionDecisions.NoticesDue(active, D(today), "INV-2026-000141", 165_000m, D("2026-11-17"));

        notices.Should().ContainSingle(n => n.Code == code);
    }

    [Fact]
    public void No_reminder_between_the_configured_days()
        => SubscriptionDecisions.NoticesDue(State(SubscriptionStatus.Active), D("2026-11-12"), "INV-2026-000141", 165_000m, D("2026-11-17"))
            .Should().BeEmpty();

    [Fact]
    public void Each_dunning_stage_has_its_own_notice_with_a_stable_key()
    {
        var pastDue = SubscriptionDecisions.NoticesDue(State(SubscriptionStatus.PastDue), D("2026-11-18"), "INV-2026-000141", 165_000m, D("2026-11-17"));
        var restricted = SubscriptionDecisions.NoticesDue(State(SubscriptionStatus.Restricted), D("2026-11-25"), "INV-2026-000141", 165_000m, D("2026-11-17"));
        var final = SubscriptionDecisions.NoticesDue(State(SubscriptionStatus.Restricted), D("2026-11-30"), "INV-2026-000141", 165_000m, D("2026-11-17"));
        var suspended = SubscriptionDecisions.NoticesDue(State(SubscriptionStatus.Suspended, statusChangedOn: "2026-12-02"), D("2026-12-02"), "INV-2026-000141", 165_000m, D("2026-11-17"));

        pastDue.Single().Message.Should().Contain("read-only on 25 Nov 2026");
        restricted.Select(n => n.Code).Should().Equal("subscription_restricted");
        final.Select(n => n.Code).Should().Equal("subscription_restricted", "subscription_suspension_soon");
        final.Last().Message.Should().Contain("PKR 165,000");
        suspended.Single().Code.Should().Be("subscription_suspended");

        // The same stage on another day gives the same key, so a notice is sent once.
        var restrictedNextDay = SubscriptionDecisions.NoticesDue(State(SubscriptionStatus.Restricted), D("2026-11-26"), "INV-2026-000141", 165_000m, D("2026-11-17"));
        restrictedNextDay.Single().DedupeKey.Should().Be(restricted.Single().DedupeKey);
    }
}
