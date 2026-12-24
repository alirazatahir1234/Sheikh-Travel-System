using System.Globalization;
using static SheikhTravelSystem.Application.Features.Subscriptions.Rules.SubscriptionStatus;

namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>
/// The one banner a tenant sees. Two wordings: owners and billing admins see the amount,
/// everybody else sees the date and is sent to their administrator.
/// </summary>
/// <param name="Level">info | notice | warning | danger</param>
/// <param name="Code">Stage of the banner: TRIAL, INVOICE_DUE, PAST_DUE, RESTRICTED, SUSPENSION_SOON, CANCELLED, SUSPENDED, EXPIRED, PENDING</param>
public sealed record SubscriptionBanner(
    string Level,
    string Code,
    string BillingMessage,
    string UserMessage,
    string ActionLabel,
    string ActionRoute,
    bool Dismissible,
    DateOnly? SuspendsOn);

/// <summary>The open invoice the banner talks about.</summary>
public sealed record BannerInvoice(string Number, decimal Balance, string CurrencyCode, DateOnly DueOn);

public static class SubscriptionBannerBuilder
{
    public const string BillingRoute = "/settings/billing";

    /// <summary>
    /// Banner formula: what happened + consequence + date + one action. Returns null when
    /// there is nothing the tenant needs to know.
    /// </summary>
    public static SubscriptionBanner? Build(
        SubscriptionStatus status,
        SubscriptionTimeline timeline,
        LifecycleRules rules,
        DateOnly today,
        DateOnly currentPeriodEnd,
        DateOnly? trialEndsOn,
        BannerInvoice? oldestOpenInvoice,
        decimal outstanding,
        string currencyCode,
        bool hasGps = true)
    {
        const string askAdmin = " Contact your administrator.";

        switch (status)
        {
            case Trial when trialEndsOn is { } trialEnd:
            {
                var text = $"Your trial ends on {Day(trialEnd, today)}. Choose a plan to keep {(hasGps ? "tracking" : "working")} without interruption.";
                return new("info", "TRIAL", text, text, "Compare plans", BillingRoute, true, null);
            }

            case Active when oldestOpenInvoice is { } invoice && today <= invoice.DueOn
                             && invoice.DueOn.DayNumber - today.DayNumber <= ReminderWindow(rules):
            {
                var billing = $"Invoice {invoice.Number} for {Money(invoice.Balance, invoice.CurrencyCode)} is due on {Day(invoice.DueOn, today)}.";
                var user = $"An invoice is due on {Day(invoice.DueOn, today)}.{askAdmin}";
                return new("notice", "INVOICE_DUE", billing, user, "View invoice", BillingRoute, true, timeline.SuspendsOn);
            }

            case PastDue when timeline.OldestUnpaidDueOn is { } due && timeline.ReadOnlyFrom is { } readOnlyFrom:
            {
                var days = Math.Max(1, today.DayNumber - due.DayNumber);
                var overdue = $"Payment is {days} {(days == 1 ? "day" : "days")} overdue.";
                var consequence = $" Your account becomes read-only on {Day(readOnlyFrom, today)}.";
                return new("warning", "PAST_DUE", overdue + consequence, overdue + consequence + askAdmin,
                    "How to pay", BillingRoute, false, timeline.SuspendsOn);
            }

            case Restricted when timeline.SuspendsOn is { } suspendsOn:
            {
                var daysLeft = suspendsOn.DayNumber - today.DayNumber;
                if (daysLeft <= 2)
                {
                    var soon = daysLeft <= 0 ? "Suspension today." : $"Suspension in {daysLeft} {(daysLeft == 1 ? "day" : "days")}.";
                    return new("danger", "SUSPENSION_SOON",
                        $"{soon} Settle {Money(outstanding, currencyCode)} or contact billing to keep access.",
                        $"{soon} Service stops on {Day(suspendsOn, today)}.{askAdmin}",
                        "Contact billing", BillingRoute, false, suspendsOn);
                }

                var text = $"Read-only: {(hasGps ? "live map and vehicle records still work" : "you can still open your records")}. Service will be suspended on {Day(suspendsOn, today)}.";
                return new("warning", "RESTRICTED", text, text + askAdmin, "View invoice", BillingRoute, false, suspendsOn);
            }

            case Cancelled:
            {
                var text = $"Your subscription ends on {Day(currentPeriodEnd, today)}.";
                return new("notice", "CANCELLED", text, text, "Keep subscription", BillingRoute, false, null);
            }

            case Suspended:
            {
                var billing = outstanding > 0
                    ? $"Your account is paused. Settle {Money(outstanding, currencyCode)} or contact billing to restore access."
                    : "Your account is paused. Contact billing to restore access.";
                return new("danger", "SUSPENDED", billing, "Your company account is paused." + askAdmin,
                    "View invoice", BillingRoute, false, null);
            }

            case Expired:
                return new("danger", "EXPIRED",
                    "Your subscription has ended. Renew to restore access.",
                    "Your company subscription has ended." + askAdmin,
                    "Renew", BillingRoute, false, null);

            case Pending:
                return new("info", "PENDING",
                    "Your account is not active yet. Complete activation to start.",
                    "Your company account is not active yet." + askAdmin,
                    "Complete activation", BillingRoute, false, null);

            default:
                return null;
        }
    }

    /// <summary>Renewal reminders start this many days before the due date (the earliest reminder offset).</summary>
    private static int ReminderWindow(LifecycleRules rules)
        => rules.ReminderDays.Count == 0 ? 7 : Math.Abs(rules.ReminderDays.Min());

    /// <summary>Dates as "17 Nov"; the year is added only when it is not the current one.</summary>
    public static string Day(DateOnly date, DateOnly today)
        => date.ToString(date.Year == today.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Money as "PKR 165,000": the ISO code, then the amount with thousands separators.</summary>
    public static string Money(decimal amount, string currencyCode)
    {
        var rounded = SubscriptionPricing.Round(amount, currencyCode);
        var format = rounded == Math.Truncate(rounded) ? "#,##0" : "#,##0.00";
        return $"{currencyCode.ToUpperInvariant()} {rounded.ToString(format, CultureInfo.InvariantCulture)}";
    }
}
