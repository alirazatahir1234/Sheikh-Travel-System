using static SheikhTravelSystem.Application.Features.Subscriptions.Rules.SubscriptionStatus;

namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>
/// Everything the evaluator needs about one subscription. Dates are calendar dates in the
/// tenant's time zone (<see cref="TimeZoneId"/>); the caller converts "now" before asking.
/// </summary>
public sealed record SubscriptionSnapshot(
    int Id,
    int TenantId,
    SubscriptionStatus Status,
    LifecycleRules Rules,
    DateOnly CurrentPeriodStart,
    DateOnly CurrentPeriodEnd,
    DateOnly? PaidThrough,
    DateOnly? TrialEndsOn,
    DateOnly? OldestUnpaidDueOn,
    DateOnly? GraceExtendedUntil,
    bool AutoRenew,
    bool CancelAtPeriodEnd,
    bool IsManualHold,
    DateOnly? ManualHoldFrom,
    DateOnly StatusChangedOn,
    string TimeZoneId,
    byte[]? RowVersion = null);

/// <summary>
/// The dunning dates of a subscription, known in advance. Null where the date does not apply
/// (nothing overdue, auto-renew off, and so on).
/// </summary>
public sealed record SubscriptionTimeline(
    DateOnly? OldestUnpaidDueOn,
    /// <summary>Last day of full access after the due date (due + grace, or the extension).</summary>
    DateOnly? GraceEndsOn,
    /// <summary>First day in Restricted.</summary>
    DateOnly? ReadOnlyFrom,
    /// <summary>First day in Suspended.</summary>
    DateOnly? SuspendsOn,
    /// <summary>First day GPS data is no longer taken in.</summary>
    DateOnly? IngestStopsOn,
    /// <summary>First day a platform admin may terminate.</summary>
    DateOnly? TerminationEligibleOn,
    /// <summary>Day the next invoice is issued; null when no renewal invoice will be raised.</summary>
    DateOnly? NextInvoiceOn);

/// <summary>
/// Pure rules: the same snapshot and the same date always give the same status. The hourly engine
/// and the admin commands both go through here, so they cannot disagree.
/// </summary>
public static class SubscriptionEvaluator
{
    public static SubscriptionStatus Evaluate(SubscriptionSnapshot s, DateOnly today)
    {
        if (s.Status is Pending or Terminated) return s.Status;

        // A manual hold is lifted only by Reactivate, never by a payment or by time passing.
        if (s.IsManualHold && (s.ManualHoldFrom is null || today >= s.ManualHoldFrom.Value))
            return Suspended;

        if (s.TrialEndsOn is { } trialEnd && s.PaidThrough is null)
            return today <= trialEnd ? Trial : Expired;

        if (today > s.CurrentPeriodEnd && (s.CancelAtPeriodEnd || !s.AutoRenew))
            return Expired;

        if (s.OldestUnpaidDueOn is { } due && today > due)
        {
            var graceEnd = GraceEnd(due, s.Rules, s.GraceExtendedUntil);
            if (today <= graceEnd) return PastDue;
            if (today <= graceEnd.AddDays(s.Rules.RestrictDays)) return Restricted;
            return Suspended;
        }

        return s.CancelAtPeriodEnd ? Cancelled : Active;
    }

    public static AccessLevel AccessFor(SubscriptionStatus status) => status switch
    {
        Trial or Active or PastDue or Cancelled => AccessLevel.Full,
        Restricted => AccessLevel.ReadOnly,
        Terminated => AccessLevel.None,
        _ => AccessLevel.BillingOnly // Pending, Suspended, Expired
    };

    /// <summary>Whether a tenant user may sign in at all. Billing users keep a billing-only session.</summary>
    public static bool CanLogin(AccessLevel access, bool isBillingUser) => access switch
    {
        AccessLevel.Full or AccessLevel.ReadOnly => true,
        AccessLevel.BillingOnly => isBillingUser,
        _ => false
    };

    public static DateOnly GraceEnd(DateOnly dueOn, LifecycleRules rules, DateOnly? graceExtendedUntil)
    {
        var graceEnd = dueOn.AddDays(rules.GraceDays);
        return graceExtendedUntil is { } extended && extended > graceEnd ? extended : graceEnd;
    }

