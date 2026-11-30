using static SheikhTravelSystem.Application.Features.Subscriptions.Rules.SubscriptionStatus;

namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>A subscription row as the pre-redesign billing code left it.</summary>
public sealed record LegacySubscription(
    int TenantId,
    string? Status,
    string? BillingCycle,
    bool AutoRenew,
    DateTime? SubscriptionStartDate,
    DateTime? SubscriptionEndDate,
    DateTime? TrialEndDate,
    DateTime? PaidThroughUtc,
    decimal? MonthlyAmount);

/// <summary>An invoice row as the pre-redesign billing code left it (period end is exclusive there).</summary>
public sealed record LegacyInvoice(
    int Id,
    string Number,
    decimal Amount,
    string? Status,
    DateTime IssuedDate,
    DateTime? DueDate,
    DateTime? PaidDate,
    DateTime? BillingPeriodStart,
    DateTime? BillingPeriodEnd);

public sealed record MappedInvoice(
    int Id,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    /// <summary>Open, Paid or Void. "Overdue" is derived from the due date, never stored.</summary>
    string Status,
    decimal AmountPaid,
    DateOnly IssuedOn,
    DateOnly DueOn);

public sealed record MappedSubscription(
    SubscriptionStatus Status,
    BillingCycle Cycle,
    DateOnly CurrentPeriodStart,
    DateOnly CurrentPeriodEnd,
    DateOnly? PaidThrough,
    DateOnly? TrialEndsOn,
    bool AutoRenew,
    bool CancelAtPeriodEnd,
    bool IsManualHold,
    DateOnly? OldestUnpaidDueOn,
    DateOnly StatusChangedOn,
    /// <summary>What the tenant is billed per period today; kept so the migration changes nobody's price.</summary>
    decimal? RecurringPeriodAmount,
    IReadOnlyList<MappedInvoice> Invoices,
    string Reason);

/// <summary>
/// One-off translation of a pre-redesign subscription into the new model. Pure, so the data
/// migration is tested without a database. The status is not copied from the old label: it is
/// evaluated from the invoices and dates, which is what removes the contradicting labels.
/// </summary>
public static class LegacySubscriptionMapper
{
    public const string InvoiceOpen = "Open";
    public const string InvoicePaid = "Paid";
    public const string InvoiceVoid = "Void";

    public static MappedSubscription Map(
        LegacySubscription legacy,
        IReadOnlyList<LegacyInvoice> legacyInvoices,
        LifecycleRules rules,
        DateOnly today)
    {
        var cycle = CycleFromInvoices(legacyInvoices) ?? BillingCycleText.ParseOr(legacy.BillingCycle);
        var invoices = legacyInvoices.Select(i => MapInvoice(i, rules)).ToList();
        var live = invoices.Where(i => i.Status != InvoiceVoid).ToList();
        var paid = live.Where(i => i.Status == InvoicePaid).ToList();
        var open = live.Where(i => i.Status == InvoiceOpen).OrderBy(i => i.DueOn).ToList();

        var legacyStatus = legacy.Status?.Trim() ?? string.Empty;
        bool Was(string name) => legacyStatus.Equals(name, StringComparison.OrdinalIgnoreCase);

        var isTrial = Was("Trial") && paid.Count == 0;
        var isHold = Was("Suspended");
        var isCancelled = Was("Cancelled");
        var wasExpired = Was("Expired");

        // Paid through = end of the latest fully paid period. An open invoice implies the periods
        // before it were settled, even where the old data has no invoice for them.
        DateOnly? paidThrough = paid.Count > 0 ? paid.Max(i => i.PeriodEnd) : null;
        if (open.Count > 0)
        {
            var beforeFirstOpen = open.Min(i => i.PeriodStart).AddDays(-1);
            if (paidThrough is null || beforeFirstOpen > paidThrough) paidThrough = beforeFirstOpen;
        }

        DateOnly? trialEndsOn = null;
        if (isTrial)
        {
            trialEndsOn = ToDate(legacy.TrialEndDate) ?? ToDate(legacy.SubscriptionEndDate) ?? today.AddDays(rules.TrialDays);
            paidThrough = null;
        }

        var autoRenew = legacy.AutoRenew && !isCancelled;
        // An expired tenant with nothing left to pay stays expired until someone renews it.
        if (wasExpired && open.Count == 0 && !isTrial) autoRenew = false;

        var (periodStart, periodEnd) = CurrentPeriod(legacy, live, cycle, today);
        var mayRoll = autoRenew && !isTrial && !isHold && !wasExpired;
        while (mayRoll && periodEnd < today)
        {
            periodStart = periodEnd.AddDays(1);
            periodEnd = BillingCycleText.PeriodEnd(periodStart, cycle);
        }

        if (live.Count == 0 && !isTrial && ToDate(legacy.PaidThroughUtc) is { } legacyPaid)
            paidThrough = legacyPaid < periodEnd ? legacyPaid : periodEnd;

        DateOnly? oldestUnpaidDue = open.Count > 0 ? open[0].DueOn : null;

        var snapshot = new SubscriptionSnapshot(
            Id: 0,
            TenantId: legacy.TenantId,
            Status: isTrial ? Trial : Active,
            Rules: rules,
            CurrentPeriodStart: periodStart,
            CurrentPeriodEnd: periodEnd,
            PaidThrough: paidThrough,
            TrialEndsOn: trialEndsOn,
            OldestUnpaidDueOn: oldestUnpaidDue,
            GraceExtendedUntil: null,
            AutoRenew: autoRenew,
            CancelAtPeriodEnd: isCancelled,
            IsManualHold: isHold,
            ManualHoldFrom: null,
            StatusChangedOn: today,
            TimeZoneId: "UTC");

        var status = SubscriptionEvaluator.Evaluate(snapshot, today);
        var timeline = SubscriptionEvaluator.Timeline(snapshot, today);

        var since = status switch
        {
            Suspended when isHold => today,
            Suspended => timeline.SuspendsOn ?? today,
            Restricted => timeline.ReadOnlyFrom ?? today,
            PastDue => oldestUnpaidDue?.AddDays(1) ?? today,
            Expired when trialEndsOn is { } trialEnd => trialEnd.AddDays(1),
            Expired => periodEnd.AddDays(1),
            _ => periodStart
        };
        if (since > today) since = today;

        decimal? recurring = live.Count > 0
            ? live.OrderByDescending(i => i.PeriodEnd).ThenByDescending(i => i.Id)
                .Select(i => (decimal?)legacyInvoices.First(l => l.Id == i.Id).Amount).First()
            : legacy.MonthlyAmount is > 0 ? legacy.MonthlyAmount * cycle.Months() : null;

        var reason = status switch
        {
            Trial => $"Trial until {trialEndsOn:yyyy-MM-dd}",
            Suspended when isHold => "Was suspended by an admin; kept as a manual hold",
            PastDue or Restricted or Suspended =>
                $"Oldest unpaid invoice was due {oldestUnpaidDue:yyyy-MM-dd}",
            Expired when trialEndsOn is not null => $"Trial ended {trialEndsOn:yyyy-MM-dd} without payment",
            Expired => $"Period ended {periodEnd:yyyy-MM-dd} without renewal",
            Cancelled => $"Cancelled; ends {periodEnd:yyyy-MM-dd}",
            _ => "Nothing overdue"
        };

        return new MappedSubscription(
            status, cycle, periodStart, periodEnd, paidThrough, trialEndsOn, autoRenew, isCancelled, isHold,
            oldestUnpaidDue, since, recurring, invoices, reason);
    }

