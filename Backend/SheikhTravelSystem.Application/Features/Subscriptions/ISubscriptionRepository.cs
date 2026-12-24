using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions;

/// <summary>An override as stored. Kind: AddModule, RemoveModule, Limit, Rule.</summary>
public sealed record OverrideRecord(
    int Id,
    int TenantId,
    string Kind,
    string Key,
    int? Value,
    DateOnly StartsOn,
    DateOnly? ExpiresOn,
    string Status,
    string Reason,
    int? RequestedByUserId,
    string? RequestedByName,
    DateTime RequestedAtUtc,
    int? ApprovedByUserId,
    string? ApprovedByName,
    DateTime? ApprovedAtUtc)
{
    public const string KindAddModule = "AddModule";
    public const string KindRemoveModule = "RemoveModule";
    public const string KindLimit = "Limit";
    public const string KindRule = "Rule";

    public const string StatusPending = "Pending";
    public const string StatusActive = "Active";
    public const string StatusExpired = "Expired";
    public const string StatusRemoved = "Removed";
    public const string StatusRejected = "Rejected";

    public bool IsInForce(DateOnly today)
        => Status == StatusActive && StartsOn <= today && (ExpiresOn is null || today <= ExpiresOn);
}

public sealed record PlanModuleRecord(string ModuleCode, bool IsAddOn)
{
    /// <summary>Price of an add-on per company, in the plan version's currency; null = not sold on its own.</summary>
    public decimal? PriceMonthly { get; init; }
    public decimal? PriceYearly { get; init; }
    public bool PriceIsPlaceholder { get; init; }
}

public sealed record PlanLimitRecord(string LimitKey, int? LimitValue, bool IsHard, string? Note);

public sealed record UsageCounts(int Users, int Drivers, int Vehicles, int GpsDevices, int Branches);

/// <summary>Everything the entitlement of one tenant is computed from.</summary>
public sealed record EntitlementData(
    SubscriptionState State,
    IReadOnlyList<PlanModuleRecord> PlanModules,
    IReadOnlyList<PlanLimitRecord> PlanLimits,
    IReadOnlyList<OverrideRecord> Overrides,
    UsageCounts Usage,
    string? OldestOpenInvoiceNumber,
    int? OldestOpenInvoiceId,
    decimal OldestOpenInvoiceBalance,
    DateOnly? OldestOpenInvoiceDueOn);

public sealed record PaymentInput(
    decimal Amount,
    string CurrencyCode,
    DateOnly ReceivedOn,
    string Method,
    string Reference,
    string? ProofFileName,
    string? ProofPath,
    Guid IdempotencyKey,
    string Reason);

public sealed record PaymentResult(
    int PaymentId,
    bool Replayed,
    string InvoiceNumber,
    string InvoiceStatus,
    decimal InvoiceBalance,
    SubscriptionMutationResult Subscription);

public sealed record DeviceLicenceChange(
    /// <summary>Activate, Suspend or Deactivate.</summary>
    string Action,
    string Reason,
    string? Note,
    bool StopBilling,
    DateOnly? ResumeOn);

public enum SubscriptionSetupMode
{
    /// <summary>A company found without a managed subscription: Active from today, as the old code treated it.</summary>
    Lazy,
    /// <summary>A newly provisioned company: Trial when the plan has trial days, otherwise Active with a first invoice.</summary>
    Provisioned,
    /// <summary>Created but not started: waits for "Start trial" or "Activate".</summary>
    Pending
}

/// <param name="ModuleCodes">The modules chosen for the company; null = exactly the plan's modules.</param>
/// <param name="StartDate">When the subscription starts; null = today (the company's local date).</param>
public sealed record SubscriptionSetup(
    string? PlanCode,
    BillingCycle Cycle,
    int? Units,
    SubscriptionSetupMode Mode,
    IReadOnlyList<string>? ModuleCodes = null,
    string? ModuleReason = null,
    DateOnly? StartDate = null);

public sealed record OutboxMessage(long Id, string Type, int TenantId, string Payload, int Attempts);

public sealed record LifecycleRunStats(int Evaluated, int Changed, int InvoicesIssued, int NoticesSent);

/// <summary>Completed payments in one currency.</summary>
public sealed record CollectedTotal(string CurrencyCode, decimal ThisMonth, decimal AllTime);

public sealed record LifecycleRunInfo(DateTime StartedAtUtc, DateTime? FinishedAtUtc, int Evaluated, int Changed, string? Error);