    public static SubscriptionTimeline Timeline(SubscriptionSnapshot s, DateOnly today)
    {
        DateOnly? graceEnd = null, readOnlyFrom = null, suspendsOn = null;
        if (s.OldestUnpaidDueOn is { } due)
        {
            graceEnd = GraceEnd(due, s.Rules, s.GraceExtendedUntil);
            readOnlyFrom = graceEnd.Value.AddDays(1);
            suspendsOn = graceEnd.Value.AddDays(s.Rules.RestrictDays + 1);
        }

        var status = Evaluate(s, today);

        // The clock for "keep recording" and for retention starts the day the tenant lost access.
        DateOnly? lostAccessOn = status switch
        {
            Suspended when s.IsManualHold => s.ManualHoldFrom ?? s.StatusChangedOn,
            Suspended => suspendsOn ?? s.StatusChangedOn,
            Expired => s.StatusChangedOn,
            _ => suspendsOn
        };

        DateOnly? ingestStopsOn = status == Expired
            ? s.StatusChangedOn
            : lostAccessOn?.AddDays(s.Rules.SuspendedIngestDays);

        var terminationEligibleOn = lostAccessOn?.AddDays(s.Rules.RetentionDays);

        var renews = s.AutoRenew && !s.CancelAtPeriodEnd && !s.IsManualHold
            && status is Active or PastDue or Restricted;
        DateOnly? nextInvoiceOn = renews ? s.CurrentPeriodEnd.AddDays(-s.Rules.InvoiceLeadDays) : null;

        return new SubscriptionTimeline(
            s.OldestUnpaidDueOn, graceEnd, readOnlyFrom, suspendsOn,
            ingestStopsOn, terminationEligibleOn, nextInvoiceOn);
    }

    /// <summary>
    /// Whether GPS data is still taken in. On in every state that delivers service, on for
    /// <see cref="LifecycleRules.SuspendedIngestDays"/> after suspension, off once expired,
    /// pending or terminated.
    /// </summary>
    public static bool IsIngestOn(SubscriptionSnapshot s, DateOnly today)
    {
        var status = Evaluate(s, today);
        return status switch
        {
            Trial or Active or PastDue or Restricted or Cancelled => true,
            Suspended => Timeline(s, today).IngestStopsOn is not { } stops || today < stops,
            _ => false
        };
    }
}

/// <summary>Which status changes are allowed at all. Anything else is an invalid transition (HTTP 422).</summary>
public static class SubscriptionStateMachine
{
    private static readonly Dictionary<SubscriptionStatus, SubscriptionStatus[]> Allowed = new()
    {
        [Pending] = [Trial, Active, Terminated],
        [Trial] = [Active, Expired, Suspended, Cancelled],
        [Active] = [PastDue, Suspended, Cancelled, Expired],
        [PastDue] = [Active, Restricted, Suspended, Expired],
        [Restricted] = [Active, PastDue, Suspended, Expired],
        [Suspended] = [Active, PastDue, Restricted, Expired, Terminated],
        [Cancelled] = [Active, PastDue, Restricted, Suspended, Expired],
        [Expired] = [Active, Terminated],
        [Terminated] = [],
    };

    public static bool CanMove(SubscriptionStatus from, SubscriptionStatus to)
        => from == to || Allowed[from].Contains(to);

    public static IReadOnlyList<SubscriptionStatus> Targets(SubscriptionStatus from) => Allowed[from];

    /// <summary>
    /// The shortest chain of allowed changes from one status to another, without the starting
    /// status; empty when they are equal, null when there is no way. The engine normally moves
    /// one step an hour, but after downtime it may have to catch up: Active to Restricted goes
    /// through Past due, and each step gets its own event.
    /// </summary>
    public static IReadOnlyList<SubscriptionStatus>? Path(SubscriptionStatus from, SubscriptionStatus to)
    {
        if (from == to) return [];

        var cameFrom = new Dictionary<SubscriptionStatus, SubscriptionStatus>();
        var queue = new Queue<SubscriptionStatus>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var next in Allowed[current])
            {
                if (next == from || cameFrom.ContainsKey(next)) continue;
                cameFrom[next] = current;
                if (next == to)
                {
                    var path = new List<SubscriptionStatus> { to };
                    while (cameFrom[path[0]] != from) path.Insert(0, cameFrom[path[0]]);
                    return path;
                }

                queue.Enqueue(next);
            }
        }

        return null;
    }
}
