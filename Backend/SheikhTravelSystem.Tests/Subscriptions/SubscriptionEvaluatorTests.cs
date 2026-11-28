using FluentAssertions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions;

/// <summary>
/// Table tests for the lifecycle rules. The dates are the design's worked example
/// (invoice due 17 Nov 2026, period 9 Nov – 8 Dec 2026, default rules).
/// </summary>
public class SubscriptionEvaluatorTests
{
    private static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");

    private static SubscriptionSnapshot Monthly(
        SubscriptionStatus status = SubscriptionStatus.Active,
        string? dueOn = "2026-11-17",
        string periodStart = "2026-11-09",
        string periodEnd = "2026-12-08",
        string? paidThrough = "2026-11-08",
        string? trialEndsOn = null,
        string? graceExtendedUntil = null,
        bool autoRenew = true,
        bool cancelAtPeriodEnd = false,
        bool manualHold = false,
        string? manualHoldFrom = null,
        string statusChangedOn = "2026-11-09",
        LifecycleRules? rules = null)
        => new(
            Id: 1,
            TenantId: 7,
            Status: status,
            Rules: rules ?? LifecycleRules.Default,
            CurrentPeriodStart: D(periodStart),
            CurrentPeriodEnd: D(periodEnd),
            PaidThrough: paidThrough is null ? null : D(paidThrough),
            TrialEndsOn: trialEndsOn is null ? null : D(trialEndsOn),
            OldestUnpaidDueOn: dueOn is null ? null : D(dueOn),
            GraceExtendedUntil: graceExtendedUntil is null ? null : D(graceExtendedUntil),
            AutoRenew: autoRenew,
            CancelAtPeriodEnd: cancelAtPeriodEnd,
            IsManualHold: manualHold,
            ManualHoldFrom: manualHoldFrom is null ? null : D(manualHoldFrom),
            StatusChangedOn: D(statusChangedOn),
            TimeZoneId: "Asia/Karachi");

    [Theory]
    [InlineData("2026-11-10", SubscriptionStatus.Active)]     // before the due date
    [InlineData("2026-11-17", SubscriptionStatus.Active)]     // due day itself is not late
    [InlineData("2026-11-18", SubscriptionStatus.PastDue)]    // day 1
    [InlineData("2026-11-24", SubscriptionStatus.PastDue)]    // day 7, last day of grace
    [InlineData("2026-11-25", SubscriptionStatus.Restricted)] // day 8
    [InlineData("2026-12-01", SubscriptionStatus.Restricted)] // day 14
    [InlineData("2026-12-02", SubscriptionStatus.Suspended)]  // day 15
    [InlineData("2027-03-30", SubscriptionStatus.Suspended)]  // stays suspended; never terminates on its own
    public void Dunning_follows_the_default_rules(string today, SubscriptionStatus expected)
        => SubscriptionEvaluator.Evaluate(Monthly(), D(today)).Should().Be(expected);

    [Fact]
    public void Worked_example_is_restricted_on_28_Nov_with_every_date_known_in_advance()
    {
        var snapshot = Monthly();
        var today = D("2026-11-28");

        SubscriptionEvaluator.Evaluate(snapshot, today).Should().Be(SubscriptionStatus.Restricted);

        var timeline = SubscriptionEvaluator.Timeline(snapshot, today);
        timeline.GraceEndsOn.Should().Be(D("2026-11-24"));
        timeline.ReadOnlyFrom.Should().Be(D("2026-11-25"));
        timeline.SuspendsOn.Should().Be(D("2026-12-02"));
        timeline.IngestStopsOn.Should().Be(D("2027-01-01"));
        timeline.TerminationEligibleOn.Should().Be(D("2027-03-02"));
        timeline.NextInvoiceOn.Should().Be(D("2026-12-01"));
    }

    [Fact]
    public void A_grace_extension_restores_full_access_and_moves_both_dates()
    {
        var snapshot = Monthly(graceExtendedUntil: "2026-12-09");

        SubscriptionEvaluator.Evaluate(snapshot, D("2026-11-28")).Should().Be(SubscriptionStatus.PastDue);

        var timeline = SubscriptionEvaluator.Timeline(snapshot, D("2026-11-28"));
        timeline.ReadOnlyFrom.Should().Be(D("2026-12-10"));
        timeline.SuspendsOn.Should().Be(D("2026-12-17"));
        SubscriptionEvaluator.Evaluate(snapshot, D("2026-12-10")).Should().Be(SubscriptionStatus.Restricted);
        SubscriptionEvaluator.Evaluate(snapshot, D("2026-12-17")).Should().Be(SubscriptionStatus.Suspended);
    }

    [Fact]
    public void An_extension_shorter_than_the_plan_grace_changes_nothing()
    {
        var snapshot = Monthly(graceExtendedUntil: "2026-11-20");

        SubscriptionEvaluator.Timeline(snapshot, D("2026-11-28")).GraceEndsOn.Should().Be(D("2026-11-24"));
    }

