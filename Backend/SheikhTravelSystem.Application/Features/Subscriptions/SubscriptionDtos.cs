using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

// Every enum here is sent as its name (SubscriptionStatus, AccessLevel, BillingCycle); the ERP
// has a matching union for each in core/subscription/subscription.models.ts.

public sealed record CurrencyAmountDto(string CurrencyCode, decimal Amount);

// ── S1 · Subscriptions overview ─────────────────────────────────────────────────────────────

public sealed record SubscriptionListRowDto(
    int TenantId,
    string TenantName,
    string? TenantCode,
    string PlanCode,
    string PlanName,
    int PlanVersion,
    BillingCycle BillingCycle,
    bool AutoRenew,
    SubscriptionStatus Status,
    bool IsManualHold,
    string? HoldReason,
    int UnitsUsed,
    int LicensedUnits,
    /// <summary>"Suspends", "Read-only", "Trial ends", "Next invoice", "Ends", "Retention ends", "Manual hold", "Created".</summary>
    string KeyDateLabel,
    DateOnly? KeyDate,
    string? KeyDateHint,
    bool KeyDateUrgent,
    decimal Outstanding,
    /// <summary>Monthly recurring amount; 0 when the status does not count towards MRR.</summary>
    decimal Mrr,
    string CurrencyCode,
    DateOnly? SuspendsOn,
    bool OverLimit,
    bool NeedsAction,
    /// <summary>RecordPayment, Remind, Convert, UndoCancel, Reactivate, Renew, StartTrial, or null.</summary>
    string? PrimaryAction);

public sealed record SubscriptionKpisDto(
    int Total,
    int Pending,
    int Trial,
    int Active,
    int PastDue,
    int Restricted,
    int Suspended,
    int Cancelled,
    int Expired,
    int Terminated,
    int TrialsEndingWithin7Days,
    int ManualHolds,
    /// <summary>Fewest days of retention left among expired subscriptions.</summary>
    int? ExpiredRetentionDaysLeft,
    IReadOnlyList<CurrencyAmountDto> PastDueOutstanding,
    IReadOnlyList<CurrencyAmountDto> RestrictedOutstanding,
    /// <summary>Monthly recurring revenue of Active, Past due, Restricted and Cancelled subscriptions.</summary>
    IReadOnlyList<CurrencyAmountDto> Mrr,
    IReadOnlyList<CurrencyAmountDto> Outstanding,
    int TenantsWithOutstanding,
    int SuspendingWithin7Days,
    int OverLimit,
    DateTime? LastLifecycleRunUtc,
    /// <summary>No engine run in three hours: the statuses on screen may be stale.</summary>
    bool LifecycleRunOverdue)
{
    /// <summary>Annual recurring revenue: the yearly value of the subscriptions counted in <see cref="Mrr"/>.</summary>
    public IReadOnlyList<CurrencyAmountDto> Arr { get; init; } = [];

    /// <summary>Completed payments received this calendar month (Pakistan time).</summary>
    public IReadOnlyList<CurrencyAmountDto> CollectedThisMonth { get; init; } = [];

    /// <summary>Completed payments received, all time.</summary>
    public IReadOnlyList<CurrencyAmountDto> CollectedAllTime { get; init; } = [];
}

public sealed record NeedsActionItemDto(
    /// <summary>Restricted, PastDue, TrialEnding, OverrideApproval, TerminationApproval, ChangeRequest, OverLimit, LifecycleRun.</summary>
    string Kind,
    int TenantId,
    string TenantName,
    SubscriptionStatus? Status,
    string Line,
    IReadOnlyList<string> Actions,
    int? ReferenceId = null);

public sealed record SubscriptionsPageDto(
    SubscriptionKpisDto Kpis,
    IReadOnlyList<NeedsActionItemDto> NeedsAction,
    IReadOnlyList<SubscriptionListRowDto> Rows);

// ── S4 · Tenant subscription overview ───────────────────────────────────────────────────────

public sealed record PlanSummaryDto(
    int? PlanVersionId,
    string PlanCode,
    string PlanName,
    int PlanVersion,
    string PricingModel,
    decimal UnitPrice,
    int LicensedUnits,
    int MinUnits,
    BillingCycle BillingCycle,
    string CurrencyCode,
    decimal RecurringAmount,
    decimal MonthlyRecurring,
    bool AutoRenew,
    bool CancelAtPeriodEnd);

