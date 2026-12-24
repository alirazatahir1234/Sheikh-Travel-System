using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class SubscriptionRepository
{
    public const string LazyModuleReason = "Kept from before subscriptions were managed";
    public const string ProvisionedModuleReason = "Chosen when the company was created";

    public async Task<SubscriptionState> InitialiseAsync(
        int tenantId, SubscriptionSetup setup, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();

        await InitialiseOnConnectionAsync(connection, tx, tenantId, setup, actor, utcNow, ct);
        tx.Commit();

        return await LoadStateAsync(connection, null, tenantId, false, utcNow, ct)
               ?? throw new NotFoundException("Subscription", tenantId);
    }

    /// <summary>
    /// Core subscription setup on an open connection and transaction. Used by both InitialiseAsync
    /// (Lazy path, its own transaction) and the provisioning service (shared transaction with the
    /// company, admin, legacy row, etc.).
    /// </summary>
    internal async Task InitialiseOnConnectionAsync(
        System.Data.IDbConnection connection, System.Data.IDbTransaction tx,
        int tenantId, SubscriptionSetup setup, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct)
    {
        var tenant = await connection.QuerySingleOrDefaultAsync<TenantSetupRow>(new CommandDefinition("""
            SELECT t.Id, t.SubscriptionPlan AS TenantPlan, b.TimeZone, b.CurrencyCode AS BrandCurrency, b.Country,
                   s.Id AS SubscriptionId, s.PlanVersionId, s.Status AS LegacyStatus, s.SubscriptionCode, s.PlanName,
                   s.TrialEndDate
            FROM Tenants t WITH (UPDLOCK, ROWLOCK)
            LEFT JOIN TenantBranding b ON b.TenantId = t.Id
            LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
            WHERE t.Id = @TenantId
            """, new { TenantId = tenantId }, transaction: tx, cancellationToken: ct))
            ?? throw new NotFoundException("Company", tenantId);

        if (tenant.PlanVersionId is not null)
            return; // Someone else initialised it in the meantime.

        // A plan that was chosen is used as it is, or refused below when it has no published version.
        var planCode = !string.IsNullOrWhiteSpace(setup.PlanCode)
            ? SubscriptionPlanCatalog.CodeOrAsGiven(setup.PlanCode)
            : SubscriptionPlanCatalog.ToSubscriptionCode(tenant.SubscriptionCode ?? tenant.PlanName ?? tenant.TenantPlan);
        var preferredCurrency = SubscriptionPlanPricing.ResolveBillingCurrency(tenant.Country, tenant.BrandCurrency);
        var version = await LoadPublishedVersionAsync(connection, tx, planCode, preferredCurrency, ct)
                      ?? await LoadPublishedVersionAsync(connection, tx, planCode, null, ct)
                      ?? throw new SubscriptionRuleException($"No published plan version exists for {planCode}.");

        // The cycle asked for, else the first the plan offers (Yearly first: SG-47 default). Said in the event below.
        var cycle = version.Offers(setup.Cycle)
            ? setup.Cycle
            : new[] { BillingCycle.Yearly, BillingCycle.Monthly, BillingCycle.Quarterly }.FirstOrDefault(version.Offers, BillingCycle.Monthly);
        var cycleNote = cycle == setup.Cycle ? string.Empty : $"; {setup.Cycle} is not offered by this plan, so {cycle}";
        var timeZoneId = SubscriptionClock.Normalize(tenant.TimeZone);
        var today = SubscriptionClock.Today(utcNow, timeZoneId);
        var start = SheikhTravelSystem.Application.Features.Subscriptions.Rules.ProvisionedStart.Resolve(
            setup.StartDate, today, cycle, version.Rules.InvoiceLeadDays, version.Rules.TrialDays);
        var usage = await LoadUsageAsync(connection, tx, tenantId, ct);
        var units = Math.Max(
            Math.Max(SubscriptionPricing.BillableUnits(version.MinUnits, usage.GpsDevices), usage.Vehicles),
            setup.Units ?? 0);

        var wasTrial = string.Equals(tenant.LegacyStatus, "Trial", StringComparison.OrdinalIgnoreCase);
        var status = setup.Mode switch
        {
            SubscriptionSetupMode.Pending => SubscriptionStatus.Pending,
            SubscriptionSetupMode.Provisioned when version.Rules.TrialDays > 0 => SubscriptionStatus.Trial,
            SubscriptionSetupMode.Lazy when wasTrial && version.Rules.TrialDays > 0 => SubscriptionStatus.Trial,
            _ => SubscriptionStatus.Active
        };
        DateOnly? trialEndsOn = status == SubscriptionStatus.Trial
            ? tenant.TrialEndDate is { } legacyEnd && Date(legacyEnd) >= today ? Date(legacyEnd) : start.AddDays(version.Rules.TrialDays)
            : null;
        var periodEnd = BillingCycleText.PeriodEnd(start, cycle);
        var recurring = version.PeriodAmount(units, cycle);

        var values = new
        {
            TenantId = tenantId,
            version.PlanName,
            version.PlanCode,
            Status = status.ToString(),
            BillingCycle = cycle.ToString(),
            version.CurrencyCode,
            MonthlyAmount = SubscriptionPricing.MonthlyEquivalent(recurring, cycle, version.CurrencyCode),
            PeriodStart = Db(start),
            PeriodEnd = Db(periodEnd),
            PlanVersionId = version.Id,
            UnitPrice = version.UnitPriceMonthly,
            UnitPriceYearly = version.PriceYearly,
            version.MinUnits,
            Units = units,
            TrialEndsOn = Db(trialEndsOn),
            TimeZoneId = timeZoneId,
            Now = utcNow.UtcDateTime
        };

        if (tenant.SubscriptionId is null)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO TenantSubscriptions (
                    TenantId, PlanName, SubscriptionCode, Status, BillingCycle, CurrencyCode, MonthlyAmount, AutoRenew,
                    SubscriptionStartDate, SubscriptionEndDate, PlanVersionId, UnitPrice, UnitPriceYearly, MinUnits, LicensedUnits,
                    MaxGpsDevices, MaxVehicles, CurrentPeriodStart, CurrentPeriodEnd, TrialEndsOn, TrialEndDate,
                    TimeZoneId, StatusChangedAtUtc)
                VALUES (
                    @TenantId, @PlanName, @PlanCode, @Status, @BillingCycle, @CurrencyCode, @MonthlyAmount, 1,
                    @PeriodStart, @PeriodEnd, @PlanVersionId, @UnitPrice, @UnitPriceYearly, @MinUnits, @Units,
                    @Units, @Units, @PeriodStart, @PeriodEnd, @TrialEndsOn, @TrialEndsOn,
                    @TimeZoneId, @Now);
                """, values, transaction: tx, cancellationToken: ct));
        }
        else
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE TenantSubscriptions
                SET PlanName = @PlanName, SubscriptionCode = @PlanCode, Status = @Status, BillingCycle = @BillingCycle,
                    CurrencyCode = @CurrencyCode, MonthlyAmount = @MonthlyAmount, AutoRenew = 1,
                    SubscriptionStartDate = @PeriodStart, SubscriptionEndDate = @PeriodEnd,
                    PlanVersionId = @PlanVersionId, UnitPrice = @UnitPrice, UnitPriceYearly = @UnitPriceYearly, MinUnits = @MinUnits, LicensedUnits = @Units,
                    MaxGpsDevices = @Units, MaxVehicles = @Units,
                    CurrentPeriodStart = @PeriodStart, CurrentPeriodEnd = @PeriodEnd,
                    TrialEndsOn = @TrialEndsOn, TrialEndDate = @TrialEndsOn, PaidThrough = NULL,
                    TimeZoneId = @TimeZoneId, StatusChangedAtUtc = @Now, FeaturesLocked = 0, UpdatedAt = @Now
                WHERE TenantId = @TenantId AND PlanVersionId IS NULL;
                """, values, transaction: tx, cancellationToken: ct));
        }

        await WriteModuleChoiceAsync(connection, tx, tenantId, version, setup, start, actor, utcNow, ct);

        var state = await LoadStateAsync(connection, tx, tenantId, false, utcNow, ct)
                    ?? throw new NotFoundException("Subscription", tenantId);
        if (state.AddOns.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE TenantSubscriptions SET MonthlyAmount = @Amount WHERE TenantId = @TenantId",
                new { Amount = state.MonthlyRecurring, TenantId = tenantId }, transaction: tx, cancellationToken: ct));
        }

        var created = new SubscriptionEventDraft("Created", SubscriptionEventDraft.CategoryStatus,
            $"Subscription created on {version.PlanName} v{version.Version} ({version.TermsText(units, cycle)}{cycleNote}) as {status.Display()}",
            setup.Mode == SubscriptionSetupMode.Lazy ? "Company had no managed subscription" : "Company provisioned",
            To: status,
            Data: new { plan = version.PlanCode, planVersion = version.Version, units, cycle = cycle.ToString(), recurring = state.RecurringAmount, version.CurrencyCode });
        await InsertEventAsync(connection, tx, tenantId, state.Id, created, actor, utcNow, ct);

        // A new paying company gets the invoice for its first period straight away.
        if (setup.Mode == SubscriptionSetupMode.Provisioned && status == SubscriptionStatus.Active && state.RecurringAmount > 0)
        {
            var draft = SubscriptionDecisions.RenewalInvoice(state, start, periodEnd, today);
            var inserted = await InsertInvoiceAsync(connection, tx, tenantId, draft, actor, utcNow, ct);
            if (inserted is not null)
                await InsertEventAsync(connection, tx, tenantId, state.Id, InvoiceIssuedEvent(draft, inserted.Value.Number), actor, utcNow, ct);
        }

        await EnqueueAsync(connection, tx, tenantId, SubscriptionOutboxTypes.EntitlementsChanged,
            new { tenantId, status = status.ToString(), previousStatus = status.ToString(), syncModules = true }, ct);
    }

    private sealed class TenantSetupRow
    {
        public int Id { get; set; }
        public string? TenantPlan { get; set; }
        public string? TimeZone { get; set; }
        public string? BrandCurrency { get; set; }
        public string? Country { get; set; }
        public int? SubscriptionId { get; set; }
        public int? PlanVersionId { get; set; }
        public string? LegacyStatus { get; set; }
        public string? SubscriptionCode { get; set; }
        public string? PlanName { get; set; }
        public DateTime? TrialEndDate { get; set; }
    }

    /// <summary>
    /// Records where the company's modules differ from its plan: a module the plan sells for its own
    /// price becomes a paid module, any other module outside the plan an "add" override, and a plan
    /// module the company was given without a "remove" override.
    /// </summary>
    private static async Task WriteModuleChoiceAsync(
        System.Data.IDbConnection connection, System.Data.IDbTransaction tx, int tenantId, PlanVersionInfo version,
        SubscriptionSetup setup, DateOnly today, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct)
    {
        IReadOnlyList<string>? chosen = setup.ModuleCodes;
        var reason = setup.ModuleReason
                     ?? (setup.Mode == SubscriptionSetupMode.Lazy ? LazyModuleReason : ProvisionedModuleReason);

        if (chosen is null && setup.Mode == SubscriptionSetupMode.Lazy)
        {
            chosen = (await connection.QueryAsync<string>(new CommandDefinition("""
                SELECT m.ModuleCode
                FROM TenantModules tm
                INNER JOIN Modules m ON m.Id = tm.ModuleId
                WHERE tm.TenantId = @TenantId
                """, new { TenantId = tenantId }, transaction: tx, cancellationToken: ct))).ToList();
            if (chosen.Count == 0) chosen = null; // nothing recorded: the company simply gets its plan
        }

        if (chosen is null) return;

        var enableable = SubscriptionLabels.AssignableModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var plan = version.Modules.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var have = TenantModuleCatalog.WithProductRules(chosen.Where(enableable.Contains));

        async Task AddAsync(string kind, string code)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (
                    SELECT 1 FROM SubscriptionOverrides
                    WHERE TenantId = @TenantId AND [Key] = @Key AND Kind IN (N'AddModule', N'RemoveModule')
                      AND Status IN (N'Active', N'Pending'))
                INSERT INTO SubscriptionOverrides (
                    TenantId, Kind, [Key], StartsOn, Status, Reason, RequestedByUserId, RequestedByName,
                    ApprovedByUserId, ApprovedByName, ApprovedAtUtc)
                VALUES (@TenantId, @Kind, @Key, @StartsOn, N'Active', @Reason, @UserId, @UserName, @UserId, @UserName, SYSUTCDATETIME());
                """, new
            {
                TenantId = tenantId,
                Kind = kind,
                Key = code.ToUpperInvariant(),
                StartsOn = Db(today),
                Reason = reason,
                actor.UserId,
                UserName = Truncate(actor.Name, 200)
            }, transaction: tx, cancellationToken: ct));
        }

        foreach (var code in have.Except(plan, StringComparer.OrdinalIgnoreCase).OrderBy(c => c))
        {
            if (TenantModuleCatalog.IsCore(code)) continue;

            // Only a company being created buys modules here. One found without a managed subscription
            // keeps what it has as it is: nobody agreed to a price for it.
            if (setup.Mode != SubscriptionSetupMode.Lazy && version.AddOnPrice(code) is { } price)
                await UpsertAddOnAsync(connection, tx, tenantId,
                    new SubscriptionAddOn(code.ToUpperInvariant(), price.PriceMonthly, price.PriceYearly, today),
                    version.CurrencyCode, actor, utcNow, ct);
            else
                await AddAsync(OverrideRecord.KindAddModule, code);
        }

        foreach (var code in plan.Where(enableable.Contains).Except(have, StringComparer.OrdinalIgnoreCase).OrderBy(c => c))
        {
            if (TenantModuleCatalog.IsCore(code)) continue;
            await AddAsync(OverrideRecord.KindRemoveModule, code);
        }
    }
}
