namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>
/// Money arithmetic for subscriptions. A subscription has one billing currency; amounts are
/// rounded to that currency's smallest practical unit (whole rupees for PKR, cents otherwise).
/// </summary>
public static class SubscriptionPricing
{
    private static readonly HashSet<string> ZeroDecimalCurrencies =
        new(StringComparer.OrdinalIgnoreCase) { "PKR", "JPY", "KRW", "VND", "IDR" };

    public static decimal Round(decimal amount, string? currencyCode)
        => Math.Round(
            amount,
            ZeroDecimalCurrencies.Contains(currencyCode?.Trim() ?? string.Empty) ? 0 : 2,
            MidpointRounding.AwayFromZero);

    /// <summary>Vehicles a tenant pays for: its minimum commitment or its active device licences, whichever is larger.</summary>
    public static int BillableUnits(int minUnits, int activeLicences)
        => Math.Max(Math.Max(1, minUnits), Math.Max(0, activeLicences));

    public static decimal DiscountPercent(BillingCycle cycle, decimal quarterlyDiscountPct, decimal yearlyDiscountPct)
        => cycle switch
        {
            BillingCycle.Quarterly => quarterlyDiscountPct,
            BillingCycle.Yearly => yearlyDiscountPct,
            _ => 0m
        };

    /// <summary>
    /// Price of one unit for one whole billing period:
    /// monthly price × months × (1 − discount). 2,500 yearly at 15% = 25,500.
    /// </summary>
    public static decimal UnitPriceForCycle(decimal unitPriceMonthly, BillingCycle cycle, decimal discountPct, string? currencyCode)
        => Round(unitPriceMonthly * cycle.Months() * (1m - discountPct / 100m), currencyCode);

    /// <summary>
    /// Amount of one billing period for <paramref name="units"/> units. Rounded once, on the
    /// total, so a unit price carried over from an old invoice reproduces that invoice's amount.
    /// </summary>
    public static decimal PeriodAmount(decimal unitPriceMonthly, int units, BillingCycle cycle, decimal discountPct, string? currencyCode)
        => Round(unitPriceMonthly * cycle.Months() * (1m - discountPct / 100m) * Math.Max(0, units), currencyCode);

    /// <summary>
    /// Amount of one billing period when the plan may also carry an exact yearly price (SG-47).
    /// For a yearly period with a yearly price, that price × units is the amount, with no discount:
    /// PKR 17,000 a year is invoiced as 17,000. Otherwise it is <see cref="PeriodAmount(decimal,int,BillingCycle,decimal,string?)"/>.
    /// </summary>
    public static decimal PeriodAmount(
        decimal unitPriceMonthly, decimal? unitPriceYearly, int units, BillingCycle cycle, decimal discountPct, string? currencyCode)
        => cycle == BillingCycle.Yearly && unitPriceYearly is > 0m
            ? Round(unitPriceYearly.Value * Math.Max(0, units), currencyCode)
            : PeriodAmount(unitPriceMonthly, units, cycle, discountPct, currencyCode);

    /// <summary>
    /// The monthly unit price that makes <see cref="PeriodAmount"/> give <paramref name="periodAmount"/>.
    /// Used once, by the data migration, to keep what a tenant is billed today.
    /// </summary>
    public static decimal UnitPriceFromPeriodAmount(decimal periodAmount, int units, BillingCycle cycle, decimal discountPct)
    {
        var divisor = cycle.Months() * (1m - discountPct / 100m) * Math.Max(1, units);
        return divisor <= 0 ? 0m : Math.Round(periodAmount / divisor, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Monthly equivalent of a period amount, for reporting only (MRR), never for billing: a yearly
    /// 382,500 counts as 31,875 a month and a yearly 17,000 as 1,416.67. Always two decimals, whatever
    /// the currency, so twelve months add back up to the year. Totals add <see cref="MonthlyShare"/>
    /// and round once.
    /// </summary>
    public static decimal MonthlyEquivalent(decimal periodAmount, BillingCycle cycle, string? currencyCode)
        => Math.Round(MonthlyShare(periodAmount, cycle), 2, MidpointRounding.AwayFromZero);

    /// <summary>The unrounded monthly share of a period amount, for adding up before rounding.</summary>
    public static decimal MonthlyShare(decimal periodAmount, BillingCycle cycle)
        => periodAmount / cycle.Months();

    /// <summary>The yearly value of a period amount (ARR): a quarterly 30,000 counts as 120,000.</summary>
    public static decimal YearlyShare(decimal periodAmount, BillingCycle cycle)
        => periodAmount * 12m / cycle.Months();

    /// <summary>Rounds a reporting total (MRR, ARR) to two decimals.</summary>
    public static decimal ReportingTotal(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>Days of the period still to be delivered, today included.</summary>
    public static int DaysLeft(DateOnly periodEnd, DateOnly today)
        => Math.Max(0, periodEnd.DayNumber - today.DayNumber + 1);

    public static int DaysInPeriod(DateOnly periodStart, DateOnly periodEnd)
        => Math.Max(1, periodEnd.DayNumber - periodStart.DayNumber + 1);

    /// <summary>
    /// Immediate plan change inside the current period, prorated by day: credit the unused part
    /// of the old plan, charge the new plan for the rest of the period.
    /// </summary>
    public static PlanChangeQuote QuoteImmediateChange(
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly today,
        decimal oldPeriodAmount,
        decimal newPeriodAmount,
        string? currencyCode)
    {
        var daysInPeriod = DaysInPeriod(periodStart, periodEnd);
        var daysLeft = Math.Min(daysInPeriod, DaysLeft(periodEnd, today));
        var credit = Round(oldPeriodAmount * daysLeft / daysInPeriod, currencyCode);
        var charge = Round(newPeriodAmount * daysLeft / daysInPeriod, currencyCode);
        return new PlanChangeQuote(daysLeft, daysInPeriod, credit, charge, charge - credit);
    }
}

/// <param name="NetDue">Charge minus credit. Positive = invoice now; negative = credit note.</param>
public sealed record PlanChangeQuote(
    int DaysLeft,
    int DaysInPeriod,
    decimal CreditUnused,
    decimal ChargeNew,
    decimal NetDue);