public sealed record SubscriptionDatesDto(
    DateOnly Today,
    string TimeZoneId,
    DateOnly CurrentPeriodStart,
    DateOnly CurrentPeriodEnd,
    DateOnly? PaidThrough,
    DateOnly? TrialEndsOn,
    DateOnly? OldestUnpaidDueOn,
    DateOnly? GraceEndsOn,
    DateOnly? ReadOnlyFrom,
    DateOnly? SuspendsOn,
    DateOnly? IngestStopsOn,
    DateOnly? TerminationEligibleOn,
    DateOnly? NextInvoiceOn,
    DateOnly? NextInvoicePeriodStart,
    DateOnly? NextInvoicePeriodEnd,
    DateOnly? GraceExtendedUntil,
    DateOnly StatusSince)
{
    /// <summary>When the service paid for ends: the trial end in a trial, otherwise the end of the current period.</summary>
    public DateOnly? ExpiresOn { get; init; }

    /// <summary>The first day of the next period when the subscription renews by itself; null when it will not.</summary>
    public DateOnly? RenewsOn { get; init; }
}

/// <summary>Where a company stands with its invoices (SG-47).</summary>
public static class SubscriptionPaymentStatus
{
    public const string Paid = "Paid";
    public const string NothingDue = "NothingDue";
    public const string Due = "Due";
    public const string PartiallyPaid = "PartiallyPaid";
    public const string Overdue = "Overdue";
}

public sealed record SubscriptionBalanceDto(
    decimal Outstanding,
    int OpenInvoiceCount,
    string CurrencyCode,
    string? OldestOpenInvoiceNumber,
    int? OldestOpenInvoiceId,
    decimal? LastPaymentAmount,
    DateOnly? LastPaymentOn,
    string? LastPaymentMethod,
    string? LastPaymentReference,
    int RemindersSent,
    DateTime? LastReminderAtUtc)
{
    /// <summary><see cref="SubscriptionPaymentStatus"/>: Paid, NothingDue, Due, PartiallyPaid or Overdue.</summary>
    public string PaymentStatus { get; init; } = SubscriptionPaymentStatus.NothingDue;

    /// <summary>Completed payments received from this company, all time, in its billing currency.</summary>
    public decimal PaidToDate { get; init; }
}

/// <summary>"What the tenant experiences now": one line per row of the card.</summary>
public sealed record TenantExperienceDto(
    bool LoginAllowed,
    string Login,
    string Modules,
    bool WritesAllowed,
    string Writes,
    bool GpsIntakeOn,
    string GpsData,
    bool SafetyAlertsDelivered,
    string SafetyAlerts);

public sealed record UsageLimitDto(
    string Key,
    string Label,
    int? Used,
    int? Limit,
    int? PlanLimit,
    /// <summary>Plan, Override or SubscriptionUnits.</summary>
    string Source,
    bool IsHard,
    bool Near,
    bool Over);

public sealed record ActivityEntryDto(
    long Id,
    DateTime OccurredAtUtc,
    string Category,
    string EventType,
    string ActorType,
    string? ActorName,
    string Summary,
    string? Reason,
    SubscriptionStatus? FromStatus,
    SubscriptionStatus? ToStatus);

/// <summary>A marker on the lifecycle bar: period start, invoice due, read-only, today, suspends, period end.</summary>
public sealed record TimelinePointDto(string Code, string Label, DateOnly Date);

public sealed record PendingPlanChangeDto(int PlanVersionId, string PlanName, int PlanVersion, BillingCycle BillingCycle, int Units, DateOnly EffectiveOn);

public sealed record PendingTerminationDto(int RequestedByUserId, string? RequestedByName, DateTime RequestedAtUtc, string? Reason);

public sealed record TenantSubscriptionDto(
    int TenantId,
    string TenantName,
    string? TenantCode,
    DateTime? CustomerSinceUtc,
    SubscriptionStatus Status,
    AccessLevel Access,
    bool IsManualHold,
    string? ManualHoldReason,
    /// <summary>One sentence: what the status is and why.</summary>
    string StatusSentence,
    PlanSummaryDto Plan,
    SubscriptionDatesDto Dates,
    SubscriptionBalanceDto Balance,
    TenantExperienceDto Experience,
    IReadOnlyList<UsageLimitDto> Usage,
    IReadOnlyList<ActivityEntryDto> RecentActivity,
    IReadOnlyList<TimelinePointDto> Timeline,
    /// <summary>Action codes the status allows; the page shows the first as primary.</summary>
    IReadOnlyList<string> Actions,
    PendingPlanChangeDto? PendingChange,
    PendingTerminationDto? PendingTermination,
    int DeviceLicenceCount,
    /// <summary>Opaque; send it back with every write. A stale value answers 409.</summary>
    string RowVersion);

