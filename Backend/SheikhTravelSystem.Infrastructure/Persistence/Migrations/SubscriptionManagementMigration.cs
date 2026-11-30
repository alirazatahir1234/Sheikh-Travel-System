using System.Data;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Subscription Management redesign: plan versions, one stored status per subscription,
/// overrides, an append-only event log, device licences, and the one-off move of existing
/// companies into that model.
/// <para>
/// Safe to run again after a failure: schema steps are guarded, and a company is mapped only
/// while its subscription has no plan version yet (each company in its own transaction).
/// </para>
/// <para>
/// What the data step does per company: places it on a plan version, evaluates its status from
/// its invoices and dates (the old label is not copied), keeps what it is billed today as the
/// unit price, gives every invoice the new number with the old one kept, turns modules outside
/// the plan into overrides that end on 31 Dec 2026, and records old vs new in
/// <c>SubscriptionMigrationReview</c>.
/// </para>
/// </summary>
public static partial class SubscriptionManagementMigration
{
    public const string MigratedOverrideReason = "Migrated — review by 31 Dec 2026";
    public const string MigratedModuleOffReason = "Migrated — module was switched off for this company";
    public const string MigratedLimitReason = "Migrated — custom limit kept";
    public static readonly DateOnly MigratedOverrideExpiry = new(2026, 12, 31);

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open) connection.Open();

        await CreateSchemaAsync(connection, cancellationToken);
        await SeedPlanVersionsAsync(connection, cancellationToken);
        await SeedPermissionsAsync(connection, cancellationToken);
        await SeedMenusAsync(connection, cancellationToken);
        var migrated = await MigrateTenantsAsync(connection, logger, DateTimeOffset.UtcNow, cancellationToken);
        await MoveLifecycleRowsToEventsAsync(connection, cancellationToken);
        var licences = await BackfillDeviceLicencesAsync(connection, cancellationToken);

        logger.LogInformation(
            "SubscriptionManagementMigration applied ({Tenants} companies mapped, {Licences} device licences created).",
            migrated, licences);
    }

    // ── Plan versions ───────────────────────────────────────────────────────────────────────

    private static async Task SeedPlanVersionsAsync(IDbConnection connection, CancellationToken ct)
    {
        foreach (var seed in SubscriptionPlanVersionSeed.All)
        {
            var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM SubscriptionPlanVersions WHERE PlanCode = @PlanCode AND Version = @Version",
                new { seed.PlanCode, seed.Version }, cancellationToken: ct));
            if (exists > 0) continue;

            using var tx = connection.BeginTransaction();
            var isLive = seed.Status != SubscriptionPlanVersionSeed.StatusDraft;
            var versionId = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                INSERT INTO SubscriptionPlanVersions (
                    PlanCode, Version, Status, PricingModel, CurrencyCode, UnitPriceMonthly,
                    QuarterlyDiscountPct, YearlyDiscountPct, OfferMonthly, OfferQuarterly, OfferYearly, MinUnits,
                    TrialDays, InvoiceLeadDays, PaymentTermsDays, GraceDays, RestrictDays, SuspendedIngestDays,
                    RetentionDays, ReminderDays, ChangeNotes, PublishedAtUtc)
                VALUES (
                    @PlanCode, @Version, @Status, @PricingModel, @CurrencyCode, @UnitPriceMonthly,
                    @QuarterlyDiscountPct, @YearlyDiscountPct, 1, @OfferQuarterly, 1, @MinUnits,
                    @TrialDays, @InvoiceLeadDays, @PaymentTermsDays, @GraceDays, @RestrictDays, @SuspendedIngestDays,
                    @RetentionDays, @ReminderDays, @ChangeNotes, CASE WHEN @IsLive = 1 THEN SYSUTCDATETIME() END);
                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """, new
            {
                seed.PlanCode,
                seed.Version,
                seed.Status,
                PricingModel = SubscriptionPlanVersionSeed.PricingPerUnit,
                seed.CurrencyCode,
                seed.UnitPriceMonthly,
                seed.QuarterlyDiscountPct,
                seed.YearlyDiscountPct,
                seed.OfferQuarterly,
                seed.MinUnits,
                seed.Rules.TrialDays,
                seed.Rules.InvoiceLeadDays,
                seed.Rules.PaymentTermsDays,
                seed.Rules.GraceDays,
                seed.Rules.RestrictDays,
                seed.Rules.SuspendedIngestDays,
                seed.Rules.RetentionDays,
                ReminderDays = LifecycleRules.FormatReminderDays(seed.Rules.ReminderDays),
                seed.ChangeNotes,
                IsLive = isLive
            }, transaction: tx, cancellationToken: ct));

            var modules = seed.Modules.Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(code => new { PlanVersionId = versionId, ModuleCode = code, IsAddOn = false })
                .Concat(seed.AddOnModules
                    .Where(code => !seed.Modules.Contains(code, StringComparer.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(code => new { PlanVersionId = versionId, ModuleCode = code, IsAddOn = true }));
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO SubscriptionPlanVersionModules (PlanVersionId, ModuleCode, IsAddOn)
                VALUES (@PlanVersionId, @ModuleCode, @IsAddOn)
                """, modules, transaction: tx, cancellationToken: ct));

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO SubscriptionPlanVersionLimits (PlanVersionId, LimitKey, LimitValue, IsHard, Note)
                VALUES (@PlanVersionId, @Key, @Value, @IsHard, @Note)
                """,
                seed.Limits.Select(l => new { PlanVersionId = versionId, l.Key, l.Value, l.IsHard, l.Note }),
                transaction: tx, cancellationToken: ct));

            tx.Commit();
        }
    }

    // ── Permissions and platform roles ──────────────────────────────────────────────────────

    /// <summary>
    /// The platform menu: "Plans" becomes "Subscriptions" and "Plan catalog" is added beside it.
    /// Both are shown by the View permission. Safe to run again: it matches on the route.
    /// </summary>
    private static async Task SeedMenusAsync(IDbConnection connection, CancellationToken ct)
    {
        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM sys.tables WHERE name = N'PlatformMenus'", cancellationToken: ct)) == 0)
            return;

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE PlatformMenus
            SET Name = N'Subscriptions', Route = N'/platform/subscriptions', PermissionCode = @View
            WHERE Route = N'/platform/subscription-management';

            INSERT INTO PlatformMenus (ModuleId, ParentId, Name, Route, Icon, PermissionCode, SortOrder, IsActive)
            SELECT pm.ModuleId, pm.ParentId, N'Plan catalog', N'/platform/plans', N'sell', @View, pm.SortOrder, 1
            FROM PlatformMenus pm
            WHERE pm.Route = N'/platform/subscriptions'
              AND NOT EXISTS (SELECT 1 FROM PlatformMenus x WHERE x.Route = N'/platform/plans');

            -- Columns a later menu migration added: the label follows the name, the new row sits in the same category.
            IF COL_LENGTH('PlatformMenus', 'DisplayName') IS NOT NULL
                EXEC(N'UPDATE PlatformMenus SET DisplayName = Name
                       WHERE Route IN (N''/platform/subscriptions'', N''/platform/plans'')');
            IF COL_LENGTH('PlatformMenus', 'Category') IS NOT NULL
                EXEC(N'UPDATE p SET p.Category = s.Category
                       FROM PlatformMenus p
                       INNER JOIN PlatformMenus s ON s.Route = N''/platform/subscriptions''
                       WHERE p.Route = N''/platform/plans'' AND p.Category IS NULL');
            """, new { View = SubscriptionPermissions.View }, cancellationToken: ct));
    }

    private static async Task SeedPermissionsAsync(IDbConnection connection, CancellationToken ct)
    {
        foreach (var (code, description) in SubscriptionPermissions.Catalog)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Permissions')
                AND NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
                INSERT INTO Permissions (ModuleName, PermissionCode, Description)
                VALUES (@Module, @Code, @Desc);
                """,
                new { Module = code.StartsWith("Tenant.", StringComparison.Ordinal) ? "Billing" : "Platform", Code = code, Desc = description },
                cancellationToken: ct));
        }

        await EnsurePlatformRoleAsync(connection, SubscriptionPermissions.RolePlatformFinance, "Platform Finance",
            "Records payments, extends access up to 7 days and changes plans for all companies", 8, ct);
        await EnsurePlatformRoleAsync(connection, SubscriptionPermissions.RolePlatformSupport, "Platform Support",
            "Views subscriptions and manages GPS device licences for all companies", 9, ct);

        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, PlatformTenant.Id, PlatformRoles.SuperAdmin,
            SubscriptionPermissions.Catalog.Select(p => p.Code), ct);
        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, PlatformTenant.Id, SubscriptionPermissions.RolePlatformFinance,
            SubscriptionPermissions.PlatformFinance, ct);
        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, PlatformTenant.Id, SubscriptionPermissions.RolePlatformSupport,
            SubscriptionPermissions.PlatformSupport, ct);

        // Every company's own owner and administrator can see and manage its billing.
        foreach (var roleCode in new[] { "OWNER", PlatformRoles.TenantAdmin })
        {
            await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
                connection, roleCode, SubscriptionPermissions.TenantOwner, ct);
        }

        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "ACCOUNTANT", [SubscriptionPermissions.TenantBillingView], ct);
    }

    private static Task EnsurePlatformRoleAsync(
        IDbConnection connection, string code, string name, string description, int sortOrder, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM Roles WHERE TenantId = @TenantId AND Code = @Code)
            INSERT INTO Roles (
                TenantId, Name, Code, IsSystem, IsActive, CreatedAt,
                DisplayName, Description, Category, SortOrder, Visible, RoleType, ScopeLevel)
            VALUES (
                @TenantId, @Name, @Code, 1, 1, SYSUTCDATETIME(),
                @Name, @Description, N'Platform', @SortOrder, 1, N'System', N'Company');
            """,
            new { TenantId = PlatformTenant.Id, Code = code, Name = name, Description = description, SortOrder = sortOrder },
            cancellationToken: ct));

    // ── Existing companies ──────────────────────────────────────────────────────────────────

    private sealed class LegacyTenantRow
    {
        public int TenantId { get; set; }
        public string? TenantName { get; set; }
        public bool TenantIsActive { get; set; }
        public string? TenantPlan { get; set; }
        public string? EnabledModulesJson { get; set; }
        public int? SubscriptionId { get; set; }
        public string? PlanName { get; set; }
        public string? SubscriptionCode { get; set; }
        public string? Status { get; set; }
        public string? BillingCycle { get; set; }
        public bool? AutoRenew { get; set; }
        public DateTime? SubscriptionStartDate { get; set; }
        public DateTime? SubscriptionEndDate { get; set; }
        public DateTime? TrialEndDate { get; set; }
        public DateTime? PaidThroughUtc { get; set; }
        public decimal? MonthlyAmount { get; set; }
        public string? CurrencyCode { get; set; }
        public int? MaxUsers { get; set; }
        public int? MaxDrivers { get; set; }
        public int? MaxBranches { get; set; }
        public string? TimeZone { get; set; }
        public string? BrandCurrency { get; set; }
        public string? Country { get; set; }
        public bool DeactivatedByBilling { get; set; }
        public int ActiveDevices { get; set; }
        public int ActiveVehicles { get; set; }
    }

    private sealed class LegacyInvoiceRow
    {
        public int Id { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string? Status { get; set; }
        public DateTime IssuedDate { get; set; }
        public DateTime? DueDate { get; set; }
        public DateTime? PaidDate { get; set; }
        public DateTime? BillingPeriodStart { get; set; }
        public DateTime? BillingPeriodEnd { get; set; }
        public string? LegacyNumber { get; set; }
    }

    private static async Task<int> MigrateTenantsAsync(
        IDbConnection connection, ILogger logger, DateTimeOffset utcNow, CancellationToken ct)
    {
        var tenants = (await connection.QueryAsync<LegacyTenantRow>(new CommandDefinition("""
            SELECT
                t.Id AS TenantId,
                t.Name AS TenantName,
                CAST(COALESCE(t.IsActive, 0) AS BIT) AS TenantIsActive,
                t.SubscriptionPlan AS TenantPlan,
                t.EnabledModulesJson,
                s.Id AS SubscriptionId,
                s.PlanName,
                s.SubscriptionCode,
                s.Status,
                s.BillingCycle,
                s.AutoRenew,
                s.SubscriptionStartDate,
                s.SubscriptionEndDate,
                s.TrialEndDate,
                s.PaidThroughUtc,
                s.MonthlyAmount,
                s.CurrencyCode,
                s.MaxUsers,
                s.MaxDrivers,
                s.MaxBranches,
                b.TimeZone,
                b.CurrencyCode AS BrandCurrency,
                b.Country,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM TenantBillingHistory h
                    WHERE h.TenantId = t.Id AND h.Status = N'SubscriptionExpired') THEN 1 ELSE 0 END AS BIT) AS DeactivatedByBilling,
                (SELECT COUNT(*) FROM GpsDevices g WHERE g.TenantId = t.Id AND g.IsDeleted = 0) AS ActiveDevices,
                (SELECT COUNT(*) FROM Vehicles v WHERE v.TenantId = t.Id AND v.IsDeleted = 0) AS ActiveVehicles
            FROM Tenants t
            LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
            LEFT JOIN TenantBranding b ON b.TenantId = t.Id
            WHERE s.Id IS NULL OR s.PlanVersionId IS NULL
            ORDER BY t.Id
            """, cancellationToken: ct))).ToList();

        var versionIds = (await connection.QueryAsync<(int Id, string PlanCode, int Version)>(new CommandDefinition(
            "SELECT Id, PlanCode, Version FROM SubscriptionPlanVersions", cancellationToken: ct)))
            .ToDictionary(v => (v.PlanCode, v.Version), v => v.Id);

        var migrated = 0;
        foreach (var tenant in tenants)
        {
            using var tx = connection.BeginTransaction();
            try
            {
                await MigrateTenantAsync(connection, tx, tenant, versionIds, utcNow, ct);
                tx.Commit();
                migrated++;
            }
            catch (Exception ex)
            {
                tx.Rollback();
                logger.LogError(ex, "Subscription migration failed for tenant {TenantId}", tenant.TenantId);
                throw;
            }
        }

        return migrated;
    }

    private static async Task MigrateTenantAsync(
        IDbConnection connection, IDbTransaction tx, LegacyTenantRow tenant,
        Dictionary<(string PlanCode, int Version), int> versionIds, DateTimeOffset utcNow, CancellationToken ct)
    {
        var timeZoneId = SubscriptionClock.Normalize(tenant.TimeZone);
        var today = SubscriptionClock.Today(utcNow, timeZoneId);
        var currency = string.IsNullOrWhiteSpace(tenant.CurrencyCode)
            ? SubscriptionPlanPricing.ResolveBillingCurrency(tenant.Country, tenant.BrandCurrency)
            : tenant.CurrencyCode.Trim().ToUpperInvariant();

        var seed = SubscriptionPlanVersionSeed.ForMigration(
            tenant.SubscriptionCode ?? tenant.PlanName ?? tenant.TenantPlan, currency);
        var versionId = versionIds[(seed.PlanCode, seed.Version)];
        var planDisplayName = SubscriptionPlanCatalog.Resolve(seed.PlanCode).DisplayName;

        var invoices = (await connection.QueryAsync<LegacyInvoiceRow>(new CommandDefinition("""
            SELECT Id, InvoiceNumber, Amount, Status, IssuedDate, DueDate, PaidDate,
                   BillingPeriodStart, BillingPeriodEnd, LegacyNumber
            FROM TenantInvoices
            WHERE TenantId = @TenantId
            ORDER BY IssuedDate, Id
            """, new { tenant.TenantId }, transaction: tx, cancellationToken: ct))).ToList();

        var mapped = LegacySubscriptionMapper.Map(
            new LegacySubscription(
                tenant.TenantId,
                // A company without a subscription row was treated as Active by the old code.
                tenant.SubscriptionId is null ? "Active" : tenant.Status,
                tenant.BillingCycle,
                tenant.AutoRenew ?? true,
                tenant.SubscriptionStartDate,
                tenant.SubscriptionEndDate,
                tenant.TrialEndDate,
                tenant.PaidThroughUtc,
                tenant.MonthlyAmount),
            invoices.Select(i => new LegacyInvoice(
                i.Id, i.InvoiceNumber, i.Amount, i.Status, i.IssuedDate, i.DueDate, i.PaidDate,
                i.BillingPeriodStart, i.BillingPeriodEnd)).ToList(),
            seed.Rules,
            today);

        var units = Math.Max(
            SubscriptionPricing.BillableUnits(seed.MinUnits, tenant.ActiveDevices),
            tenant.ActiveVehicles);
        var discount = SubscriptionPricing.DiscountPercent(mapped.Cycle, seed.QuarterlyDiscountPct, seed.YearlyDiscountPct);
        var unitPrice = mapped.RecurringPeriodAmount is > 0
            ? SubscriptionPricing.UnitPriceFromPeriodAmount(mapped.RecurringPeriodAmount.Value, units, mapped.Cycle, discount)
            : seed.UnitPriceMonthly;
        var recurring = SubscriptionPricing.PeriodAmount(unitPrice, units, mapped.Cycle, discount, currency);
        var monthlyEquivalent = SubscriptionPricing.MonthlyEquivalent(recurring, mapped.Cycle, currency);
        var statusChangedAtUtc = mapped.StatusChangedOn.ToDateTime(TimeOnly.MinValue);

        var subscriptionValues = new
        {
            tenant.TenantId,
            PlanVersionId = versionId,
            PlanName = planDisplayName,
            SubscriptionCode = seed.PlanCode,
            Status = mapped.Status.ToString(),
            BillingCycle = mapped.Cycle.ToString(),
            CurrencyCode = currency,
            UnitPrice = unitPrice,
            seed.MinUnits,
            LicensedUnits = units,
            MonthlyAmount = monthlyEquivalent,
            CurrentPeriodStart = mapped.CurrentPeriodStart.ToDateTime(TimeOnly.MinValue),
            CurrentPeriodEnd = mapped.CurrentPeriodEnd.ToDateTime(TimeOnly.MinValue),
            PaidThrough = mapped.PaidThrough?.ToDateTime(TimeOnly.MinValue),
            TrialEndsOn = mapped.TrialEndsOn?.ToDateTime(TimeOnly.MinValue),
            mapped.AutoRenew,
            mapped.CancelAtPeriodEnd,
            mapped.IsManualHold,
            ManualHoldReason = mapped.IsManualHold ? "Suspended before the redesign" : null,
            TimeZoneId = timeZoneId,
            StatusChangedAtUtc = statusChangedAtUtc
        };

        if (tenant.SubscriptionId is null)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO TenantSubscriptions (
                    TenantId, PlanName, SubscriptionCode, Status, BillingCycle, CurrencyCode, MonthlyAmount, AutoRenew,
                    SubscriptionStartDate, SubscriptionEndDate, PlanVersionId, UnitPrice, MinUnits, LicensedUnits,
                    MaxGpsDevices, MaxVehicles, CurrentPeriodStart, CurrentPeriodEnd, PaidThrough, TrialEndsOn,
                    CancelAtPeriodEnd, IsManualHold, ManualHoldReason, TimeZoneId, StatusChangedAtUtc)
                VALUES (
                    @TenantId, @PlanName, @SubscriptionCode, @Status, @BillingCycle, @CurrencyCode, @MonthlyAmount, @AutoRenew,
                    @CurrentPeriodStart, @CurrentPeriodEnd, @PlanVersionId, @UnitPrice, @MinUnits, @LicensedUnits,
                    @LicensedUnits, @LicensedUnits, @CurrentPeriodStart, @CurrentPeriodEnd, @PaidThrough, @TrialEndsOn,
                    @CancelAtPeriodEnd, @IsManualHold, @ManualHoldReason, @TimeZoneId, @StatusChangedAtUtc);
                """, subscriptionValues, transaction: tx, cancellationToken: ct));
        }
        else
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE TenantSubscriptions
                SET PlanVersionId = @PlanVersionId,
                    PlanName = @PlanName,
                    SubscriptionCode = @SubscriptionCode,
                    Status = @Status,
                    BillingCycle = @BillingCycle,
                    CurrencyCode = @CurrencyCode,
                    UnitPrice = @UnitPrice,
                    MinUnits = @MinUnits,
                    LicensedUnits = @LicensedUnits,
                    MaxGpsDevices = @LicensedUnits,
                    MaxVehicles = @LicensedUnits,
                    MonthlyAmount = @MonthlyAmount,
                    CurrentPeriodStart = @CurrentPeriodStart,
                    CurrentPeriodEnd = @CurrentPeriodEnd,
                    PaidThrough = @PaidThrough,
                    TrialEndsOn = @TrialEndsOn,
                    AutoRenew = @AutoRenew,
                    CancelAtPeriodEnd = @CancelAtPeriodEnd,
                    IsManualHold = @IsManualHold,
                    ManualHoldReason = @ManualHoldReason,
                    TimeZoneId = @TimeZoneId,
                    StatusChangedAtUtc = @StatusChangedAtUtc,
                    FeaturesLocked = 0,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE TenantId = @TenantId;
                """, subscriptionValues, transaction: tx, cancellationToken: ct));
        }

        await MigrateInvoicesAsync(connection, tx, tenant.TenantId, invoices, mapped, ct);
        await MigrateLimitsAsync(connection, tx, tenant, seed, today, ct);
        await MigrateModulesAsync(connection, tx, tenant, seed, today, ct);

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE TenantBillingHistory
            SET ReceivedOn = CAST(PaidAt AS DATE)
            WHERE TenantId = @TenantId AND ReceivedOn IS NULL;
            """, new { tenant.TenantId }, transaction: tx, cancellationToken: ct));

        // The old job switched the whole company off on expiry. The status now decides access,
        // and the owner must be able to sign in to reach billing.
        if (!tenant.TenantIsActive && tenant.DeactivatedByBilling)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE Tenants SET IsActive = 1 WHERE Id = @TenantId",
                new { tenant.TenantId }, transaction: tx, cancellationToken: ct));
        }

        var snapshotForDates = new SubscriptionSnapshot(
            0, tenant.TenantId, mapped.Status, seed.Rules, mapped.CurrentPeriodStart, mapped.CurrentPeriodEnd,
            mapped.PaidThrough, mapped.TrialEndsOn, mapped.OldestUnpaidDueOn, null, mapped.AutoRenew,
            mapped.CancelAtPeriodEnd, mapped.IsManualHold, null, mapped.StatusChangedOn, timeZoneId);
        var suspendsOn = mapped.OldestUnpaidDueOn is null
            ? null
            : SubscriptionEvaluator.Timeline(snapshotForDates, today).SuspendsOn;

        var oldLabel = tenant.SubscriptionId is null ? null : tenant.Status;
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM SubscriptionMigrationReview WHERE TenantId = @TenantId)
            INSERT INTO SubscriptionMigrationReview (
                TenantId, TenantName, OldStatus, OldTenantIsActive, OldMonthlyAmount, OldCurrencyCode,
                NewStatus, PlanCode, PlanVersion, BillingCycle, UnitPrice, LicensedUnits, RecurringAmount,
                CurrencyCode, OldestUnpaidDueOn, SuspendsOn, Reason)
            VALUES (
                @TenantId, @TenantName, @OldStatus, @OldTenantIsActive, @OldMonthlyAmount, @OldCurrencyCode,
                @NewStatus, @PlanCode, @PlanVersion, @BillingCycle, @UnitPrice, @LicensedUnits, @RecurringAmount,
                @CurrencyCode, @OldestUnpaidDueOn, @SuspendsOn, @Reason);
            """, new
        {
            tenant.TenantId,
            tenant.TenantName,
            OldStatus = oldLabel,
            OldTenantIsActive = tenant.TenantIsActive,
            OldMonthlyAmount = tenant.MonthlyAmount,
            OldCurrencyCode = tenant.CurrencyCode,
            NewStatus = mapped.Status.ToString(),
            seed.PlanCode,
            PlanVersion = seed.Version,
            BillingCycle = mapped.Cycle.ToString(),
            UnitPrice = unitPrice,
            LicensedUnits = units,
            RecurringAmount = recurring,
            CurrencyCode = currency,
            OldestUnpaidDueOn = mapped.OldestUnpaidDueOn?.ToDateTime(TimeOnly.MinValue),
            SuspendsOn = suspendsOn?.ToDateTime(TimeOnly.MinValue),
            mapped.Reason
        }, transaction: tx, cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO SubscriptionEvents (
                TenantId, SubscriptionId, EventType, Category, FromStatus, ToStatus, ActorType, ActorName,
                Summary, Reason, DataJson, DedupeKey)
            SELECT @TenantId, s.Id, N'Migrated', N'Status', @OldStatus, @NewStatus, N'System', N'System',
                   @Summary, @Reason, @DataJson, N'migrated'
            FROM TenantSubscriptions s
            WHERE s.TenantId = @TenantId
              AND NOT EXISTS (SELECT 1 FROM SubscriptionEvents e WHERE e.TenantId = @TenantId AND e.DedupeKey = N'migrated');
            """, new
        {
            tenant.TenantId,
            OldStatus = Truncate(oldLabel, 20),
            NewStatus = mapped.Status.ToString(),
            Summary = $"Moved to the new subscription model as {mapped.Status.Display()}",
            mapped.Reason,
            DataJson = JsonSerializer.Serialize(new
            {
                oldStatus = oldLabel,
                oldTenantIsActive = tenant.TenantIsActive,
                plan = seed.PlanCode,
                planVersion = seed.Version,
                unitPrice,
                licensedUnits = units,
                recurringAmount = recurring,
                currency
            })
        }, transaction: tx, cancellationToken: ct));
    }

    private static async Task MigrateInvoicesAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId,
        List<LegacyInvoiceRow> invoices, MappedSubscription mapped, CancellationToken ct)
    {
        foreach (var invoice in invoices)
        {
            var row = mapped.Invoices.First(i => i.Id == invoice.Id);

            // One number scheme for every invoice; the number the customer already has is kept.
            var alreadyRenumbered = invoice.LegacyNumber is not null;
            var number = invoice.InvoiceNumber;
            if (!alreadyRenumbered)
            {
                var sequence = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT NEXT VALUE FOR dbo.SubscriptionInvoiceNumberSeq", transaction: tx, cancellationToken: ct));
                number = SubscriptionInvoiceNumber.Format(row.IssuedOn.Year, sequence);
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE TenantInvoices
                SET Status = @Status,
                    AmountPaid = @AmountPaid,
                    PeriodStart = @PeriodStart,
                    PeriodEnd = @PeriodEnd,
                    IssuedOn = @IssuedOn,
                    DueOn = @DueOn,
                    LegacyNumber = COALESCE(LegacyNumber, InvoiceNumber),
                    InvoiceNumber = @Number
                WHERE Id = @Id AND TenantId = @TenantId;
                """, new
            {
                invoice.Id,
                TenantId = tenantId,
                Number = number,
                row.Status,
                row.AmountPaid,
                PeriodStart = row.PeriodStart.ToDateTime(TimeOnly.MinValue),
                PeriodEnd = row.PeriodEnd.ToDateTime(TimeOnly.MinValue),
                IssuedOn = row.IssuedOn.ToDateTime(TimeOnly.MinValue),
                DueOn = row.DueOn.ToDateTime(TimeOnly.MinValue)
            }, transaction: tx, cancellationToken: ct));
        }
    }

    /// <summary>A limit an admin had set by hand for this company survives as a limit override.</summary>
    private static async Task MigrateLimitsAsync(
        IDbConnection connection, IDbTransaction tx, LegacyTenantRow tenant,
        SubscriptionPlanVersionSeed.Entry seed, DateOnly today, CancellationToken ct)
    {
        var legacyPlan = SubscriptionPlanCatalog.Resolve(seed.PlanCode);
        var custom = new (string Key, int? Legacy, int? LegacyDefault)[]
        {
            (EntitlementResolver.LimitUsers, tenant.MaxUsers, legacyPlan.MaxUsers),
            (EntitlementResolver.LimitDrivers, tenant.MaxDrivers, legacyPlan.MaxDrivers),
            (EntitlementResolver.LimitBranches, tenant.MaxBranches, legacyPlan.MaxBranches)
        };

        foreach (var (key, legacy, legacyDefault) in custom)
        {
            // NULL meant "use the plan"; a value equal to the old plan default was never customised.
            if (legacy is null || legacy == legacyDefault) continue;
            var planValue = seed.Limits.FirstOrDefault(l => l.Key == key)?.Value;
            if (planValue == legacy) continue;

            await InsertOverrideAsync(connection, tx, tenant.TenantId, "Limit", key, legacy, today, null,
                MigratedLimitReason, ct);
        }
    }

    private static async Task MigrateModulesAsync(
        IDbConnection connection, IDbTransaction tx, LegacyTenantRow tenant,
        SubscriptionPlanVersionSeed.Entry seed, DateOnly today, CancellationToken ct)
    {
        var installed = (await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT m.ModuleCode
            FROM TenantModules tm
            INNER JOIN Modules m ON m.Id = tm.ModuleId
            WHERE tm.TenantId = @TenantId
            """, new { tenant.TenantId }, transaction: tx, cancellationToken: ct))).ToList();

        if (installed.Count == 0)
        {
            // Companies from before TenantModules carry their modules as legacy menu keys.
            installed = LegacyModuleCodes(tenant.EnabledModulesJson).ToList();
            if (installed.Count == 0) return; // nothing recorded: the company simply gets its plan
        }

        var enableable = TenantModuleCatalog.All.Select(m => m.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var plan = seed.Modules.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var have = installed.Where(enableable.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var expiry = MigratedOverrideExpiry > today.AddDays(30) ? MigratedOverrideExpiry : today.AddDays(30);
        foreach (var code in have.Except(plan, StringComparer.OrdinalIgnoreCase).OrderBy(c => c))
        {
            await InsertOverrideAsync(connection, tx, tenant.TenantId, "AddModule", code.ToUpperInvariant(), null,
                today, expiry, MigratedOverrideReason, ct);
        }

        foreach (var code in plan.Where(enableable.Contains).Except(have, StringComparer.OrdinalIgnoreCase).OrderBy(c => c))
        {
            if (TenantModuleCatalog.IsCore(code)) continue;
            await InsertOverrideAsync(connection, tx, tenant.TenantId, "RemoveModule", code.ToUpperInvariant(), null,
                today, null, MigratedModuleOffReason, ct);
        }
    }

    private static IReadOnlyList<string> LegacyModuleCodes(string? enabledModulesJson)
    {
        if (string.IsNullOrWhiteSpace(enabledModulesJson)) return [];
        try
        {
            var keys = JsonSerializer.Deserialize<string[]>(enabledModulesJson) ?? [];
            return TenantModuleCatalog.CodesFromLegacyKeys(keys);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static Task InsertOverrideAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId, string kind, string key, int? value,
        DateOnly startsOn, DateOnly? expiresOn, string reason, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (
                SELECT 1 FROM SubscriptionOverrides
                WHERE TenantId = @TenantId AND Kind = @Kind AND [Key] = @Key AND Status IN (N'Active', N'Pending'))
            INSERT INTO SubscriptionOverrides (
                TenantId, Kind, [Key], Value, StartsOn, ExpiresOn, Status, Reason,
                RequestedByName, ApprovedByName, ApprovedAtUtc)
            VALUES (
                @TenantId, @Kind, @Key, @Value, @StartsOn, @ExpiresOn, N'Active', @Reason,
                N'System', N'System', SYSUTCDATETIME());
            """, new
        {
            TenantId = tenantId,
            Kind = kind,
            Key = key,
            Value = value,
            StartsOn = startsOn.ToDateTime(TimeOnly.MinValue),
            ExpiresOn = expiresOn?.ToDateTime(TimeOnly.MinValue),
            Reason = reason
        }, transaction: tx, cancellationToken: ct));

    // ── Payment history holds money only ────────────────────────────────────────────────────

    private static async Task MoveLifecycleRowsToEventsAsync(IDbConnection connection, CancellationToken ct)
    {
        using var tx = connection.BeginTransaction();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO SubscriptionEvents (
                TenantId, SubscriptionId, EventType, Category, ToStatus, ActorType, ActorName,
                Summary, Reason, DedupeKey, OccurredAtUtc)
            SELECT h.TenantId, s.Id, N'LegacyExpired', N'Status', N'Expired', N'System', N'System',
                   N'Subscription expired (old billing job)', h.Reference,
                   CONCAT(N'legacy-billing-', h.Id), h.PaidAt
            FROM TenantBillingHistory h
            LEFT JOIN TenantSubscriptions s ON s.TenantId = h.TenantId
            WHERE h.Kind = N'Payment'
              AND (h.Status = N'SubscriptionExpired' OR (h.PaymentMethod = N'System' AND h.Amount = 0))
              AND NOT EXISTS (
                  SELECT 1 FROM SubscriptionEvents e
                  WHERE e.TenantId = h.TenantId AND e.DedupeKey = CONCAT(N'legacy-billing-', h.Id));

            UPDATE TenantBillingHistory
            SET Kind = N'LegacyEvent'
            WHERE Kind = N'Payment'
              AND (Status = N'SubscriptionExpired' OR (PaymentMethod = N'System' AND Amount = 0));
            """, transaction: tx, cancellationToken: ct));
        tx.Commit();
    }

    // ── One Active licence per existing GPS device ──────────────────────────────────────────

    private static Task<int> BackfillDeviceLicencesAsync(IDbConnection connection, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO DeviceLicences (TenantId, GpsDeviceId, Status, ActivatedOn)
            SELECT g.TenantId, g.Id, N'Active', CAST(COALESCE(g.CreatedAt, SYSUTCDATETIME()) AS DATE)
            FROM GpsDevices g
            INNER JOIN Tenants t ON t.Id = g.TenantId
            WHERE g.IsDeleted = 0
              AND NOT EXISTS (SELECT 1 FROM DeviceLicences l WHERE l.GpsDeviceId = g.Id);
            """, cancellationToken: ct));

    private static string? Truncate(string? value, int max)
        => value is null || value.Length <= max ? value : value[..max];
}
