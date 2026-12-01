namespace SheikhTravelSystem.Application.Features.Subscriptions.Rules;

/// <summary>
/// Lifecycle rules of a plan version; a tenant may override single values through a
/// <c>Rule</c> override. Every number is in whole days.
/// </summary>
public sealed record LifecycleRules(
    int TrialDays,
    int InvoiceLeadDays,
    int PaymentTermsDays,
    int GraceDays,
    int RestrictDays,
    int SuspendedIngestDays,
    int RetentionDays,
    IReadOnlyList<int> ReminderDays)
{
    public const string KeyTrialDays = "TRIAL_DAYS";
    public const string KeyInvoiceLeadDays = "INVOICE_LEAD_DAYS";
    public const string KeyPaymentTermsDays = "PAYMENT_TERMS_DAYS";
    public const string KeyGraceDays = "GRACE_DAYS";
    public const string KeyRestrictDays = "RESTRICT_DAYS";
    public const string KeySuspendedIngestDays = "SUSPENDED_INGEST_DAYS";
    public const string KeyRetentionDays = "RETENTION_DAYS";

    public static readonly IReadOnlyList<string> Keys =
    [
        KeyTrialDays, KeyInvoiceLeadDays, KeyPaymentTermsDays, KeyGraceDays,
        KeyRestrictDays, KeySuspendedIngestDays, KeyRetentionDays
    ];

    /// <summary>The design's defaults: 14-day trial, invoice 7 days ahead, 14 days to pay, 7 + 7 days of dunning.</summary>
    public static LifecycleRules Default { get; } = new(
        TrialDays: 14,
        InvoiceLeadDays: 7,
        PaymentTermsDays: 14,
        GraceDays: 7,
        RestrictDays: 7,
        SuspendedIngestDays: 30,
        RetentionDays: 90,
        ReminderDays: [-7, -3, 0]);

    /// <summary>Applies a tenant override (key from <see cref="Keys"/>); unknown keys and negative values are ignored.</summary>
    public LifecycleRules With(string key, int value)
    {
        if (value < 0) return this;
        return key.ToUpperInvariant() switch
        {
            KeyTrialDays => this with { TrialDays = value },
            KeyInvoiceLeadDays => this with { InvoiceLeadDays = value },
            KeyPaymentTermsDays => this with { PaymentTermsDays = value },
            KeyGraceDays => this with { GraceDays = value },
            KeyRestrictDays => this with { RestrictDays = value },
            KeySuspendedIngestDays => this with { SuspendedIngestDays = value },
            KeyRetentionDays => this with { RetentionDays = value },
            _ => this
        };
    }

    /// <summary>Reminder offsets in days relative to the due date, e.g. "-7,-3,0".</summary>
    public static IReadOnlyList<int> ParseReminderDays(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return Default.ReminderDays;
        var days = csv
            .Replace('−', '-')
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, out var d) ? d : (int?)null)
            .Where(d => d is >= -60 and <= 0)
            .Select(d => d!.Value)
            .Distinct()
            .OrderBy(d => d)
            .ToList();
        return days.Count == 0 ? Default.ReminderDays : days;
    }

    public static string FormatReminderDays(IEnumerable<int> days)
        => string.Join(",", days.Distinct().OrderBy(d => d));
}