public sealed record PlanVersionDraft(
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
    IReadOnlyList<PlanLimitDto> Limits)
{
    /// <summary>Exact price of a whole year per unit (per company for a flat plan). Null or 0 = derived from the monthly price.</summary>
    public decimal? PriceYearly { get; init; }

    /// <summary>Prices of the add-on modules. Null = keep the prices the draft has (a client that does not know them).</summary>
    public IReadOnlyList<AddOnPriceDto>? AddOnPrices { get; init; }

    /// <summary>The price is a dummy one. Null = leave as it is.</summary>
    public bool? PriceIsPlaceholder { get; init; }
}

public sealed record ChangeRequestRecord(
    int Id,
    int TenantId,
    string TenantName,
    string Kind,
    string? RequestedPlanCode,
    int? RequestedUnits,
    string? RequestedBillingCycle,
    string? Note,
    string? RequestedByName,
    DateTime RequestedAtUtc);

public sealed record PendingOverrideRecord(int Id, int TenantId, string TenantName, string Kind, string Key, DateOnly? ExpiresOn, int? RequestedByUserId);

/// <summary>
/// Storage of the subscription model. Tenant-owned rows are always read and written with the
/// tenant id the caller passes, which comes from the token for tenant endpoints and from an
/// authorised platform route for platform endpoints. Methods without a tenant id are
/// platform-scope and are only reachable through endpoints that require a platform permission.
/// </summary>
public interface ISubscriptionRepository
{
    // ── State ───────────────────────────────────────────────────────────────────────────────
    Task<SubscriptionState?> GetStateAsync(int tenantId, CancellationToken ct = default);

    /// <summary>The tenant's subscription; a tenant that has none yet gets a default one first.</summary>
    Task<SubscriptionState> EnsureAsync(int tenantId, DateTimeOffset utcNow, CancellationToken ct = default);

    /// <summary>
    /// Gives a company its first managed subscription: plan version snapshot, units, period,
    /// status, and overrides for any module choice that differs from the plan.
    /// </summary>
    Task<SubscriptionState> InitialiseAsync(int tenantId, SubscriptionSetup setup, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default);

    /// <summary>Platform scope: every tenant's subscription.</summary>
    Task<IReadOnlyList<SubscriptionState>> GetAllStatesAsync(CancellationToken ct = default);

    Task<EntitlementData?> GetEntitlementDataAsync(int tenantId, DateTimeOffset utcNow, CancellationToken ct = default);

    /// <summary>
    /// Loads the subscription, lets <paramref name="decide"/> say what to change, and applies it
    /// in one transaction together with the status the evaluator gives afterwards. Null from
    /// <paramref name="decide"/> means "only re-evaluate". A stale
    /// <paramref name="expectedRowVersion"/> throws a conflict; a status change the state machine
    /// does not allow throws <see cref="InvalidSubscriptionTransitionException"/>.
    /// </summary>
    Task<SubscriptionMutationResult> MutateAsync(
        int tenantId,
        string? expectedRowVersion,
        SubscriptionActor actor,
        DateTimeOffset utcNow,
        Func<SubscriptionState, DateOnly, PlanVersionInfo?, SubscriptionMutation?> decide,
        CancellationToken ct = default);

    /// <summary>Runs <paramref name="decide"/> on the current state without storing anything.</summary>
    Task<(SubscriptionState State, SubscriptionMutation? Mutation, DateOnly Today)> PreviewAsync(
        int tenantId,
        DateTimeOffset utcNow,
        Func<SubscriptionState, DateOnly, PlanVersionInfo?, SubscriptionMutation?> decide,
        CancellationToken ct = default);

    // ── Plans ───────────────────────────────────────────────────────────────────────────────
    Task<PlanVersionInfo?> GetPlanVersionAsync(int planVersionId, CancellationToken ct = default);
    Task<PlanVersionInfo?> GetPublishedPlanVersionAsync(string planCode, string? currencyCode, CancellationToken ct = default);
    Task<IReadOnlyList<PlanVersionDto>> GetPlanVersionsAsync(CancellationToken ct = default);
    Task<PlanVersionDto?> GetPlanVersionDetailAsync(int planVersionId, CancellationToken ct = default);
    Task<int> CreatePlanAsync(string planCode, string name, string? description, PlanVersionDraft firstVersion, SubscriptionActor actor, CancellationToken ct = default);
    Task<int> CreateDraftVersionAsync(string planCode, SubscriptionActor actor, CancellationToken ct = default);
    Task SaveDraftVersionAsync(int planVersionId, PlanVersionDraft draft, SubscriptionActor actor, CancellationToken ct = default);
    /// <summary>Deletes a draft version and returns the plan code and version number.</summary>
    Task<DraftVersionDeleted> DeleteDraftVersionAsync(int planVersionId, CancellationToken ct = default);
    /// <summary>Publishes a draft and archives the version it replaces. Returns the tenants on the replaced version.</summary>
    Task<IReadOnlyList<int>> PublishVersionAsync(int planVersionId, SubscriptionActor actor, CancellationToken ct = default);
    /// <summary>Archives or restores a plan on the caller's connection/tx. Returns the change details, or null when the plan doesn't exist.</summary>
    Task<PlanArchiveChange?> SetPlanArchivedAsync(System.Data.IDbConnection connection, System.Data.IDbTransaction transaction, string planCode, bool archived, CancellationToken ct = default);
    Task<IReadOnlyList<(int TenantId, string TenantName)>> GetTenantsOnVersionAsync(int planVersionId, CancellationToken ct = default);