// ── S5 · Entitlements ───────────────────────────────────────────────────────────────────────

public sealed record EntitlementModuleDto(
    string Code,
    string Name,
    string Group,
    /// <summary>Plan, PlanCore, Always, Override, AddOn, NotInPlan or ComingSoon.</summary>
    string Source,
    /// <summary>Available, ReadOnly, Delivering, Restricted, Suspended, Pending or Off.</summary>
    string Now,
    bool Licensed,
    bool InPlan,
    bool IsAddOn,
    int? OverrideId,
    string? OverrideNote,
    IReadOnlyList<EntitlementFeatureDto> Features);

public sealed record EntitlementFeatureDto(string Code, string Name, bool Licensed);

public sealed record OverrideDto(
    int Id,
    /// <summary>AddModule, RemoveModule, Limit or Rule.</summary>
    string Kind,
    string Key,
    string Label,
    int? Value,
    int? PlanValue,
    DateOnly StartsOn,
    DateOnly? ExpiresOn,
    /// <summary>Pending, Active, Expired, Removed or Rejected.</summary>
    string Status,
    string Reason,
    int? RequestedByUserId,
    string? RequestedByName,
    DateTime RequestedAtUtc,
    string? ApprovedByName,
    DateTime? ApprovedAtUtc);

public sealed record EntitlementsPageDto(
    SubscriptionStatus Status,
    string PlanName,
    int PlanVersion,
    IReadOnlyList<EntitlementModuleDto> Modules,
    IReadOnlyList<UsageLimitDto> Limits,
    IReadOnlyList<OverrideDto> Overrides,
    string RowVersion)
{
    /// <summary>Modules the company pays for next to its plan.</summary>
    public IReadOnlyList<PaidModuleDto> PaidModules { get; init; } = [];

    /// <summary>Modules the company could add for a price on its present plan.</summary>
    public IReadOnlyList<PaidModuleOfferDto> PaidModuleOffers { get; init; } = [];
}

/// <summary>A paid module on a subscription. <paramref name="PeriodAmount"/> is per billing cycle.</summary>
public sealed record PaidModuleDto(
    string ModuleCode, string Name, decimal PeriodAmount, BillingCycle BillingCycle, string CurrencyCode,
    DateOnly StartsOn, DateOnly? EndsOn);

public sealed record PaidModuleOfferDto(
    string ModuleCode, string Name, decimal PeriodAmount, BillingCycle BillingCycle, string CurrencyCode, bool PriceIsPlaceholder);

// ── S6 · Device licences ────────────────────────────────────────────────────────────────────

public sealed record DeviceLicenceDto(
    int Id,
    int GpsDeviceId,
    /// <summary>First three and last five digits only; a full IMEI never leaves the server here.</summary>
    string ImeiMasked,
    string? Model,
    string? VehiclePlate,
    /// <summary>Active, Suspended or Deactivated.</summary>
    string Status,
    string? Reason,
    string? Note,
    DateOnly ActivatedOn,
    DateOnly? ResumeOn,
    bool StopBilling,
    /// <summary>FollowsSubscription, None or Released.</summary>
    string ValidTo,
    DateOnly? ValidToDate,
    DateTime? LastDataAtUtc,
    /// <summary>Enabled, Disabled, Removed or NotLinked.</summary>
    string Traccar);

public sealed record DeviceLicencesPageDto(
    int Active,
    int Suspended,
    int Deactivated,
    int LicensedUnits,
    int Available,
    int OfflineOver24h,
    IReadOnlyList<DeviceLicenceDto> Rows);

// ── S7 · Invoices, payments, activity ───────────────────────────────────────────────────────

public sealed record InvoiceLineDto(string Description, decimal Quantity, decimal UnitPrice, decimal Amount);

public sealed record SubscriptionInvoiceDto(
    int Id,
    string Number,
    string? LegacyNumber,
    /// <summary>Invoice or CreditNote.</summary>
    string Kind,
    string Source,
    string? PlanName,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    decimal Total,
    decimal Paid,
    decimal Balance,
    string CurrencyCode,
    DateOnly IssuedOn,
    DateOnly DueOn,
    /// <summary>Draft, Open, PartiallyPaid, Paid or Void, as stored.</summary>
    string Status,
    /// <summary>Open and past its due date. Derived, never stored.</summary>
    bool IsOverdue,
    int OverdueDays,
    IReadOnlyList<InvoiceLineDto> Lines,
    string? Notes,
    DateTime? EmailSentAtUtc,
    /// <summary>RecordPayment, Send, Pdf, Void, CreditNote: what this invoice's state allows.</summary>
    IReadOnlyList<string> Actions);