    [Fact]
    public void Nothing_overdue_means_active()
        => SubscriptionEvaluator.Evaluate(Monthly(dueOn: null), D("2026-11-28")).Should().Be(SubscriptionStatus.Active);

    [Fact]
    public void A_manual_hold_stays_suspended_even_when_nothing_is_owed()
    {
        var snapshot = Monthly(dueOn: null, manualHold: true);

        SubscriptionEvaluator.Evaluate(snapshot, D("2026-11-28")).Should().Be(SubscriptionStatus.Suspended);
        SubscriptionEvaluator.Evaluate(snapshot, D("2027-06-01")).Should().Be(SubscriptionStatus.Suspended);
    }

    [Fact]
    public void A_manual_hold_set_for_a_later_date_starts_on_that_date()
    {
        var snapshot = Monthly(dueOn: null, manualHold: true, manualHoldFrom: "2026-12-01");

        SubscriptionEvaluator.Evaluate(snapshot, D("2026-11-30")).Should().Be(SubscriptionStatus.Active);
        SubscriptionEvaluator.Evaluate(snapshot, D("2026-12-01")).Should().Be(SubscriptionStatus.Suspended);
    }

    [Theory]
    [InlineData("2026-11-20", SubscriptionStatus.Trial)]
    [InlineData("2026-12-01", SubscriptionStatus.Trial)]   // last trial day
    [InlineData("2026-12-02", SubscriptionStatus.Expired)] // trial ended without payment
    public void A_trial_runs_to_its_end_date_then_expires(string today, SubscriptionStatus expected)
    {
        var snapshot = Monthly(SubscriptionStatus.Trial, dueOn: null, paidThrough: null, trialEndsOn: "2026-12-01");

        SubscriptionEvaluator.Evaluate(snapshot, D(today)).Should().Be(expected);
    }

    [Fact]
    public void A_paid_trial_is_active()
    {
        var snapshot = Monthly(SubscriptionStatus.Trial, dueOn: null, paidThrough: "2026-12-08", trialEndsOn: "2026-12-01");

        SubscriptionEvaluator.Evaluate(snapshot, D("2026-12-05")).Should().Be(SubscriptionStatus.Active);
    }

    [Theory]
    [InlineData("2026-12-08", SubscriptionStatus.Cancelled)] // last day of the period
    [InlineData("2026-12-09", SubscriptionStatus.Expired)]
    public void Cancel_at_period_end_keeps_access_until_the_period_ends(string today, SubscriptionStatus expected)
    {
        var snapshot = Monthly(dueOn: null, cancelAtPeriodEnd: true);

        SubscriptionEvaluator.Evaluate(snapshot, D(today)).Should().Be(expected);
    }

