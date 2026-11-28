namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>
/// The one stored status of a tenant subscription (<c>TenantSubscriptions.Status</c>, enum name as text).
/// Changed only by the lifecycle engine or by an audited platform command. Sent to clients as the
/// enum name; the ERP union <c>SubscriptionStatus</c> lists the same nine names.
/// </summary>
public enum SubscriptionStatus
{
    Pending,
    Trial,
    Active,
    PastDue,
    Restricted,
    Suspended,
    Cancelled,
    Expired,
    Terminated
}

/// <summary>What a tenant user may do. Derived from the status, never stored.</summary>
public enum AccessLevel
{
    Full,
    ReadOnly,
    BillingOnly,
    None
}

public enum BillingCycle
{
    Monthly = 1,
    Quarterly = 3,
    Yearly = 12
}

public static class SubscriptionStatusText
{
    public static bool TryParse(string? value, out SubscriptionStatus status)
    {
        status = SubscriptionStatus.Pending;
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || int.TryParse(text, out _))
            return false;
        return Enum.TryParse(text, ignoreCase: true, out status) && Enum.IsDefined(status);
    }

    public static SubscriptionStatus ParseOr(string? value, SubscriptionStatus fallback)
        => TryParse(value, out var status) ? status : fallback;

    /// <summary>Words for people: "Past due", not "PastDue".</summary>
    public static string Display(this SubscriptionStatus status)
        => status == SubscriptionStatus.PastDue ? "Past due" : status.ToString();

    /// <summary>Statuses the engine still evaluates. Terminated is final.</summary>
    public static bool IsLive(this SubscriptionStatus status) => status != SubscriptionStatus.Terminated;

    /// <summary>Statuses that count as recurring revenue: delivering service under a paid plan.</summary>
    public static bool CountsTowardsMrr(this SubscriptionStatus status)
        => status is SubscriptionStatus.Active or SubscriptionStatus.PastDue
            or SubscriptionStatus.Restricted or SubscriptionStatus.Cancelled;
}

public static class BillingCycleText
{
    public static int Months(this BillingCycle cycle) => (int)cycle;

    public static BillingCycle ParseOr(string? value, BillingCycle fallback = BillingCycle.Monthly)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return fallback;
        if (text.Equals("Monthly", StringComparison.OrdinalIgnoreCase)) return BillingCycle.Monthly;
        if (text.Equals("Quarterly", StringComparison.OrdinalIgnoreCase)) return BillingCycle.Quarterly;
        if (text.Equals("Yearly", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Annual", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Annually", StringComparison.OrdinalIgnoreCase))
            return BillingCycle.Yearly;
        return fallback;
    }

    public static bool TryParse(string? value, out BillingCycle cycle)
    {
        cycle = ParseOr(value, (BillingCycle)0);
        return cycle != 0;
    }

    /// <summary>
    /// Last day of a service period that starts on <paramref name="periodStart"/>. Periods are
    /// inclusive on both ends: 9 Nov monthly ends 8 Dec, and the next one starts 9 Dec.
    /// </summary>
    public static DateOnly PeriodEnd(DateOnly periodStart, BillingCycle cycle)
        => periodStart.AddMonths(cycle.Months()).AddDays(-1);
}
