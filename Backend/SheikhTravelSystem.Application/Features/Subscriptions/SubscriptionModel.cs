using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>Who made a change. Stored on every event with the reason and the before/after values.</summary>
public sealed record SubscriptionActor(string Type, int? UserId, string Name, string? IpAddress = null)
{
    public const string TypeSystem = "System";
    public const string TypePlatform = "Platform";
    public const string TypeTenant = "Tenant";

    public static SubscriptionActor System { get; } = new(TypeSystem, null, "System");
}

/// <summary>A plan version as the rules need it.</summary>
public sealed record PlanVersionInfo(
    int Id,
    string PlanCode,
    string PlanName,
    int Version,
    string Status,
    string PricingModel,
    string CurrencyCode,
    decimal UnitPriceMonthly,
    decimal QuarterlyDiscountPct,
    decimal YearlyDiscountPct,
    bool OfferMonthly,
    bool OfferQuarterly,
    bool OfferYearly,
    int MinUnits,
    LifecycleRules Rules)
{
    public bool Offers(BillingCycle cycle) => cycle switch
    {
        BillingCycle.Quarterly => OfferQuarterly,
        BillingCycle.Yearly => OfferYearly,
        _ => OfferMonthly
    };

    public decimal Discount(BillingCycle cycle)
        => SubscriptionPricing.DiscountPercent(cycle, QuarterlyDiscountPct, YearlyDiscountPct);

    /// <summary>
    /// Exact price of a whole year per unit (per company for a flat plan), SG-47. When set, a yearly
    /// period costs this, not the monthly price × 12 less the yearly discount. Null = derived.
    /// </summary>
    public decimal? PriceYearly { get; init; }

    /// <summary>Modules that are part of the plan (add-ons not counted).</summary>
    public IReadOnlyList<string> Modules { get; init; } = [];

    /// <summary>Modules sold next to this plan for their own price, in the plan's currency.</summary>
    public IReadOnlyList<AddOnPrice> AddOnPrices { get; init; } = [];

    public bool IsFlat => PricingModel == SubscriptionPlanVersionSeed.PricingFlat;

    /// <summary>"30 units, Monthly" for the history, or just "Monthly" on a flat plan, where units mean nothing.</summary>
    public string TermsText(int units, BillingCycle cycle) => TermsText(PricingModel, units, cycle);

    public static string TermsText(string pricingModel, int units, BillingCycle cycle, string separator = ", ")
        => pricingModel == SubscriptionPlanVersionSeed.PricingFlat ? cycle.ToString() : $"{units} units{separator}{cycle}";

    /// <summary>A plan without GPS is not counted in vehicles.</summary>
    public bool IncludesGps => Modules.Contains(Common.TenantModuleCatalog.GpsModuleCode, StringComparer.OrdinalIgnoreCase);

    public AddOnPrice? AddOnPrice(string moduleCode)
        => AddOnPrices.FirstOrDefault(p => p.PriceMonthly > 0 && string.Equals(p.ModuleCode, moduleCode, StringComparison.OrdinalIgnoreCase));

    /// <summary>Amount of one billing period on this version. A flat plan ignores the unit count.</summary>
    public decimal PeriodAmount(int units, BillingCycle cycle)
        => SubscriptionPricing.PeriodAmount(
            UnitPriceMonthly,
            PriceYearly,
            PricingModel == SubscriptionPlanVersionSeed.PricingFlat ? 1 : units,
            cycle, Discount(cycle), CurrencyCode);
}

/// <summary>Price of a module sold next to a plan: one amount per company, not per vehicle.</summary>
/// <param name="PriceYearly">Exact price of a whole year; null = the monthly price × 12 less the plan's yearly discount.</param>
public sealed record AddOnPrice(string ModuleCode, decimal PriceMonthly, decimal? PriceYearly = null);

/// <summary>
/// A paid module on a subscription. The price is the subscription's own copy, taken when the module
/// was added, so a later price change on the plan does not touch it.
/// </summary>
/// <param name="EndsOn">Last day the module works. Null = it renews with the subscription.</param>
public sealed record SubscriptionAddOn(
    string ModuleCode,
    decimal PriceMonthly,
    decimal? PriceYearly,
    DateOnly StartsOn,
    DateOnly? EndsOn = null)
{
    public bool Renews => EndsOn is null;

    public bool IsInForce(DateOnly today) => StartsOn <= today && (EndsOn is null || today <= EndsOn);
}