    [Fact]
    public void Without_auto_renew_the_subscription_expires_after_the_period()
    {
        var snapshot = Monthly(dueOn: null, autoRenew: false);

        SubscriptionEvaluator.Evaluate(snapshot, D("2026-12-08")).Should().Be(SubscriptionStatus.Active);
        SubscriptionEvaluator.Evaluate(snapshot, D("2026-12-09")).Should().Be(SubscriptionStatus.Expired);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Pending)]
    [InlineData(SubscriptionStatus.Terminated)]
    public void Pending_and_terminated_are_never_moved_by_the_evaluator(SubscriptionStatus status)
        => SubscriptionEvaluator.Evaluate(Monthly(status), D("2027-01-15")).Should().Be(status);

    [Theory]
    [InlineData(SubscriptionStatus.Pending, AccessLevel.BillingOnly)]
    [InlineData(SubscriptionStatus.Trial, AccessLevel.Full)]
    [InlineData(SubscriptionStatus.Active, AccessLevel.Full)]
    [InlineData(SubscriptionStatus.PastDue, AccessLevel.Full)]
    [InlineData(SubscriptionStatus.Restricted, AccessLevel.ReadOnly)]
    [InlineData(SubscriptionStatus.Suspended, AccessLevel.BillingOnly)]
    [InlineData(SubscriptionStatus.Cancelled, AccessLevel.Full)]
    [InlineData(SubscriptionStatus.Expired, AccessLevel.BillingOnly)]
    [InlineData(SubscriptionStatus.Terminated, AccessLevel.None)]
    public void Every_status_has_one_access_level(SubscriptionStatus status, AccessLevel expected)
        => SubscriptionEvaluator.AccessFor(status).Should().Be(expected);

    [Theory]
    [InlineData(AccessLevel.Full, false, true)]
    [InlineData(AccessLevel.ReadOnly, false, true)]
    [InlineData(AccessLevel.BillingOnly, true, true)]   // owner reaches billing while blocked
    [InlineData(AccessLevel.BillingOnly, false, false)]
    [InlineData(AccessLevel.None, true, false)]
    public void Sign_in_follows_the_access_level(AccessLevel access, bool isBillingUser, bool expected)
        => SubscriptionEvaluator.CanLogin(access, isBillingUser).Should().Be(expected);

    [Theory]
    [InlineData("2026-11-28", true)]  // restricted: data keeps flowing
    [InlineData("2026-12-02", true)]  // suspended, day 1
    [InlineData("2026-12-31", true)]  // suspended, last day of the 30
    [InlineData("2027-01-01", false)] // intake stops
    public void Gps_intake_continues_for_the_configured_days_after_suspension(string today, bool expected)
        => SubscriptionEvaluator.IsIngestOn(Monthly(), D(today)).Should().Be(expected);

    [Fact]
    public void Gps_intake_is_off_once_expired()
    {
        var snapshot = Monthly(dueOn: null, autoRenew: false, statusChangedOn: "2026-12-09");

        SubscriptionEvaluator.IsIngestOn(snapshot, D("2026-12-09")).Should().BeFalse();
    }

    [Fact]
    public void A_manual_hold_counts_its_days_from_the_hold_date()
    {
        var snapshot = Monthly(dueOn: null, manualHold: true, manualHoldFrom: "2026-11-28", statusChangedOn: "2026-11-28");

        var timeline = SubscriptionEvaluator.Timeline(snapshot, D("2026-11-28"));
        timeline.IngestStopsOn.Should().Be(D("2026-12-28"));
        timeline.NextInvoiceOn.Should().BeNull("a subscription on hold raises no renewal invoice");
    }

    [Fact]
    public void Retention_for_an_expired_subscription_runs_from_the_day_it_expired()
    {
        var snapshot = Monthly(SubscriptionStatus.Expired, dueOn: null, autoRenew: false,
            periodStart: "2026-10-15", periodEnd: "2026-11-13", statusChangedOn: "2026-11-14");

        SubscriptionEvaluator.Timeline(snapshot, D("2026-11-28")).TerminationEligibleOn.Should().Be(D("2027-02-12"));
    }

    [Fact]
    public void Every_change_the_evaluator_can_make_is_allowed_by_the_state_machine()
    {
        var dates = Enumerable.Range(0, 140).Select(i => D("2026-11-01").AddDays(i)).ToList();
        var snapshots = new[]
        {
            Monthly(),
            Monthly(dueOn: null),
            Monthly(dueOn: null, cancelAtPeriodEnd: true),
            Monthly(dueOn: null, autoRenew: false),
            Monthly(cancelAtPeriodEnd: true),
            Monthly(dueOn: null, manualHold: true, manualHoldFrom: "2026-12-01"),
            Monthly(SubscriptionStatus.Trial, dueOn: null, paidThrough: null, trialEndsOn: "2026-12-01"),
            Monthly(graceExtendedUntil: "2026-12-20")
        };

        foreach (var snapshot in snapshots)
        {
            var current = SubscriptionEvaluator.Evaluate(snapshot, dates[0]);
            foreach (var date in dates.Skip(1))
            {
                var next = SubscriptionEvaluator.Evaluate(snapshot with { Status = current }, date);
                SubscriptionStateMachine.CanMove(current, next)
                    .Should().BeTrue($"{current} -> {next} on {date:yyyy-MM-dd} must be a legal transition");
                current = next;
            }
        }
    }

    [Theory]
    [InlineData(SubscriptionStatus.Pending, SubscriptionStatus.Trial, true)]
    [InlineData(SubscriptionStatus.Pending, SubscriptionStatus.PastDue, false)]
    [InlineData(SubscriptionStatus.Trial, SubscriptionStatus.Active, true)]
    [InlineData(SubscriptionStatus.Active, SubscriptionStatus.Restricted, false)] // must pass through Past due
    [InlineData(SubscriptionStatus.Restricted, SubscriptionStatus.Active, true)]  // payment recorded
    [InlineData(SubscriptionStatus.Suspended, SubscriptionStatus.Terminated, true)]
    [InlineData(SubscriptionStatus.Expired, SubscriptionStatus.Restricted, false)]
    [InlineData(SubscriptionStatus.Expired, SubscriptionStatus.Active, true)]
    [InlineData(SubscriptionStatus.Active, SubscriptionStatus.Terminated, false)]
    [InlineData(SubscriptionStatus.Terminated, SubscriptionStatus.Active, false)]
    [InlineData(SubscriptionStatus.Terminated, SubscriptionStatus.Terminated, true)]
    public void The_state_machine_allows_only_the_designed_changes(
        SubscriptionStatus from, SubscriptionStatus to, bool allowed)
        => SubscriptionStateMachine.CanMove(from, to).Should().Be(allowed);

    [Theory]
    [InlineData("PastDue", true, SubscriptionStatus.PastDue)]
    [InlineData("pastdue", true, SubscriptionStatus.PastDue)]
    [InlineData(" Active ", true, SubscriptionStatus.Active)]
    [InlineData("3", false, SubscriptionStatus.Pending)]      // numbers are never accepted as a status
    [InlineData("Healthy", false, SubscriptionStatus.Pending)]
    [InlineData(null, false, SubscriptionStatus.Pending)]
    public void Status_text_is_parsed_by_name_only(string? text, bool ok, SubscriptionStatus expected)
    {
        SubscriptionStatusText.TryParse(text, out var status).Should().Be(ok);
        status.Should().Be(expected);
    }
}