    // ── Billing ─────────────────────────────────────────────────────────────────────────────
    Task<IReadOnlyList<SubscriptionInvoiceDto>> GetInvoicesAsync(int tenantId, DateOnly today, CancellationToken ct = default);
    Task<SubscriptionInvoiceDto?> GetInvoiceAsync(int tenantId, int invoiceId, DateOnly today, CancellationToken ct = default);
    Task<IReadOnlyList<SubscriptionPaymentDto>> GetPaymentsAsync(int tenantId, CancellationToken ct = default);
    Task<(string? Path, string? FileName)> GetPaymentProofAsync(int tenantId, int paymentId, CancellationToken ct = default);
    Task<PaymentResult> RecordPaymentAsync(int tenantId, int invoiceId, PaymentInput payment, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default);
    Task<SubscriptionMutationResult> VoidInvoiceAsync(int tenantId, int invoiceId, string reason, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default);
    Task<string> IssueCreditNoteAsync(int tenantId, int invoiceId, decimal amount, string reason, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default);
    Task<(int InvoiceId, string Number)> CreateManualInvoiceAsync(int tenantId, InvoiceDraft draft, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default);
    Task MarkInvoiceEmailedAsync(int tenantId, int invoiceId, CancellationToken ct = default);
    Task<string?> GetBillingEmailAsync(int tenantId, CancellationToken ct = default);
    /// <summary>The company's billing party for invoices: legal name, TRN, address, contact name.</summary>
    Task<GetInvoiceDocument.InvoicePartyRecord> GetInvoicePartyAsync(int tenantId, CancellationToken ct = default);

    // ── Overrides and modules ───────────────────────────────────────────────────────────────
    Task<IReadOnlyList<OverrideRecord>> GetOverridesAsync(int tenantId, CancellationToken ct = default);
    Task<int> AddOverrideAsync(int tenantId, string kind, string key, int? value, DateOnly startsOn, DateOnly? expiresOn, string reason, bool needsSecondApprover, SubscriptionActor actor, CancellationToken ct = default);
    Task ApproveOverrideAsync(int tenantId, int overrideId, SubscriptionActor actor, CancellationToken ct = default);
    Task CloseOverrideAsync(int tenantId, int overrideId, string newStatus, string reason, SubscriptionActor actor, CancellationToken ct = default);
    Task SetOverrideExpiryAsync(int tenantId, int overrideId, DateOnly? expiresOn, string reason, SubscriptionActor actor, CancellationToken ct = default);
    /// <summary>Platform scope: expires overrides whose end date has passed. Returns the tenants touched.</summary>
    Task<IReadOnlyList<int>> ExpireOverridesAsync(DateTimeOffset utcNow, CancellationToken ct = default);
    Task<IReadOnlyList<PendingOverrideRecord>> GetPendingOverridesAsync(CancellationToken ct = default);

    // ── Device licences ─────────────────────────────────────────────────────────────────────
    Task<IReadOnlyList<DeviceLicenceDto>> GetDeviceLicencesAsync(int tenantId, DateOnly? subscriptionValidTo, CancellationToken ct = default);
    Task<int?> ChangeDeviceLicenceAsync(int tenantId, int licenceId, DeviceLicenceChange change, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default);
    /// <summary>Platform scope: licences for devices registered since the last run, and suspended ones due to resume.</summary>
    Task<IReadOnlyList<int>> MaintainDeviceLicencesAsync(DateTimeOffset utcNow, CancellationToken ct = default);
    Task<IReadOnlyList<(int LicenceId, int GpsDeviceId, int? TraccarDeviceId, string Status, bool? TraccarDisabled)>> GetDeviceLicenceLinksAsync(int tenantId, CancellationToken ct = default);
    Task SetTraccarDisabledAsync(int tenantId, int licenceId, bool disabled, CancellationToken ct = default);