/// <summary>
/// One tenant subscription as stored, with what the rules need next to it: the effective
/// lifecycle rules (plan version + rule overrides), what is owed, and how many units are in use.
/// Dates are calendar dates in <see cref="TimeZoneId"/>.
/// </summary>
public sealed record SubscriptionState(
    int Id,
    int TenantId,
    string TenantName,
    string? TenantCode,
    SubscriptionStatus Status,
    int? PlanVersionId,
    string PlanCode,
    string PlanName,
    int PlanVersion,
    string PricingModel,
    BillingCycle Cycle,
    string CurrencyCode,
    decimal UnitPrice,
    int MinUnits,
    int LicensedUnits,
    decimal QuarterlyDiscountPct,
    decimal YearlyDiscountPct,
    DateOnly CurrentPeriodStart,
    DateOnly CurrentPeriodEnd,
    DateOnly? PaidThrough,
    DateOnly? TrialEndsOn,
    DateOnly? GraceExtendedUntil,
    bool AutoRenew,
    bool CancelAtPeriodEnd,
    bool IsManualHold,
    DateOnly? ManualHoldFrom,
    string? ManualHoldReason,
    int? IngestDaysOverride,
    string TimeZoneId,
    DateTime StatusChangedAtUtc,
    int? PendingPlanVersionId,
    BillingCycle? PendingCycle,
    int? PendingUnits,
    int? TerminationRequestedByUserId,
    DateTime? TerminationRequestedAtUtc,
    string? TerminationReason,
    LifecycleRules Rules,
    DateOnly? OldestUnpaidDueOn,
    decimal Outstanding,
    int OpenInvoiceCount,
    int UnitsInUse,
    byte[] RowVersion)
{
    public decimal DiscountPct => SubscriptionPricing.DiscountPercent(Cycle, QuarterlyDiscountPct, YearlyDiscountPct);

    /// <summary>The subscription's own copy of the plan's yearly price (SG-47), taken with <see cref="UnitPrice"/>.</summary>
    public decimal? UnitPriceYearly { get; init; }

    /// <summary>Paid modules next to the plan, on this subscription's cycle and in its currency.</summary>
    public IReadOnlyList<SubscriptionAddOn> AddOns { get; init; } = [];

    /// <summary>False on a flat plan without Fleet: a cargo company writes down its own vehicles and pays the same however many there are.</summary>
    public bool CountsVehicles { get; init; } = true;

    /// <summary>The vehicles that count against <see cref="LicensedUnits"/>.</summary>
    public int CountedUnits => CountsVehicles ? UnitsInUse : 0;

    /// <summary>The renewal invoice of the period after the current one is already out.</summary>
    public bool NextPeriodInvoiced { get; init; }

    /// <summary>What one billing period of the plan alone costs: the subscription's own snapshot price, not the plan's list price.</summary>
    public decimal PlanAmount => SubscriptionPricing.PeriodAmount(
        UnitPrice,
        UnitPriceYearly,
        PricingModel == SubscriptionPlanVersionSeed.PricingFlat ? 1 : LicensedUnits,
        Cycle, DiscountPct, CurrencyCode);

    /// <summary>What one billing period of a paid module costs.</summary>
    public decimal AddOnAmount(SubscriptionAddOn addOn) => SubscriptionPricing.PeriodAmount(
        addOn.PriceMonthly, addOn.PriceYearly, 1, Cycle, DiscountPct, CurrencyCode);

    /// <summary>What one billing period costs at renewal: the plan plus every paid module that renews.</summary>
    public decimal RecurringAmount => PlanAmount + AddOns.Where(a => a.Renews).Sum(AddOnAmount);

    /// <summary>Monthly equivalent of <see cref="RecurringAmount"/>, two decimals (reporting only).</summary>
    public decimal MonthlyRecurring => SubscriptionPricing.MonthlyEquivalent(RecurringAmount, Cycle, CurrencyCode);

    public DateOnly StatusChangedOn => SubscriptionClock.ToLocalDate(StatusChangedAtUtc, TimeZoneId);

    public DateOnly Today(DateTimeOffset utcNow) => SubscriptionClock.Today(utcNow, TimeZoneId);

    public SubscriptionSnapshot Snapshot() => new(
        Id, TenantId, Status, Rules, CurrentPeriodStart, CurrentPeriodEnd, PaidThrough, TrialEndsOn,
        OldestUnpaidDueOn, GraceExtendedUntil, AutoRenew, CancelAtPeriodEnd, IsManualHold, ManualHoldFrom,
        StatusChangedOn, TimeZoneId, RowVersion);

    public SubscriptionTimeline Timeline(DateOnly today) => SubscriptionEvaluator.Timeline(Snapshot(), today);

    public AccessLevel Access => SubscriptionEvaluator.AccessFor(Status);
}

public sealed record InvoiceLine(string Description, decimal Quantity, decimal UnitPrice, decimal Amount);

