namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>
/// Pure rule: resolves the subscription start date for a newly provisioned company.
/// A null requested date = today; a date out of the allowed window is refused.
/// </summary>
public static class ProvisionedStart
{
    /// <summary>Maximum days into the past a start date may go.</summary>
    private const int MaxBackDays = 31;

    /// <summary>
    /// Resolve the start date, or throw <see cref="SubscriptionRuleException"/> with a clear message.
    /// </summary>
    /// <param name="requested">The date the operator picked, or null for today.</param>
    /// <param name="today">The company's local date (from SubscriptionClock).</param>
    /// <param name="cycle">Monthly / Yearly.</param>
    /// <param name="invoiceLeadDays">How many days before period-end the renewal invoice is raised (default 7).</param>
    /// <param name="trialDays">The plan's trial, 0 when there is none.</param>
    public static DateOnly Resolve(DateOnly? requested, DateOnly today, BillingCycle cycle, int invoiceLeadDays, int trialDays)
    {
        if (requested is null)
            return today;

        var start = requested.Value;

        // Allow one day ahead: the ERP sends the local date, and the engine may compute a different "today".
        if (start > today.AddDays(1))
            throw new SubscriptionRuleException(
                "The start date cannot be in the future.");

        // Treat one-day-ahead as today.
        if (start > today)
            start = today;

        // Not more than MaxBackDays in the past.
        if (start < today.AddDays(-MaxBackDays))
            throw new SubscriptionRuleException(
                $"The start date cannot be more than {MaxBackDays} days ago.");

        // The period end minus invoiceLeadDays must be after today, otherwise the hourly Tick
        // raises a second invoice on day one.
        var periodEnd = BillingCycleText.PeriodEnd(start, cycle);
        var renewalIssueDate = periodEnd.AddDays(-invoiceLeadDays);
        if (renewalIssueDate <= today)
            throw new SubscriptionRuleException(
                "This start date is too far back for the billing cycle. " +
                "A renewal invoice would be raised immediately. Pick a more recent date.");

        // For a trial plan, the trial must still be running.
        if (trialDays > 0)
        {
            var trialEnd = start.AddDays(trialDays);
            if (trialEnd <= today)
                throw new SubscriptionRuleException(
                    $"This start date is too far back: the {trialDays}-day trial would already be over. " +
                    "Pick a more recent date.");
        }

        return start;
    }
}