    /// <summary>
    /// The cycle the tenant is really billed on: the length of its latest invoiced period. The
    /// old cycle label is used only when no invoice carries a period, because the label and the
    /// invoices disagreed on live data.
    /// </summary>
    private static BillingCycle? CycleFromInvoices(IReadOnlyList<LegacyInvoice> invoices)
    {
        var latest = invoices
            .Where(i => i.BillingPeriodStart.HasValue && i.BillingPeriodEnd.HasValue
                        && i.BillingPeriodEnd > i.BillingPeriodStart
                        && !string.Equals(i.Status, InvoiceVoid, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i => i.BillingPeriodStart)
            .FirstOrDefault();
        if (latest is null) return null;

        var days = (latest.BillingPeriodEnd!.Value.Date - latest.BillingPeriodStart!.Value.Date).TotalDays;
        return days switch
        {
            >= 27 and <= 32 => BillingCycle.Monthly,
            >= 88 and <= 93 => BillingCycle.Quarterly,
            >= 360 and <= 367 => BillingCycle.Yearly,
            _ => null
        };
    }

    private static MappedInvoice MapInvoice(LegacyInvoice invoice, LifecycleRules rules)
    {
        var isPaid = invoice.PaidDate.HasValue
                     || string.Equals(invoice.Status, InvoicePaid, StringComparison.OrdinalIgnoreCase);
        var isVoid = !isPaid && string.Equals(invoice.Status, InvoiceVoid, StringComparison.OrdinalIgnoreCase);

        var issuedOn = DateOnly.FromDateTime(invoice.IssuedDate);
        var dueOn = ToDate(invoice.DueDate) ?? issuedOn.AddDays(rules.PaymentTermsDays);
        var periodStart = ToDate(invoice.BillingPeriodStart) ?? issuedOn;
        // The old code stored the day the next period starts; periods are now inclusive.
        // Invoices from before periods were recorded were all raised monthly.
        var periodEnd = ToDate(invoice.BillingPeriodEnd) is { } exclusiveEnd && exclusiveEnd > periodStart
            ? exclusiveEnd.AddDays(-1)
            : BillingCycleText.PeriodEnd(periodStart, BillingCycle.Monthly);

        return new MappedInvoice(
            invoice.Id, periodStart, periodEnd,
            isPaid ? InvoicePaid : isVoid ? InvoiceVoid : InvoiceOpen,
            isPaid ? invoice.Amount : 0m,
            issuedOn, dueOn);
    }

    private static (DateOnly Start, DateOnly End) CurrentPeriod(
        LegacySubscription legacy, List<MappedInvoice> live, BillingCycle cycle, DateOnly today)
    {
        var containing = live
            .Where(i => i.PeriodStart <= today && today <= i.PeriodEnd)
            .OrderByDescending(i => i.PeriodStart)
            .FirstOrDefault();
        if (containing is not null) return (containing.PeriodStart, containing.PeriodEnd);

        if (live.Count > 0)
        {
            var latest = live.OrderByDescending(i => i.PeriodEnd).First();
            return (latest.PeriodStart, latest.PeriodEnd);
        }

        var start = ToDate(legacy.SubscriptionStartDate) ?? today;
        var end = ToDate(legacy.SubscriptionEndDate) is { } exclusiveEnd && exclusiveEnd > start
            ? exclusiveEnd.AddDays(-1)
            : BillingCycleText.PeriodEnd(start, cycle);
        return (start, end);
    }

    private static DateOnly? ToDate(DateTime? value) => value.HasValue ? DateOnly.FromDateTime(value.Value) : null;
}