/// <summary>An invoice or credit note the repository will number and insert.</summary>
public sealed record InvoiceDraft(
    string Kind,
    string Source,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    DateOnly IssuedOn,
    DateOnly DueOn,
    decimal Amount,
    string CurrencyCode,
    IReadOnlyList<InvoiceLine> Lines,
    string PlanName,
    int? PlanVersionId = null,
    int? Units = null,
    decimal? UnitPrice = null,
    string? Notes = null)
{
    public const string KindInvoice = "Invoice";
    public const string KindCreditNote = "CreditNote";

    public const string SourceRenewal = "Renewal";
    public const string SourceManual = "Manual";
    public const string SourcePlanChange = "PlanChange";
    public const string SourceLegacy = "Legacy";
    public const string SourceComplimentary = "Complimentary";

    public const string StatusDraft = "Draft";
    public const string StatusOpen = "Open";
    public const string StatusPartiallyPaid = "PartiallyPaid";
    public const string StatusPaid = "Paid";
    public const string StatusVoid = "Void";
}

/// <summary>One line of the append-only activity log.</summary>
public sealed record SubscriptionEventDraft(
    string EventType,
    string Category,
    string Summary,
    string? Reason = null,
    SubscriptionStatus? From = null,
    SubscriptionStatus? To = null,
    object? Data = null,
    string? DedupeKey = null)
{
    public const string CategoryStatus = "Status";
    public const string CategoryMoney = "Money";
    public const string CategoryOverride = "Override";
    public const string CategoryDevice = "Device";
    public const string CategoryNotice = "Notice";
    public const string CategoryPlan = "Plan";
}

/// <summary>
/// What a command or the engine wants changed, decided by pure code and applied by the
/// repository in one transaction: new field values, invoices to raise, events to append.
/// The status in <see cref="Next"/> is a request; the repository still runs the evaluator and
/// the state machine over it, so a command cannot store a status the rules would not allow.
/// </summary>
public sealed record SubscriptionMutation(
    SubscriptionState Next,
    IReadOnlyList<SubscriptionEventDraft> Events,
    IReadOnlyList<InvoiceDraft>? Invoices = null,
    /// <summary>The plan changed: the tenant's module rows must be rebuilt from plan + overrides.</summary>
    bool SyncModules = false,
    /// <summary>The subscription was terminated: its device licences are deactivated.</summary>
    bool ReleaseDevices = false,
    /// <summary>Reason stored on the status-change event when the evaluator moves the status.</summary>
    string? StatusReason = null);

/// <summary>What came out of a mutation.</summary>
public sealed record SubscriptionMutationResult(
    SubscriptionState State,
    SubscriptionStatus PreviousStatus,
    bool Changed,
    IReadOnlyList<string> InvoiceNumbers)
{
    public bool StatusChanged => State.Status != PreviousStatus;
}

/// <summary>The requested status change is not one the state machine allows (HTTP 422).</summary>
public sealed class InvalidSubscriptionTransitionException(string message) : Exception(message)
{
    public InvalidSubscriptionTransitionException(SubscriptionStatus from, SubscriptionStatus to)
        : this($"A subscription cannot go from {from.Display()} to {to.Display()}.") { }
}

/// <summary>A rule of the subscription model said no; safe to show to the user (HTTP 422).</summary>
public sealed class SubscriptionRuleException(string message) : Exception(message);

/// <summary>Machine codes of a subscription block (HTTP 402). Clients switch on the code, never on the message.</summary>
public static class SubscriptionBlockCodes
{
    public const string ReadOnly = "SUBSCRIPTION_READ_ONLY";
    public const string Suspended = "SUBSCRIPTION_SUSPENDED";
    public const string ModuleNotLicensed = "MODULE_NOT_LICENSED";
    public const string LimitReached = "LIMIT_REACHED";
    public const string DeviceLicenceSuspended = "DEVICE_LICENCE_SUSPENDED";
    public const string BillingScopeOnly = "BILLING_SCOPE_ONLY";
}

/// <summary>
/// A request was stopped by the subscription (HTTP 402, <c>application/problem+json</c>).
/// </summary>
public sealed class SubscriptionBlockedException(
    string code,
    string title,
    SubscriptionStatus status,
    DateOnly? suspendsOn = null,
    string? detail = null) : Exception(title)
{
    public string Code { get; } = code;
    public string Title { get; } = title;
    public SubscriptionStatus Status { get; } = status;
    public DateOnly? SuspendsOn { get; } = suspendsOn;
    public string? Detail { get; } = detail;

    /// <summary>Last segment of the problem type URL: <c>subscription-read-only</c>.</summary>
    public string Slug => Code.ToLowerInvariant().Replace('_', '-');
}