    // ── Activity, notices, change requests ──────────────────────────────────────────────────
    Task<IReadOnlyList<ActivityEntryDto>> GetActivityAsync(int tenantId, string? category, int take, CancellationToken ct = default);
    /// <summary>Records a notice once. False when this tenant already has one with the same key.</summary>
    Task<bool> TryRecordNoticeAsync(int tenantId, string dedupeKey, string eventType, string summary, CancellationToken ct = default);
    Task AppendEventAsync(int tenantId, SubscriptionEventDraft draft, SubscriptionActor actor, CancellationToken ct = default);
    Task<(int Count, DateTime? LastAtUtc)> GetReminderStatsAsync(int tenantId, CancellationToken ct = default);
    Task<int> CreateChangeRequestAsync(int tenantId, string kind, string? planCode, int? units, string? billingCycle, string? note, SubscriptionActor actor, CancellationToken ct = default);
    Task<IReadOnlyList<ChangeRequestRecord>> GetOpenChangeRequestsAsync(int? tenantId, CancellationToken ct = default);
    /// <summary>Platform scope: closes a request by id and returns the tenant it belongs to, for the audit event.</summary>
    Task<int> CloseChangeRequestAsync(int requestId, string status, string? note, SubscriptionActor actor, CancellationToken ct = default);
    Task<IReadOnlyList<int>> GetBillingUserIdsAsync(int tenantId, CancellationToken ct = default);
    /// <summary>When the company was created, and who asked for a pending termination.</summary>
    Task<(DateTime? CreatedAtUtc, string? TerminationRequestedByName)> GetTenantProfileAsync(int tenantId, CancellationToken ct = default);
    /// <summary>Platform scope: what the one-off data migration decided for each company.</summary>
    Task<IReadOnlyList<MigrationReviewRowDto>> GetMigrationReviewAsync(CancellationToken ct = default);

    // ── Outbox and engine ───────────────────────────────────────────────────────────────────
    /// <summary>Highest outbox id; a node starts its fan-out reading from here.</summary>
    Task<long> GetOutboxHeadAsync(CancellationToken ct = default);
    /// <summary>Messages after <paramref name="afterId"/>, for work every node does itself (cache, live clients).</summary>
    Task<IReadOnlyList<OutboxMessage>> GetOutboxSinceAsync(long afterId, int take, CancellationToken ct = default);
    /// <summary>Claims messages for work that must happen once across the farm (Traccar, notifications).</summary>
    Task<IReadOnlyList<OutboxMessage>> ClaimOutboxAsync(int take, CancellationToken ct = default);
    /// <summary>Gives a claimed message back after a failure so it is tried again, up to five times.</summary>
    Task ReleaseOutboxAsync(long id, string error, CancellationToken ct = default);
    Task<IReadOnlyList<int>> GetLiveTenantIdsAsync(CancellationToken ct = default);
    /// <summary>
    /// Runs <paramref name="body"/> while holding the lifecycle lock, so only one node of the
    /// farm runs the engine. Returns null when another node holds the lock.
    /// </summary>
    Task<LifecycleRunStats?> RunExclusiveAsync(Func<CancellationToken, Task<LifecycleRunStats>> body, DateTimeOffset utcNow, CancellationToken ct = default);
    Task<LifecycleRunInfo?> GetLastLifecycleRunAsync(CancellationToken ct = default);

    /// <summary>
    /// Money actually received from companies (SG-47): completed payments per currency, all time and
    /// since <paramref name="monthStart"/> (the payment's received-on date; its UTC time when none was
    /// entered, compared with <paramref name="monthStartUtc"/>). Platform scope.
    /// </summary>
    Task<IReadOnlyList<CollectedTotal>> GetCollectedAsync(DateOnly monthStart, DateTime monthStartUtc, CancellationToken ct = default);

    /// <summary>Limit check inside the caller's insert transaction; holds a lock so two creates cannot both pass.</summary>
    /// <summary>Writes the effective limits to the columns the older readers use.</summary>
    Task SyncLegacyLimitsAsync(int tenantId, int? users, int? drivers, int? branches, int? storageGb, int? aiCredits, CancellationToken ct = default);

    Task EnsureCapacityAsync(System.Data.IDbConnection connection, System.Data.IDbTransaction transaction, int tenantId, string limitKey, int adding = 1, CancellationToken ct = default);
}

/// <summary>What DeleteDraftVersionAsync returns. Never a nullable tuple (Dapper bug).</summary>
public sealed class DraftVersionDeleted
{
    public required string PlanCode { get; init; }
    public int Version { get; init; }
}

/// <summary>What SetPlanArchivedAsync returns. Never a nullable tuple (Dapper bug).</summary>
public sealed class PlanArchiveChange
{
    public required string PlanCode { get; init; }
    public string? PlanName { get; init; }
    public required string StatusBefore { get; init; }
    public required string StatusAfter { get; init; }
    public IReadOnlyList<int> VersionIds { get; init; } = [];
}
