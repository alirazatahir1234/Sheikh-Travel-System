using System.Data;
using System.Text.Json;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// Dapper storage of the subscription model. Every statement that touches a tenant-owned table
/// carries <c>TenantId = @TenantId</c>; the few platform-scope reads (all tenants) have no tenant
/// parameter and are reachable only through endpoints that require a platform permission.
/// </summary>
public sealed partial class SubscriptionRepository(IDbConnectionFactory dbFactory) : ISubscriptionRepository
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private IDbConnection Open()
    {
        var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open) connection.Open();
        return connection;
    }

    private static DateTime Db(DateOnly date) => date.ToDateTime(TimeOnly.MinValue);
    private static DateTime? Db(DateOnly? date) => date?.ToDateTime(TimeOnly.MinValue);
    private static DateOnly Date(DateTime value) => DateOnly.FromDateTime(value);
    private static DateOnly? Date(DateTime? value) => value.HasValue ? DateOnly.FromDateTime(value.Value) : null;

    // ── State ───────────────────────────────────────────────────────────────────────────────

    private sealed class StateRow
    {
        public int Id { get; set; }
        public int TenantId { get; set; }
        public string TenantName { get; set; } = string.Empty;
        public string? TenantCode { get; set; }
        public string? Status { get; set; }
        public int? PlanVersionId { get; set; }
        public string PlanCode { get; set; } = string.Empty;
        public string PlanName { get; set; } = string.Empty;
        public int PlanVersion { get; set; }
        public string PricingModel { get; set; } = SubscriptionPlanVersionSeed.PricingPerUnit;
        public string? BillingCycle { get; set; }
        public string CurrencyCode { get; set; } = "PKR";
        public decimal UnitPrice { get; set; }
        public decimal? UnitPriceYearly { get; set; }
        public int MinUnits { get; set; }
        public int LicensedUnits { get; set; }
        public decimal QuarterlyDiscountPct { get; set; }
        public decimal YearlyDiscountPct { get; set; }
        public DateTime? CurrentPeriodStart { get; set; }
        public DateTime? CurrentPeriodEnd { get; set; }
        public DateTime? PaidThrough { get; set; }
        public DateTime? TrialEndsOn { get; set; }
        public DateTime? GraceExtendedUntil { get; set; }
        public bool AutoRenew { get; set; }
        public bool CancelAtPeriodEnd { get; set; }
        public bool IsManualHold { get; set; }
        public DateTime? ManualHoldFrom { get; set; }
        public string? ManualHoldReason { get; set; }
        public int? IngestDaysOverride { get; set; }
        public string? TimeZoneId { get; set; }
        public DateTime StatusChangedAtUtc { get; set; }
        public int? PendingPlanVersionId { get; set; }
        public string? PendingBillingCycle { get; set; }
        public int? PendingUnits { get; set; }
        public int? TerminationRequestedByUserId { get; set; }
        public DateTime? TerminationRequestedAtUtc { get; set; }
        public string? TerminationReason { get; set; }
        public int? TrialDays { get; set; }
        public int? InvoiceLeadDays { get; set; }
        public int? PaymentTermsDays { get; set; }
        public int? GraceDays { get; set; }
        public int? RestrictDays { get; set; }
        public int? SuspendedIngestDays { get; set; }
        public int? RetentionDays { get; set; }
        public string? ReminderDays { get; set; }
        public DateTime? OldestUnpaidDueOn { get; set; }
        public decimal Outstanding { get; set; }
        public int OpenInvoiceCount { get; set; }
        public int VehiclesInUse { get; set; }
        public bool CountsVehicles { get; set; }
        public int ActiveLicences { get; set; }
        public bool NextPeriodInvoiced { get; set; }
        public byte[] RowVersion { get; set; } = [];
    }

    private sealed class AddOnRow
    {
        public int TenantId { get; set; }
        public string ModuleCode { get; set; } = string.Empty;
        public decimal PriceMonthly { get; set; }
        public decimal? PriceYearly { get; set; }
        public DateTime StartsOn { get; set; }
        public DateTime? EndsOn { get; set; }
    }

    private static SubscriptionAddOn ToAddOn(AddOnRow r) => new(
        r.ModuleCode, r.PriceMonthly, r.PriceYearly is > 0m ? r.PriceYearly : null, Date(r.StartsOn), Date(r.EndsOn));

    private sealed class RuleOverrideRow
    {
        public int TenantId { get; set; }
        public string Key { get; set; } = string.Empty;
        public int? Value { get; set; }
        public DateTime StartsOn { get; set; }
        public DateTime? ExpiresOn { get; set; }
    }

    /// <summary>{0} = lock hint on the subscription row, {1} = tenant filter.</summary>
    private const string StateSql = """
        SELECT
            s.Id, s.TenantId, t.Name AS TenantName, t.Code AS TenantCode, s.Status,
            s.PlanVersionId,
            COALESCE(v.PlanCode, s.SubscriptionCode, N'') AS PlanCode,
            COALESCE(p.DisplayName, s.PlanName, N'') AS PlanName,
            COALESCE(v.Version, 0) AS PlanVersion,
            COALESCE(v.PricingModel, N'PerUnit') AS PricingModel,
            s.BillingCycle,
            COALESCE(NULLIF(s.CurrencyCode, N''), v.CurrencyCode, N'PKR') AS CurrencyCode,
            COALESCE(s.UnitPrice, v.UnitPriceMonthly, 0) AS UnitPrice,
            -- The subscription's own yearly price; the plan's only for a row that never took a snapshot.
            CASE WHEN s.UnitPrice IS NULL THEN v.PriceYearly ELSE s.UnitPriceYearly END AS UnitPriceYearly,
            COALESCE(s.MinUnits, v.MinUnits, 1) AS MinUnits,
            COALESCE(s.LicensedUnits, s.MaxGpsDevices, 1) AS LicensedUnits,
            COALESCE(v.QuarterlyDiscountPct, 0) AS QuarterlyDiscountPct,
            COALESCE(v.YearlyDiscountPct, 0) AS YearlyDiscountPct,
            s.CurrentPeriodStart, s.CurrentPeriodEnd, s.PaidThrough, s.TrialEndsOn, s.GraceExtendedUntil,
            CAST(COALESCE(s.AutoRenew, 1) AS BIT) AS AutoRenew,
            s.CancelAtPeriodEnd, s.IsManualHold, s.ManualHoldFrom, s.ManualHoldReason, s.IngestDaysOverride,
            s.TimeZoneId,
            COALESCE(s.StatusChangedAtUtc, s.UpdatedAt, s.CreatedAt) AS StatusChangedAtUtc,
            s.PendingPlanVersionId, s.PendingBillingCycle, s.PendingUnits,
            s.TerminationRequestedByUserId, s.TerminationRequestedAtUtc, s.TerminationReason,
            v.TrialDays, v.InvoiceLeadDays, v.PaymentTermsDays, v.GraceDays, v.RestrictDays,
            v.SuspendedIngestDays, v.RetentionDays, v.ReminderDays,
            inv.OldestUnpaidDueOn,
            COALESCE(inv.Outstanding, 0) AS Outstanding,
            COALESCE(inv.OpenInvoiceCount, 0) AS OpenInvoiceCount,
            (SELECT COUNT(*) FROM Vehicles x WHERE x.TenantId = s.TenantId AND x.IsDeleted = 0) AS VehiclesInUse,
            CAST(CASE WHEN v.PricingModel = N'Flat' AND NOT EXISTS (
                SELECT 1 FROM TenantModules tm INNER JOIN Modules m ON m.Id = tm.ModuleId
                WHERE tm.TenantId = s.TenantId AND m.ModuleCode = N'FLEET') THEN 0 ELSE 1 END AS BIT) AS CountsVehicles,
            (SELECT COUNT(*) FROM DeviceLicences l WHERE l.TenantId = s.TenantId AND l.Status = N'Active') AS ActiveLicences,
            CAST(CASE WHEN EXISTS (
                SELECT 1 FROM TenantInvoices n
                WHERE n.TenantId = s.TenantId AND n.Kind = N'Invoice' AND n.Status <> N'Void'
                  AND n.Source = N'Renewal' AND n.PeriodStart = DATEADD(day, 1, s.CurrentPeriodEnd)) THEN 1 ELSE 0 END AS BIT) AS NextPeriodInvoiced,
            s.RowVersion
        FROM TenantSubscriptions s {0}
        INNER JOIN Tenants t ON t.Id = s.TenantId
        LEFT JOIN SubscriptionPlanVersions v ON v.Id = s.PlanVersionId
        LEFT JOIN SubscriptionPlans p ON p.SubscriptionCode = v.PlanCode
        OUTER APPLY (
            SELECT MIN(i.DueOn) AS OldestUnpaidDueOn,
                   SUM(i.Amount - i.AmountPaid) AS Outstanding,
                   COUNT(*) AS OpenInvoiceCount
            FROM TenantInvoices i
            WHERE i.TenantId = s.TenantId
              AND i.Kind = N'Invoice'
              AND i.Status IN (N'Open', N'PartiallyPaid')
              AND i.Amount - i.AmountPaid > 0
        ) inv
        {1}
        """;

    private static SubscriptionState ToState(
        StateRow row, IEnumerable<RuleOverrideRow> ruleOverrides, IEnumerable<AddOnRow> addOns, DateTimeOffset utcNow)
    {
        var timeZoneId = SubscriptionClock.Normalize(row.TimeZoneId);
        var today = SubscriptionClock.Today(utcNow, timeZoneId);

        var rules = new LifecycleRules(
            row.TrialDays ?? LifecycleRules.Default.TrialDays,
            row.InvoiceLeadDays ?? LifecycleRules.Default.InvoiceLeadDays,
            row.PaymentTermsDays ?? LifecycleRules.Default.PaymentTermsDays,
            row.GraceDays ?? LifecycleRules.Default.GraceDays,
            row.RestrictDays ?? LifecycleRules.Default.RestrictDays,
            row.SuspendedIngestDays ?? LifecycleRules.Default.SuspendedIngestDays,
            row.RetentionDays ?? LifecycleRules.Default.RetentionDays,
            LifecycleRules.ParseReminderDays(row.ReminderDays));

        foreach (var o in ruleOverrides)
        {
            var inForce = Date(o.StartsOn) <= today && (o.ExpiresOn is null || today <= Date(o.ExpiresOn.Value));
            if (inForce && o.Value is { } value) rules = rules.With(o.Key, value);
        }

        if (row.IngestDaysOverride is { } ingestDays)
            rules = rules with { SuspendedIngestDays = ingestDays };

        var cycle = BillingCycleText.ParseOr(row.BillingCycle);
        var periodStart = Date(row.CurrentPeriodStart) ?? today;
        var periodEnd = Date(row.CurrentPeriodEnd) ?? BillingCycleText.PeriodEnd(periodStart, cycle);

        return new SubscriptionState(
            row.Id, row.TenantId, row.TenantName, row.TenantCode,
            SubscriptionStatusText.ParseOr(row.Status, SubscriptionStatus.Active),
            row.PlanVersionId, row.PlanCode, row.PlanName, row.PlanVersion, row.PricingModel,
            cycle, row.CurrencyCode.Trim().ToUpperInvariant(), row.UnitPrice,
            Math.Max(1, row.MinUnits), Math.Max(1, row.LicensedUnits),
            row.QuarterlyDiscountPct, row.YearlyDiscountPct,
            periodStart, periodEnd, Date(row.PaidThrough), Date(row.TrialEndsOn), Date(row.GraceExtendedUntil),
            row.AutoRenew, row.CancelAtPeriodEnd, row.IsManualHold, Date(row.ManualHoldFrom), row.ManualHoldReason,
            row.IngestDaysOverride, timeZoneId,
            DateTime.SpecifyKind(row.StatusChangedAtUtc, DateTimeKind.Utc),
            row.PendingPlanVersionId,
            row.PendingBillingCycle is null ? null : BillingCycleText.ParseOr(row.PendingBillingCycle),
            row.PendingUnits,
            row.TerminationRequestedByUserId, row.TerminationRequestedAtUtc, row.TerminationReason,
            rules, Date(row.OldestUnpaidDueOn), row.Outstanding, row.OpenInvoiceCount,
            Math.Max(row.VehiclesInUse, row.ActiveLicences), row.RowVersion)
        {
            UnitPriceYearly = row.UnitPriceYearly is > 0m ? row.UnitPriceYearly : null,
            AddOns = addOns.OrderBy(a => a.ModuleCode, StringComparer.OrdinalIgnoreCase).Select(ToAddOn).ToList(),
            NextPeriodInvoiced = row.NextPeriodInvoiced,
            CountsVehicles = row.CountsVehicles
        };
    }

    private static async Task<SubscriptionState?> LoadStateAsync(
        IDbConnection connection, IDbTransaction? tx, int tenantId, bool forUpdate, DateTimeOffset utcNow, CancellationToken ct)
    {
        var sql = string.Format(StateSql, forUpdate ? "WITH (UPDLOCK, ROWLOCK)" : string.Empty, "WHERE s.TenantId = @TenantId");
        var row = await connection.QuerySingleOrDefaultAsync<StateRow>(new CommandDefinition(
            sql, new { TenantId = tenantId }, transaction: tx, cancellationToken: ct));
        if (row is null) return null;

        var ruleOverrides = await connection.QueryAsync<RuleOverrideRow>(new CommandDefinition("""
            SELECT TenantId, [Key], Value, StartsOn, ExpiresOn
            FROM SubscriptionOverrides
            WHERE TenantId = @TenantId AND Kind = N'Rule' AND Status = N'Active'
            """, new { TenantId = tenantId }, transaction: tx, cancellationToken: ct));
        var addOns = await connection.QueryAsync<AddOnRow>(new CommandDefinition("""
            SELECT TenantId, ModuleCode, PriceMonthly, PriceYearly, StartsOn, EndsOn
            FROM TenantSubscriptionAddOns
            WHERE TenantId = @TenantId AND Status = N'Active'
            """, new { TenantId = tenantId }, transaction: tx, cancellationToken: ct));
        return ToState(row, ruleOverrides, addOns, utcNow);
    }

    public async Task<SubscriptionState?> GetStateAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await LoadStateAsync(connection, null, tenantId, false, DateTimeOffset.UtcNow, ct);
    }

    public async Task<IReadOnlyList<SubscriptionState>> GetAllStatesAsync(CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: one row per tenant, no tenant filter by design.
        var rows = (await connection.QueryAsync<StateRow>(new CommandDefinition(
            string.Format(StateSql, string.Empty, "WHERE t.DeletedAt IS NULL ORDER BY t.Name"), cancellationToken: ct))).ToList();
        var overrides = (await connection.QueryAsync<RuleOverrideRow>(new CommandDefinition("""
            SELECT TenantId, [Key], Value, StartsOn, ExpiresOn
            FROM SubscriptionOverrides
            WHERE Kind = N'Rule' AND Status = N'Active'
            """, cancellationToken: ct))).ToLookup(o => o.TenantId);
        // Platform scope: the paid modules of every company, for the same list.
        var addOns = (await connection.QueryAsync<AddOnRow>(new CommandDefinition("""
            SELECT TenantId, ModuleCode, PriceMonthly, PriceYearly, StartsOn, EndsOn
            FROM TenantSubscriptionAddOns
            WHERE Status = N'Active'
            """, cancellationToken: ct))).ToLookup(o => o.TenantId);

        var utcNow = DateTimeOffset.UtcNow;
        return rows.Select(r => ToState(r, overrides[r.TenantId], addOns[r.TenantId], utcNow)).ToList();
    }

    public async Task<SubscriptionState> EnsureAsync(int tenantId, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using (var connection = Open())
        {
            var existing = await LoadStateAsync(connection, null, tenantId, false, utcNow, ct);
            if (existing is { PlanVersionId: not null }) return existing;
        }

        // A company without a managed subscription (created outside provisioning, or before the
        // redesign) gets its plan as Active from today, which is how the old code treated it.
        return await InitialiseAsync(
            tenantId, new SubscriptionSetup(null, BillingCycle.Monthly, null, SubscriptionSetupMode.Lazy),
            SubscriptionActor.System, utcNow, ct);
    }

    private static async Task<UsageCounts> LoadUsageAsync(IDbConnection connection, IDbTransaction? tx, int tenantId, CancellationToken ct)
    {
        var row = await connection.QuerySingleAsync<(int Users, int Drivers, int Vehicles, int GpsDevices, int Branches)>(
            new CommandDefinition("""
                SELECT
                    (SELECT COUNT(*) FROM Users u WHERE u.TenantId = @TenantId AND u.IsDeleted = 0 AND u.IsActive = 1) AS Users,
                    (SELECT COUNT(*) FROM Drivers d WHERE d.TenantId = @TenantId AND d.IsDeleted = 0) AS Drivers,
                    (SELECT COUNT(*) FROM Vehicles v WHERE v.TenantId = @TenantId AND v.IsDeleted = 0) AS Vehicles,
                    (SELECT COUNT(*) FROM GpsDevices g WHERE g.TenantId = @TenantId AND g.IsDeleted = 0) AS GpsDevices,
                    (SELECT COUNT(*) FROM Branches b WHERE b.TenantId = @TenantId) AS Branches
                """, new { TenantId = tenantId }, transaction: tx, cancellationToken: ct));
        return new UsageCounts(row.Users, row.Drivers, row.Vehicles, row.GpsDevices, row.Branches);
    }

    public async Task<EntitlementData?> GetEntitlementDataAsync(int tenantId, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using var connection = Open();
        var state = await LoadStateAsync(connection, null, tenantId, false, utcNow, ct);
        if (state is null) return null;

        var modules = (await connection.QueryAsync<VersionModuleRow>(new CommandDefinition("""
            SELECT ModuleCode, IsAddOn, PriceMonthly, PriceYearly, PriceIsPlaceholder
            FROM SubscriptionPlanVersionModules WHERE PlanVersionId = @PlanVersionId
            """, new { state.PlanVersionId }, cancellationToken: ct)))
            .Select(m => new PlanModuleRecord(m.ModuleCode, m.IsAddOn)
            {
                PriceMonthly = m.PriceMonthly, PriceYearly = m.PriceYearly, PriceIsPlaceholder = m.PriceIsPlaceholder
            }).ToList();
        var limits = (await connection.QueryAsync<PlanLimitRecord>(new CommandDefinition("""
            SELECT LimitKey, LimitValue, IsHard, Note FROM SubscriptionPlanVersionLimits WHERE PlanVersionId = @PlanVersionId
            """, new { state.PlanVersionId }, cancellationToken: ct))).ToList();
        var overrides = await LoadOverridesAsync(connection, null, tenantId, ct);
        var usage = await LoadUsageAsync(connection, null, tenantId, ct);

        var oldest = await connection.QueryFirstOrDefaultAsync<OpenInvoiceRow>(new CommandDefinition("""
            SELECT TOP 1 Id, InvoiceNumber AS Number, Amount - AmountPaid AS Balance, DueOn
            FROM TenantInvoices
            WHERE TenantId = @TenantId AND Kind = N'Invoice'
              AND Status IN (N'Open', N'PartiallyPaid') AND Amount - AmountPaid > 0
            ORDER BY DueOn, Id
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return new EntitlementData(
            state, modules, limits, overrides, usage,
            oldest?.Number, oldest?.Id, oldest?.Balance ?? 0m, Date(oldest?.DueOn));
    }

    private sealed class OpenInvoiceRow
    {
        public int Id { get; set; }
        public string Number { get; set; } = string.Empty;
        public decimal Balance { get; set; }
        public DateTime? DueOn { get; set; }
    }

    // ── Mutation ────────────────────────────────────────────────────────────────────────────

    public async Task<(SubscriptionState State, SubscriptionMutation? Mutation, DateOnly Today)> PreviewAsync(
        int tenantId,
        DateTimeOffset utcNow,
        Func<SubscriptionState, DateOnly, PlanVersionInfo?, SubscriptionMutation?> decide,
        CancellationToken ct = default)
    {
        using var connection = Open();
        var state = await LoadStateAsync(connection, null, tenantId, false, utcNow, ct)
                    ?? throw new NotFoundException("Subscription", tenantId);
        var today = state.Today(utcNow);
        var pendingPlan = state.PendingPlanVersionId is { } pendingId
            ? await LoadPlanVersionAsync(connection, null, pendingId, ct)
            : null;
        return (state, decide(state, today, pendingPlan), today);
    }

    public async Task<SubscriptionMutationResult> MutateAsync(
        int tenantId,
        string? expectedRowVersion,
        SubscriptionActor actor,
        DateTimeOffset utcNow,
        Func<SubscriptionState, DateOnly, PlanVersionInfo?, SubscriptionMutation?> decide,
        CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        var result = await MutateInTransactionAsync(connection, tx, tenantId, expectedRowVersion, actor, utcNow, decide, ct);
        tx.Commit();

        if (!result.Changed) return result;
        var fresh = await LoadStateAsync(connection, null, tenantId, false, utcNow, ct);
        return fresh is null ? result : result with { State = fresh };
    }

    /// <summary>
    /// The one place a subscription row is written. Used by every command and by the engine;
    /// billing and override changes call it inside their own transaction with a null decision
    /// to have the status follow what they just changed.
    /// </summary>
    private async Task<SubscriptionMutationResult> MutateInTransactionAsync(
        IDbConnection connection,
        IDbTransaction tx,
        int tenantId,
        string? expectedRowVersion,
        SubscriptionActor actor,
        DateTimeOffset utcNow,
        Func<SubscriptionState, DateOnly, PlanVersionInfo?, SubscriptionMutation?> decide,
        CancellationToken ct,
        IReadOnlyList<SubscriptionEventDraft>? extraEvents = null)
    {
        var state = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
                    ?? throw new NotFoundException("Subscription", tenantId);

        if (expectedRowVersion is not null
            && !string.Equals(Convert.ToBase64String(state.RowVersion), expectedRowVersion.Trim(), StringComparison.Ordinal))
            throw new ConflictException("This subscription was changed by someone else. Reload it and try again.");

        var today = state.Today(utcNow);
        var pendingPlan = state.PendingPlanVersionId is { } pendingId
            ? await LoadPlanVersionAsync(connection, tx, pendingId, ct)
            : null;

        var mutation = decide(state, today, pendingPlan);
        var previous = state.Status;
        var current = state;
        var changed = false;
        var invoiceNumbers = new List<string>();
        var events = new List<SubscriptionEventDraft>();
        if (extraEvents is not null) events.AddRange(extraEvents);

        if (mutation is not null)
        {
            if (!SubscriptionStateMachine.CanMove(state.Status, mutation.Next.Status))
                throw new InvalidSubscriptionTransitionException(state.Status, mutation.Next.Status);

            // An engine pass that finds nothing new to store writes nothing, so it can run
            // any number of times.
            var fieldsChanged = !mutation.Next.Equals(state);
            if (fieldsChanged)
            {
                await UpdateSubscriptionAsync(connection, tx, state, mutation.Next, utcNow, ct);
                if (!ReferenceEquals(mutation.Next.AddOns, state.AddOns))
                    await WriteAddOnsAsync(connection, tx, tenantId, state, mutation.Next, actor, utcNow, ct);
                changed = true;
            }

            events.AddRange(mutation.Events);

            foreach (var draft in mutation.Invoices ?? [])
            {
                var inserted = await InsertInvoiceAsync(connection, tx, tenantId, draft, actor, utcNow, ct);
                if (inserted is null) continue;
                invoiceNumbers.Add(inserted.Value.Number);
                events.Add(InvoiceIssuedEvent(draft, inserted.Value.Number));
                events.AddRange(inserted.Value.CreditEvents);
                changed = true;
            }

            if (mutation.ReleaseDevices)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE DeviceLicences
                    SET Status = N'Deactivated', Reason = N'Subscription terminated', ResumeOn = NULL,
                        StatusChangedAtUtc = @Now, UpdatedByUserId = @UserId
                    WHERE TenantId = @TenantId AND Status <> N'Deactivated';
                    """, new { TenantId = tenantId, Now = utcNow.UtcDateTime, actor.UserId }, transaction: tx, cancellationToken: ct));
                changed = true;
            }

            if (changed)
            {
                current = await LoadStateAsync(connection, tx, tenantId, false, utcNow, ct)
                          ?? throw new NotFoundException("Subscription", tenantId);
            }
        }

        // The status always follows the rules, whatever the command asked for. Each step of the
        // way is a change the state machine allows, and each step gets its own event.
        var hops = new List<(SubscriptionStatus From, SubscriptionStatus To)>();
        if (current.Status != previous) hops.Add((previous, current.Status));

        var evaluated = SubscriptionEvaluator.Evaluate(current.Snapshot(), today);
        if (evaluated != current.Status)
        {
            var path = SubscriptionStateMachine.Path(current.Status, evaluated)
                       ?? throw new InvalidSubscriptionTransitionException(current.Status, evaluated);
            var from = current.Status;
            foreach (var step in path)
            {
                hops.Add((from, step));
                from = step;
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE TenantSubscriptions
                SET Status = @Status, StatusChangedAtUtc = @Now, UpdatedAt = @Now
                WHERE TenantId = @TenantId;
                """, new { TenantId = tenantId, Status = evaluated.ToString(), Now = utcNow.UtcDateTime },
                transaction: tx, cancellationToken: ct));
            current = current with { Status = evaluated, StatusChangedAtUtc = utcNow.UtcDateTime };
            changed = true;
        }

        for (var i = 0; i < hops.Count; i++)
        {
            var (from, to) = hops[i];
            var index = i == 0
                ? events.FindIndex(e => e.Category == SubscriptionEventDraft.CategoryStatus && e.From is null && e.To is null)
                : -1;
            if (index >= 0)
            {
                events[index] = events[index] with { From = from, To = to };
            }
            else
            {
                events.Add(new SubscriptionEventDraft(
                    "StatusChanged", SubscriptionEventDraft.CategoryStatus,
                    $"Status {from.Display()} → {to.Display()}",
                    RuleReason(from, to, current, i == hops.Count - 1 ? mutation?.StatusReason : null), from, to));
            }
        }

        foreach (var draft in events)
            await InsertEventAsync(connection, tx, tenantId, current.Id, draft, actor, utcNow, ct);

        if (changed || events.Count > 0)
        {
            await EnqueueAsync(connection, tx, tenantId, SubscriptionOutboxTypes.EntitlementsChanged, new
            {
                tenantId,
                status = current.Status.ToString(),
                previousStatus = previous.ToString(),
                syncModules = mutation?.SyncModules == true || current.Status != previous
            }, ct);
        }

        return new SubscriptionMutationResult(current, previous, changed, invoiceNumbers);
    }

    /// <summary>Makes the stored paid modules equal to <paramref name="next"/>. A module that is gone is closed, never deleted.</summary>
    private static async Task WriteAddOnsAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId, SubscriptionState before, SubscriptionState next,
        SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct)
    {
        foreach (var gone in before.AddOns.Where(b => next.AddOns.All(n => !SameCode(n.ModuleCode, b.ModuleCode))))
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE TenantSubscriptionAddOns
                SET Status = N'Ended', EndsOn = COALESCE(EndsOn, @Today), EndedByUserId = @UserId, UpdatedAtUtc = @Now
                WHERE TenantId = @TenantId AND ModuleCode = @ModuleCode AND Status = N'Active';
                """, new { TenantId = tenantId, gone.ModuleCode, Today = Db(before.Today(utcNow)), actor.UserId, Now = utcNow.UtcDateTime },
                transaction: tx, cancellationToken: ct));
        }

        foreach (var addOn in next.AddOns)
            await UpsertAddOnAsync(connection, tx, tenantId, addOn, next.CurrencyCode, actor, utcNow, ct);
    }

    private static bool SameCode(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static Task UpsertAddOnAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId, SubscriptionAddOn addOn, string currencyCode,
        SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            UPDATE TenantSubscriptionAddOns
            SET PriceMonthly = @PriceMonthly, PriceYearly = @PriceYearly, CurrencyCode = @CurrencyCode, EndsOn = @EndsOn, UpdatedAtUtc = @Now
            WHERE TenantId = @TenantId AND ModuleCode = @ModuleCode AND Status = N'Active';

            IF @@ROWCOUNT = 0
            INSERT INTO TenantSubscriptionAddOns (
                TenantId, ModuleCode, PriceMonthly, PriceYearly, CurrencyCode, StartsOn, EndsOn, Status, AddedByUserId, AddedByName)
            VALUES (@TenantId, @ModuleCode, @PriceMonthly, @PriceYearly, @CurrencyCode, @StartsOn, @EndsOn, N'Active', @UserId, @UserName);
            """, new
        {
            TenantId = tenantId,
            ModuleCode = addOn.ModuleCode.ToUpperInvariant(),
            addOn.PriceMonthly,
            addOn.PriceYearly,
            CurrencyCode = currencyCode,
            StartsOn = Db(addOn.StartsOn),
            EndsOn = Db(addOn.EndsOn),
            actor.UserId,
            UserName = Truncate(actor.Name, 200),
            Now = utcNow.UtcDateTime
        }, transaction: tx, cancellationToken: ct));

    /// <summary>The rule that moved the status, in the words of the activity log.</summary>
    private static string RuleReason(SubscriptionStatus from, SubscriptionStatus to, SubscriptionState current, string? commandReason)
    {
        if (!string.IsNullOrWhiteSpace(commandReason) && commandReason != "Lifecycle rule") return commandReason;
        return to switch
        {
            SubscriptionStatus.PastDue when from is SubscriptionStatus.Restricted or SubscriptionStatus.Suspended => "rule: grace extended",
            SubscriptionStatus.PastDue => "rule: invoice unpaid at its due date",
            SubscriptionStatus.Restricted => $"rule: grace {current.Rules.GraceDays} days elapsed",
            SubscriptionStatus.Suspended when current.IsManualHold => "manual hold",
            SubscriptionStatus.Suspended => $"rule: restricted {current.Rules.RestrictDays} days elapsed",
            SubscriptionStatus.Expired when current.TrialEndsOn is not null && current.PaidThrough is null => "rule: trial ended without payment",
            SubscriptionStatus.Expired => "rule: period ended without renewal",
            SubscriptionStatus.Active => "rule: nothing overdue",
            SubscriptionStatus.Cancelled => "cancel at period end",
            _ => "rule"
        };
    }

    private static async Task UpdateSubscriptionAsync(
        IDbConnection connection, IDbTransaction tx, SubscriptionState before, SubscriptionState next,
        DateTimeOffset utcNow, CancellationToken ct)
    {
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE TenantSubscriptions
            SET Status = @Status,
                StatusChangedAtUtc = CASE WHEN @StatusChanged = 1 THEN @Now ELSE StatusChangedAtUtc END,
                PlanVersionId = @PlanVersionId,
                PlanName = @PlanName,
                SubscriptionCode = @PlanCode,
                BillingCycle = @BillingCycle,
                CurrencyCode = @CurrencyCode,
                UnitPrice = @UnitPrice,
                UnitPriceYearly = @UnitPriceYearly,
                MinUnits = @MinUnits,
                LicensedUnits = @LicensedUnits,
                MaxGpsDevices = @LicensedUnits,
                MaxVehicles = @LicensedUnits,
                MonthlyAmount = @MonthlyAmount,
                CurrentPeriodStart = @CurrentPeriodStart,
                CurrentPeriodEnd = @CurrentPeriodEnd,
                PaidThrough = @PaidThrough,
                TrialEndsOn = @TrialEndsOn,
                GraceExtendedUntil = @GraceExtendedUntil,
                AutoRenew = @AutoRenew,
                CancelAtPeriodEnd = @CancelAtPeriodEnd,
                IsManualHold = @IsManualHold,
                ManualHoldFrom = @ManualHoldFrom,
                ManualHoldReason = @ManualHoldReason,
                IngestDaysOverride = @IngestDaysOverride,
                PendingPlanVersionId = @PendingPlanVersionId,
                PendingBillingCycle = @PendingBillingCycle,
                PendingUnits = @PendingUnits,
                TerminationRequestedByUserId = @TerminationRequestedByUserId,
                TerminationRequestedAtUtc = @TerminationRequestedAtUtc,
                TerminationReason = @TerminationReason,
                -- columns the older readers still look at
                SubscriptionStartDate = @CurrentPeriodStart,
                SubscriptionEndDate = @CurrentPeriodEnd,
                NextBillingDate = DATEADD(day, 1, @CurrentPeriodEnd),
                PaidThroughUtc = @PaidThrough,
                TrialEndDate = @TrialEndsOn,
                FeaturesLocked = 0,
                UpdatedAt = @Now
            WHERE Id = @Id AND TenantId = @TenantId AND RowVersion = @RowVersion;
            """, new
        {
            next.Id,
            next.TenantId,
            before.RowVersion,
            Status = next.Status.ToString(),
            StatusChanged = next.Status != before.Status,
            Now = utcNow.UtcDateTime,
            next.PlanVersionId,
            next.PlanName,
            next.PlanCode,
            BillingCycle = next.Cycle.ToString(),
            next.CurrencyCode,
            next.UnitPrice,
            next.UnitPriceYearly,
            next.MinUnits,
            next.LicensedUnits,
            MonthlyAmount = next.MonthlyRecurring,
            CurrentPeriodStart = Db(next.CurrentPeriodStart),
            CurrentPeriodEnd = Db(next.CurrentPeriodEnd),
            PaidThrough = Db(next.PaidThrough),
            TrialEndsOn = Db(next.TrialEndsOn),
            GraceExtendedUntil = Db(next.GraceExtendedUntil),
            next.AutoRenew,
            next.CancelAtPeriodEnd,
            next.IsManualHold,
            ManualHoldFrom = Db(next.ManualHoldFrom),
            next.ManualHoldReason,
            next.IngestDaysOverride,
            next.PendingPlanVersionId,
            PendingBillingCycle = next.PendingCycle?.ToString(),
            next.PendingUnits,
            next.TerminationRequestedByUserId,
            next.TerminationRequestedAtUtc,
            next.TerminationReason
        }, transaction: tx, cancellationToken: ct));

        if (rows == 0)
            throw new ConflictException("This subscription was changed by someone else. Reload it and try again.");
    }

    // ── Events and outbox ───────────────────────────────────────────────────────────────────

    private static async Task<bool> InsertEventAsync(
        IDbConnection connection, IDbTransaction? tx, int tenantId, int? subscriptionId,
        SubscriptionEventDraft draft, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct)
    {
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO SubscriptionEvents (
                TenantId, SubscriptionId, EventType, Category, FromStatus, ToStatus, ActorType, ActorUserId, ActorName,
                Summary, Reason, DataJson, IpAddress, DedupeKey, OccurredAtUtc)
            SELECT @TenantId, @SubscriptionId, @EventType, @Category, @FromStatus, @ToStatus, @ActorType, @ActorUserId, @ActorName,
                   @Summary, @Reason, @DataJson, @IpAddress, @DedupeKey, @Now
            WHERE @DedupeKey IS NULL
               OR NOT EXISTS (SELECT 1 FROM SubscriptionEvents e WHERE e.TenantId = @TenantId AND e.DedupeKey = @DedupeKey);
            """, new
        {
            TenantId = tenantId,
            SubscriptionId = subscriptionId,
            draft.EventType,
            draft.Category,
            FromStatus = draft.From?.ToString(),
            ToStatus = draft.To?.ToString(),
            ActorType = actor.Type,
            ActorUserId = actor.UserId,
            ActorName = Truncate(actor.Name, 200),
            Summary = Truncate(draft.Summary, 500),
            Reason = Truncate(draft.Reason, 500),
            DataJson = draft.Data is null ? null : JsonSerializer.Serialize(draft.Data, Json),
            IpAddress = Truncate(actor.IpAddress, 64),
            draft.DedupeKey,
            Now = utcNow.UtcDateTime
        }, transaction: tx, cancellationToken: ct));
        return rows > 0;
    }

    private static Task EnqueueAsync(
        IDbConnection connection, IDbTransaction? tx, int tenantId, string type, object payload, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO SubscriptionOutbox (Type, TenantId, Payload) VALUES (@Type, @TenantId, @Payload);
            """, new { Type = type, TenantId = tenantId, Payload = JsonSerializer.Serialize(payload, Json) },
            transaction: tx, cancellationToken: ct));

    private static string? Truncate(string? value, int max)
        => value is null || value.Length <= max ? value : value[..max];
}

/// <summary>Types of the messages on the subscription outbox.</summary>
public static class SubscriptionOutboxTypes
{
    /// <summary>Something about a tenant's entitlement changed: caches drop it, live clients reload.</summary>
    public const string EntitlementsChanged = "EntitlementsChanged";

    /// <summary>A device licence changed: the device's disabled flag in Traccar must follow.</summary>
    public const string DeviceLicenceChanged = "DeviceLicenceChanged";
}