public sealed record SubscriptionPaymentDto(
    int Id,
    DateOnly ReceivedOn,
    decimal Amount,
    string CurrencyCode,
    string? Method,
    string? Reference,
    int? InvoiceId,
    string? InvoiceNumber,
    string? ProofFileName,
    bool HasProof,
    string? RecordedByName,
    /// <summary>Pending, Completed, Failed or Refunded.</summary>
    string Status);

public sealed record BillingPageDto(
    IReadOnlyList<SubscriptionInvoiceDto> Invoices,
    IReadOnlyList<SubscriptionPaymentDto> Payments,
    /// <summary>Gaps between invoiced periods and payments without proof, in plain words.</summary>
    IReadOnlyList<string> Reconciliation,
    decimal Outstanding,
    string CurrencyCode);

// ── S8 · Consequence previews ───────────────────────────────────────────────────────────────

/// <param name="Tone">neutral, good, warn or bad: how the "after" value is coloured.</param>
public sealed record PreviewLineDto(string Label, string? Before, string After, string Tone = "neutral", bool Strong = false);

public sealed record ConsequencePreviewDto(string Title, IReadOnlyList<PreviewLineDto> Lines, IReadOnlyList<string> Notes);

// ── S2 / S3 · Plan catalog and editor ───────────────────────────────────────────────────────

public sealed record PlanLimitDto(string Key, string Label, int? Value, bool IsHard, string? Note);

/// <summary>Price of a module sold next to a plan, per company, in the plan version's currency.</summary>
/// <param name="PriceYearly">Exact price of a whole year; null = monthly × 12 less the plan's yearly discount.</param>
/// <param name="PriceIsPlaceholder">A dummy price: shown as such to staff until someone sets the real one.</param>
public sealed record AddOnPriceDto(string ModuleCode, decimal PriceMonthly, decimal? PriceYearly = null, bool PriceIsPlaceholder = false);

public sealed record PlanVersionDto(
    int Id,
    string PlanCode,
    string PlanName,
    string? PlanDescription,
    int Version,
    /// <summary>Draft, Published or Archived.</summary>
    string Status,
    /// <summary>PerUnit or Flat.</summary>
    string PricingModel,
    string CurrencyCode,
    decimal UnitPriceMonthly,
    decimal QuarterlyDiscountPct,
    decimal YearlyDiscountPct,
    bool OfferMonthly,
    bool OfferQuarterly,
    bool OfferYearly,
    int MinUnits,
    decimal SetupFee,
    int TrialDays,
    int InvoiceLeadDays,
    int PaymentTermsDays,
    int GraceDays,
    int RestrictDays,
    int SuspendedIngestDays,
    int RetentionDays,
    IReadOnlyList<int> ReminderDays,
    string PlanGroup,
    bool AllowSelfUpgrade,
    bool AllowSelfDowngrade,
    string? ChangeNotes,
    IReadOnlyList<string> Modules,
    IReadOnlyList<string> AddOnModules,
    IReadOnlyList<PlanLimitDto> Limits,
    int TenantCount,
    DateTime? PublishedAtUtc,
    DateTime? UpdatedAtUtc,
    string? UpdatedByName)
{
    /// <summary>Exact yearly price per unit (per company for a flat plan); null = monthly × 12 less the yearly discount.</summary>
    public decimal? PriceYearly { get; init; }

    /// <summary>Prices of the add-on modules. A module in <see cref="AddOnModules"/> without a price here is not sold on its own.</summary>
    public IReadOnlyList<AddOnPriceDto> AddOnPrices { get; init; } = [];

    /// <summary>The plan's price is a dummy one, not agreed yet.</summary>
    public bool PriceIsPlaceholder { get; init; }

    /// <summary>What one year costs per unit on this version, whichever way it is priced.</summary>
    public decimal YearlyUnitPrice => PriceYearly is > 0m
        ? PriceYearly.Value
        : SubscriptionPricing.UnitPriceForCycle(UnitPriceMonthly, BillingCycle.Yearly, YearlyDiscountPct, CurrencyCode);
}

public sealed record PlanCardDto(
    string PlanCode,
    string PlanName,
    string? Description,
    bool IsArchived,
    /// <summary>The version new companies get: the latest published one.</summary>
    PlanVersionDto? Current,
    int? DraftVersionId,
    int? DraftVersion,
    int VersionCount,
    int TenantCount,
    IReadOnlyList<PlanVersionDto> OlderVersions);

public sealed record PlanMatrixCellDto(string PlanCode, /* Included, AddOn or None */ string State);

public sealed record PlanMatrixRowDto(string Code, string Name, string Group, IReadOnlyList<PlanMatrixCellDto> Cells);

public sealed record PlanModuleOptionDto(string Code, string Name, string Group);

public sealed record PlanCatalogDto(
    IReadOnlyList<PlanCardDto> Plans,
    IReadOnlyList<PlanMatrixRowDto> Matrix,
    IReadOnlyList<PlanModuleOptionDto> ModuleOptions,
    int PublishedCount,
    int ArchivedCount);

/// <summary>What publishing a draft changes compared with the published version, and who is on it.</summary>
public sealed record PublishPreviewDto(
    int DraftVersion,
    int? PublishedVersion,
    IReadOnlyList<string> Changes,
    int TenantsOnPublished,
    IReadOnlyList<string> TenantNames);

// ── Tenant side ─────────────────────────────────────────────────────────────────────────────

public sealed record LimitUsageDto(int? Used, int? Limit);

public sealed record MyBannerDto(
    string Level,
    string Code,
    string Message,
    string ActionLabel,
    string ActionRoute,
    bool Dismissible,
    DateOnly? SuspendsOn);

/// <summary><c>GET /api/me/entitlements</c>: the only thing a client checks.</summary>
public sealed record MyEntitlementsDto(
    int TenantId,
    SubscriptionStatus Status,
    AccessLevel AccessLevel,
    bool ReadOnly,
    IReadOnlyList<string> Modules,
    IReadOnlyDictionary<string, LimitUsageDto> Limits,
    MyBannerDto? Banner,
    /// <summary>Platform staff are never subject to a tenant's access level.</summary>
    bool IsPlatformStaff,
    bool IsBillingUser,
    string PlanName,
    DateOnly? SuspendsOn,
    string Version);

public sealed record MySubscriptionDto(
    string TenantName,
    SubscriptionStatus Status,
    AccessLevel AccessLevel,
    string PlanName,
    int LicensedUnits,
    BillingCycle BillingCycle,
    decimal RecurringAmount,
    string CurrencyCode,
    bool AutoRenew,
    bool CancelAtPeriodEnd,
    DateOnly CurrentPeriodEnd,
    DateOnly? RenewsOn,
    DateOnly? TrialEndsOn,
    decimal Outstanding,
    string? OpenInvoiceNumber,
    int? OpenInvoiceId,
    DateOnly? OpenInvoiceDueOn,
    DateOnly? SuspendsOn,
    DateOnly? DataKeptUntil,
    string? BillingEmail,
    IReadOnlyList<UsageLimitDto> Usage,
    IReadOnlyList<SubscriptionInvoiceDto> Invoices,
    bool CanManage,
    bool HasOpenChangeRequest);

// ── Invoice document (print page) and migration review ──────────────────────────────────────

/// <summary>Everything the printable invoice page shows.</summary>
public sealed record InvoiceDocumentDto(
    SubscriptionInvoiceDto Invoice,
    string TenantName,
    string? TenantCode,
    string? BillingEmail,
    IReadOnlyList<SubscriptionPaymentDto> Payments)
{
    // Billing party from TenantBilling — set via object initializer after the constructor call.
    public string? LegalName { get; init; }
    public string? CompanyTRN { get; init; }
    public string? BillingAddress { get; init; }
    public string? BillingContactName { get; init; }
}

/// <summary>One company's row of the migration review: the old label next to the evaluated status.</summary>
public sealed record MigrationReviewRowDto(
    int TenantId,
    string? TenantName,
    string? OldStatus,
    bool? OldTenantIsActive,
    decimal? OldMonthlyAmount,
    string? OldCurrencyCode,
    SubscriptionStatus NewStatus,
    string? PlanCode,
    int? PlanVersion,
    string? BillingCycle,
    decimal? UnitPrice,
    int? LicensedUnits,
    decimal? RecurringAmount,
    string? CurrencyCode,
    DateOnly? OldestUnpaidDueOn,
    DateOnly? SuspendsOn,
    string? Reason,
    DateTime MigratedAtUtc);
