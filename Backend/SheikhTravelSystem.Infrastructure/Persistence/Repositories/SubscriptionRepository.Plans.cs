using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class SubscriptionRepository
{
    // Plans and their versions are platform-scope: they are templates, not tenant data.

    private sealed class PlanVersionRow
    {
        public int Id { get; set; }
        public string PlanCode { get; set; } = string.Empty;
        public string PlanName { get; set; } = string.Empty;
        public string? PlanDescription { get; set; }
        public int Version { get; set; }
        public string Status { get; set; } = string.Empty;
        public string PricingModel { get; set; } = SubscriptionPlanVersionSeed.PricingPerUnit;
        public string CurrencyCode { get; set; } = "PKR";
        public decimal UnitPriceMonthly { get; set; }
        public decimal? PriceYearly { get; set; }
        public decimal QuarterlyDiscountPct { get; set; }
        public decimal YearlyDiscountPct { get; set; }
        public bool OfferMonthly { get; set; }
        public bool OfferQuarterly { get; set; }
        public bool OfferYearly { get; set; }
        public int MinUnits { get; set; }
        public decimal SetupFee { get; set; }
        public int TrialDays { get; set; }
        public int InvoiceLeadDays { get; set; }
        public int PaymentTermsDays { get; set; }
        public int GraceDays { get; set; }
        public int RestrictDays { get; set; }
        public int SuspendedIngestDays { get; set; }
        public int RetentionDays { get; set; }
        public string? ReminderDays { get; set; }
        public string PlanGroup { get; set; } = "Standard";
        public bool AllowSelfUpgrade { get; set; }
        public bool AllowSelfDowngrade { get; set; }
        public string? ChangeNotes { get; set; }
        public bool PriceIsPlaceholder { get; set; }
        public int TenantCount { get; set; }
        public DateTime? PublishedAtUtc { get; set; }
        public DateTime? UpdatedAtUtc { get; set; }
        public string? UpdatedByName { get; set; }
    }

    // Platform scope: the plan catalogue is not tenant data; TenantCount is only a number of subscribers.
    private const string PlanVersionSelect = """
        SELECT
            v.Id, v.PlanCode, COALESCE(p.DisplayName, v.PlanCode) AS PlanName, p.Description AS PlanDescription,
            v.Version, v.Status, v.PricingModel, v.CurrencyCode, v.UnitPriceMonthly, v.PriceYearly,
            v.QuarterlyDiscountPct, v.YearlyDiscountPct, v.OfferMonthly, v.OfferQuarterly, v.OfferYearly,
            v.MinUnits, v.SetupFee, v.TrialDays, v.InvoiceLeadDays, v.PaymentTermsDays, v.GraceDays, v.RestrictDays,
            v.SuspendedIngestDays, v.RetentionDays, v.ReminderDays, v.PlanGroup, v.AllowSelfUpgrade, v.AllowSelfDowngrade,
            v.ChangeNotes, v.PriceIsPlaceholder,
            (SELECT COUNT(*) FROM TenantSubscriptions s WHERE s.PlanVersionId = v.Id AND s.Status <> N'Terminated') AS TenantCount,
            v.PublishedAtUtc, COALESCE(v.UpdatedAtUtc, v.CreatedAtUtc) AS UpdatedAtUtc,
            u.FullName AS UpdatedByName
        FROM SubscriptionPlanVersions v
        LEFT JOIN SubscriptionPlans p ON p.SubscriptionCode = v.PlanCode
        LEFT JOIN Users u ON u.Id = COALESCE(v.PublishedByUserId, v.CreatedByUserId)
        """;

    private static PlanVersionInfo ToInfo(PlanVersionRow r) => new(
        r.Id, r.PlanCode, r.PlanName, r.Version, r.Status, r.PricingModel, r.CurrencyCode.Trim().ToUpperInvariant(),
        r.UnitPriceMonthly, r.QuarterlyDiscountPct, r.YearlyDiscountPct, r.OfferMonthly, r.OfferQuarterly, r.OfferYearly,
        Math.Max(1, r.MinUnits),
        new LifecycleRules(r.TrialDays, r.InvoiceLeadDays, r.PaymentTermsDays, r.GraceDays, r.RestrictDays,
            r.SuspendedIngestDays, r.RetentionDays, LifecycleRules.ParseReminderDays(r.ReminderDays)))
    {
        PriceYearly = r.PriceYearly
    };

    private static async Task<PlanVersionInfo?> LoadPlanVersionAsync(
        IDbConnection connection, IDbTransaction? tx, int planVersionId, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<PlanVersionRow>(new CommandDefinition(
            PlanVersionSelect + " WHERE v.Id = @Id", new { Id = planVersionId }, transaction: tx, cancellationToken: ct));
        return row is null ? null : await WithModulesAsync(connection, tx, ToInfo(row), ct);
    }

    private const string VersionModulesSql = """
        SELECT PlanVersionId, ModuleCode, IsAddOn, PriceMonthly, PriceYearly, PriceIsPlaceholder
        FROM SubscriptionPlanVersionModules WHERE PlanVersionId IN @Ids
        """;

    private static async Task<PlanVersionInfo> WithModulesAsync(
        IDbConnection connection, IDbTransaction? tx, PlanVersionInfo info, CancellationToken ct)
    {
        var modules = (await connection.QueryAsync<VersionModuleRow>(new CommandDefinition(
            VersionModulesSql, new { Ids = new[] { info.Id } }, transaction: tx, cancellationToken: ct))).ToList();
        return info with
        {
            Modules = modules.Where(m => !m.IsAddOn).Select(m => m.ModuleCode).ToList(),
            AddOnPrices = modules.Where(m => m.IsAddOn && m.PriceMonthly is > 0)
                .Select(m => new AddOnPrice(m.ModuleCode, m.PriceMonthly!.Value, m.PriceYearly is > 0 ? m.PriceYearly : null)).ToList()
        };
    }

    internal static async Task<PlanVersionInfo?> LoadPublishedVersionAsync(
        IDbConnection connection, IDbTransaction? tx, string planCode, string? currencyCode, CancellationToken ct)
    {
        var row = await connection.QueryFirstOrDefaultAsync<PlanVersionRow>(new CommandDefinition(
            PlanVersionSelect + """
                 WHERE v.PlanCode = @PlanCode AND v.Status = N'Published'
                   AND (@CurrencyCode IS NULL OR v.CurrencyCode = @CurrencyCode)
                 ORDER BY v.Version DESC
                """,
            new { PlanCode = planCode, CurrencyCode = currencyCode }, transaction: tx, cancellationToken: ct));
        return row is null ? null : await WithModulesAsync(connection, tx, ToInfo(row), ct);
    }

    public async Task<PlanVersionInfo?> GetPlanVersionAsync(int planVersionId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await LoadPlanVersionAsync(connection, null, planVersionId, ct);
    }

    public async Task<PlanVersionInfo?> GetPublishedPlanVersionAsync(string planCode, string? currencyCode, CancellationToken ct = default)
    {
        using var connection = Open();
        return await LoadPublishedVersionAsync(connection, null, planCode, currencyCode, ct)
               ?? await LoadPublishedVersionAsync(connection, null, planCode, null, ct);
    }

    private sealed class VersionModuleRow
    {
        public int PlanVersionId { get; set; }
        public string ModuleCode { get; set; } = string.Empty;
        public bool IsAddOn { get; set; }
        public decimal? PriceMonthly { get; set; }
        public decimal? PriceYearly { get; set; }
        public bool PriceIsPlaceholder { get; set; }
    }

    private sealed class VersionLimitRow
    {
        public int PlanVersionId { get; set; }
        public string LimitKey { get; set; } = string.Empty;
        public int? LimitValue { get; set; }
        public bool IsHard { get; set; }
        public string? Note { get; set; }
    }

    private static async Task<List<PlanVersionDto>> LoadVersionDtosAsync(
        IDbConnection connection, string where, object? args, CancellationToken ct)
    {
        var rows = (await connection.QueryAsync<PlanVersionRow>(new CommandDefinition(
            PlanVersionSelect + " " + where + " ORDER BY v.PlanCode, v.Version DESC", args, cancellationToken: ct))).ToList();
        if (rows.Count == 0) return [];

        var ids = rows.Select(r => r.Id).ToArray();
        var modules = (await connection.QueryAsync<VersionModuleRow>(new CommandDefinition(
            VersionModulesSql,
            new { Ids = ids }, cancellationToken: ct))).ToLookup(m => m.PlanVersionId);
        var limits = (await connection.QueryAsync<VersionLimitRow>(new CommandDefinition(
            "SELECT PlanVersionId, LimitKey, LimitValue, IsHard, Note FROM SubscriptionPlanVersionLimits WHERE PlanVersionId IN @Ids",
            new { Ids = ids }, cancellationToken: ct))).ToLookup(l => l.PlanVersionId);

        return rows.Select(r => new PlanVersionDto(
            r.Id, r.PlanCode, r.PlanName, r.PlanDescription, r.Version, r.Status, r.PricingModel, r.CurrencyCode,
            r.UnitPriceMonthly, r.QuarterlyDiscountPct, r.YearlyDiscountPct, r.OfferMonthly, r.OfferQuarterly, r.OfferYearly,
            r.MinUnits, r.SetupFee, r.TrialDays, r.InvoiceLeadDays, r.PaymentTermsDays, r.GraceDays, r.RestrictDays,
            r.SuspendedIngestDays, r.RetentionDays, LifecycleRules.ParseReminderDays(r.ReminderDays), r.PlanGroup,
            r.AllowSelfUpgrade, r.AllowSelfDowngrade, r.ChangeNotes,
            modules[r.Id].Where(m => !m.IsAddOn).Select(m => m.ModuleCode).OrderBy(SubscriptionLabels.ModuleSortOrder).ToList(),
            modules[r.Id].Where(m => m.IsAddOn).Select(m => m.ModuleCode).OrderBy(SubscriptionLabels.ModuleSortOrder).ToList(),
            EntitlementResolver.PlanLimitKeys
                .Select(key => limits[r.Id].FirstOrDefault(l => string.Equals(l.LimitKey, key, StringComparison.OrdinalIgnoreCase)) is { } l
                    ? new PlanLimitDto(key, SubscriptionLabels.Limit(key), l.LimitValue, l.IsHard, l.Note)
                    : new PlanLimitDto(key, SubscriptionLabels.Limit(key), null, false, null))
                .ToList(),
            r.TenantCount, r.PublishedAtUtc, r.UpdatedAtUtc, r.UpdatedByName)
        {
            PriceYearly = r.PriceYearly,
            PriceIsPlaceholder = r.PriceIsPlaceholder,
            AddOnPrices = modules[r.Id].Where(m => m.IsAddOn && m.PriceMonthly is not null)
                .OrderBy(m => SubscriptionLabels.ModuleSortOrder(m.ModuleCode))
                .Select(m => new AddOnPriceDto(m.ModuleCode, m.PriceMonthly!.Value, m.PriceYearly, m.PriceIsPlaceholder)).ToList()
        }).ToList();
    }

    public async Task<IReadOnlyList<PlanVersionDto>> GetPlanVersionsAsync(CancellationToken ct = default)
    {
        using var connection = Open();
        return await LoadVersionDtosAsync(connection,
            "WHERE (p.PlanType IS NULL OR p.PlanType <> N'TrackerAnnual')", null, ct);
    }

    public async Task<PlanVersionDto?> GetPlanVersionDetailAsync(int planVersionId, CancellationToken ct = default)
    {
        using var connection = Open();
        return (await LoadVersionDtosAsync(connection, "WHERE v.Id = @Id", new { Id = planVersionId }, ct)).FirstOrDefault();
    }

    public async Task<IReadOnlyList<(int TenantId, string TenantName)>> GetTenantsOnVersionAsync(int planVersionId, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: the companies on one plan version, for the publish preview (the handler audits the read).
        return (await connection.QueryAsync<(int TenantId, string TenantName)>(new CommandDefinition("""
            SELECT s.TenantId, t.Name AS TenantName
            FROM TenantSubscriptions s
            INNER JOIN Tenants t ON t.Id = s.TenantId
            WHERE s.PlanVersionId = @Id AND s.Status <> N'Terminated'
            ORDER BY t.Name
            """, new { Id = planVersionId }, cancellationToken: ct))).ToList();
    }

    // ── Writing plan versions ───────────────────────────────────────────────────────────────

    public async Task<int> CreatePlanAsync(
        string planCode, string name, string? description, PlanVersionDraft firstVersion, SubscriptionActor actor, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();

        var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM SubscriptionPlans WHERE SubscriptionCode = @Code",
            new { Code = planCode }, transaction: tx, cancellationToken: ct));
        if (exists > 0) throw new ConflictException($"A plan with code {planCode} already exists.");

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO SubscriptionPlans (SubscriptionCode, DisplayName, Description, PlanType, Status, SortOrder, Visible, GPSEnabled)
            SELECT @Code, @Name, @Description, N'Standard', N'Active',
                   COALESCE((SELECT MAX(SortOrder) FROM SubscriptionPlans), 0) + 10, 1, 1;
            """, new { Code = planCode, Name = name, Description = description }, transaction: tx, cancellationToken: ct));

        var id = await InsertVersionAsync(connection, tx, planCode, 1, firstVersion, actor, ct);
        tx.Commit();
        return id;
    }

    public async Task<int> CreateDraftVersionAsync(string planCode, SubscriptionActor actor, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();

        var existingDraft = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT TOP 1 Id FROM SubscriptionPlanVersions WITH (UPDLOCK) WHERE PlanCode = @PlanCode AND Status = N'Draft' ORDER BY Version DESC",
            new { PlanCode = planCode }, transaction: tx, cancellationToken: ct));
        if (existingDraft is { } draftId)
        {
            tx.Commit();
            return draftId;
        }

        var source = await connection.QueryFirstOrDefaultAsync<(int Id, int Version)>(new CommandDefinition("""
            SELECT TOP 1 Id, Version FROM SubscriptionPlanVersions
            WHERE PlanCode = @PlanCode
            ORDER BY CASE Status WHEN N'Published' THEN 0 ELSE 1 END, Version DESC
            """, new { PlanCode = planCode }, transaction: tx, cancellationToken: ct));
        if (source.Id == 0) throw new NotFoundException("Plan", planCode);

        var nextVersion = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT MAX(Version) + 1 FROM SubscriptionPlanVersions WHERE PlanCode = @PlanCode",
            new { PlanCode = planCode }, transaction: tx, cancellationToken: ct));

        var newId = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO SubscriptionPlanVersions (
                PlanCode, Version, Status, PricingModel, CurrencyCode, UnitPriceMonthly, PriceYearly, QuarterlyDiscountPct, YearlyDiscountPct,
                OfferMonthly, OfferQuarterly, OfferYearly, MinUnits, SetupFee, TrialDays, InvoiceLeadDays, PaymentTermsDays,
                GraceDays, RestrictDays, SuspendedIngestDays, RetentionDays, ReminderDays, PlanGroup, AllowSelfUpgrade,
                AllowSelfDowngrade, PriceIsPlaceholder, CreatedByUserId)
            SELECT PlanCode, @Version, N'Draft', PricingModel, CurrencyCode, UnitPriceMonthly, PriceYearly, QuarterlyDiscountPct, YearlyDiscountPct,
                   OfferMonthly, OfferQuarterly, OfferYearly, MinUnits, SetupFee, TrialDays, InvoiceLeadDays, PaymentTermsDays,
                   GraceDays, RestrictDays, SuspendedIngestDays, RetentionDays, ReminderDays, PlanGroup, AllowSelfUpgrade,
                   AllowSelfDowngrade, PriceIsPlaceholder, @UserId
            FROM SubscriptionPlanVersions WHERE Id = @SourceId;
            DECLARE @NewId INT = CAST(SCOPE_IDENTITY() AS INT);

            INSERT INTO SubscriptionPlanVersionModules (PlanVersionId, ModuleCode, IsAddOn, PriceMonthly, PriceYearly, PriceIsPlaceholder)
            SELECT @NewId, ModuleCode, IsAddOn, PriceMonthly, PriceYearly, PriceIsPlaceholder FROM SubscriptionPlanVersionModules WHERE PlanVersionId = @SourceId;

            INSERT INTO SubscriptionPlanVersionLimits (PlanVersionId, LimitKey, LimitValue, IsHard, Note)
            SELECT @NewId, LimitKey, LimitValue, IsHard, Note FROM SubscriptionPlanVersionLimits WHERE PlanVersionId = @SourceId;

            SELECT @NewId;
            """, new { Version = nextVersion, SourceId = source.Id, actor.UserId }, transaction: tx, cancellationToken: ct));

        tx.Commit();
        return newId;
    }

    private static async Task<int> InsertVersionAsync(
        IDbConnection connection, IDbTransaction tx, string planCode, int version, PlanVersionDraft draft,
        SubscriptionActor actor, CancellationToken ct)
    {
        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO SubscriptionPlanVersions (PlanCode, Version, Status, CurrencyCode, UnitPriceMonthly, CreatedByUserId)
            VALUES (@PlanCode, @Version, N'Draft', @CurrencyCode, @UnitPriceMonthly, @UserId);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new { PlanCode = planCode, Version = version, draft.CurrencyCode, draft.UnitPriceMonthly, actor.UserId },
            transaction: tx, cancellationToken: ct));
        await WriteDraftAsync(connection, tx, id, draft, ct);
        return id;
    }

    private static async Task WriteDraftAsync(
        IDbConnection connection, IDbTransaction tx, int planVersionId, PlanVersionDraft draft, CancellationToken ct)
    {
        var rows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE SubscriptionPlanVersions
            SET PricingModel = @PricingModel,
                CurrencyCode = @CurrencyCode,
                UnitPriceMonthly = @UnitPriceMonthly,
                PriceYearly = @PriceYearly,
                QuarterlyDiscountPct = @QuarterlyDiscountPct,
                YearlyDiscountPct = @YearlyDiscountPct,
                OfferMonthly = @OfferMonthly,
                OfferQuarterly = @OfferQuarterly,
                OfferYearly = @OfferYearly,
                MinUnits = @MinUnits,
                SetupFee = @SetupFee,
                TrialDays = @TrialDays,
                InvoiceLeadDays = @InvoiceLeadDays,
                PaymentTermsDays = @PaymentTermsDays,
                GraceDays = @GraceDays,
                RestrictDays = @RestrictDays,
                SuspendedIngestDays = @SuspendedIngestDays,
                RetentionDays = @RetentionDays,
                ReminderDays = @ReminderDays,
                PlanGroup = @PlanGroup,
                AllowSelfUpgrade = @AllowSelfUpgrade,
                AllowSelfDowngrade = @AllowSelfDowngrade,
                ChangeNotes = @ChangeNotes,
                PriceIsPlaceholder = COALESCE(@PriceIsPlaceholder, PriceIsPlaceholder),
                UpdatedAtUtc = SYSUTCDATETIME()
            WHERE Id = @Id AND Status = N'Draft';
            """, new
        {
            Id = planVersionId,
            draft.PricingModel,
            CurrencyCode = draft.CurrencyCode.Trim().ToUpperInvariant(),
            draft.UnitPriceMonthly,
            PriceYearly = draft.PriceYearly is > 0m ? draft.PriceYearly : null,
            draft.QuarterlyDiscountPct,
            draft.YearlyDiscountPct,
            draft.OfferMonthly,
            draft.OfferQuarterly,
            draft.OfferYearly,
            draft.MinUnits,
            draft.SetupFee,
            draft.TrialDays,
            draft.InvoiceLeadDays,
            draft.PaymentTermsDays,
            draft.GraceDays,
            draft.RestrictDays,
            draft.SuspendedIngestDays,
            draft.RetentionDays,
            ReminderDays = LifecycleRules.FormatReminderDays(draft.ReminderDays),
            draft.PlanGroup,
            draft.AllowSelfUpgrade,
            draft.AllowSelfDowngrade,
            ChangeNotes = Truncate(draft.ChangeNotes, 1000),
            draft.PriceIsPlaceholder
        }, transaction: tx, cancellationToken: ct));

        // A published version is immutable: nothing matches when the version is not a draft.
        if (rows == 0)
            throw new SubscriptionRuleException("Only a draft version can be edited. Create a new draft from the published one.");

        // A client that does not send add-on prices must not wipe the ones already set.
        var prices = (draft.AddOnPrices
                      ?? (await connection.QueryAsync<VersionModuleRow>(new CommandDefinition(
                              VersionModulesSql, new { Ids = new[] { planVersionId } }, transaction: tx, cancellationToken: ct)))
                          .Where(m => m.IsAddOn && m.PriceMonthly is not null)
                          .Select(m => new AddOnPriceDto(m.ModuleCode, m.PriceMonthly!.Value, m.PriceYearly, m.PriceIsPlaceholder))
                          .ToList())
            .GroupBy(p => p.ModuleCode.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);

        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM SubscriptionPlanVersionModules WHERE PlanVersionId = @Id;
            DELETE FROM SubscriptionPlanVersionLimits WHERE PlanVersionId = @Id;
            """, new { Id = planVersionId }, transaction: tx, cancellationToken: ct));

        var included = draft.Modules.Select(m => m.Trim().ToUpperInvariant()).Distinct().ToList();
        var addOns = draft.AddOnModules.Select(m => m.Trim().ToUpperInvariant()).Distinct().Except(included).ToList();
        var moduleRows = included.Select(code => new VersionModuleRow { PlanVersionId = planVersionId, ModuleCode = code })
            .Concat(addOns.Select(code =>
            {
                prices.TryGetValue(code, out var price);
                return new VersionModuleRow
                {
                    PlanVersionId = planVersionId, ModuleCode = code, IsAddOn = true,
                    PriceMonthly = price?.PriceMonthly is > 0 ? price.PriceMonthly : null,
                    PriceYearly = price?.PriceYearly is > 0 ? price.PriceYearly : null,
                    PriceIsPlaceholder = price is { PriceIsPlaceholder: true, PriceMonthly: > 0 }
                };
            }))
            .ToList();
        if (moduleRows.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO SubscriptionPlanVersionModules (PlanVersionId, ModuleCode, IsAddOn, PriceMonthly, PriceYearly, PriceIsPlaceholder)
                VALUES (@PlanVersionId, @ModuleCode, @IsAddOn, @PriceMonthly, @PriceYearly, @PriceIsPlaceholder)
                """,
                moduleRows, transaction: tx, cancellationToken: ct));
        }

        var limitRows = draft.Limits
            .Where(l => EntitlementResolver.PlanLimitKeys.Contains(l.Key.ToUpperInvariant()))
            .Select(l => new { PlanVersionId = planVersionId, LimitKey = l.Key.ToUpperInvariant(), LimitValue = l.Value, l.IsHard, Note = Truncate(l.Note, 200) })
            .ToList();
        if (limitRows.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO SubscriptionPlanVersionLimits (PlanVersionId, LimitKey, LimitValue, IsHard, Note) VALUES (@PlanVersionId, @LimitKey, @LimitValue, @IsHard, @Note)",
                limitRows, transaction: tx, cancellationToken: ct));
        }
    }

    public async Task SaveDraftVersionAsync(int planVersionId, PlanVersionDraft draft, SubscriptionActor actor, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        await WriteDraftAsync(connection, tx, planVersionId, draft, ct);
        tx.Commit();
    }

    public async Task<DraftVersionDeleted> DeleteDraftVersionAsync(int planVersionId, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();

        var draft = await connection.QuerySingleOrDefaultAsync<(string? PlanCode, int Version)>(new CommandDefinition(
            "SELECT PlanCode, Version FROM SubscriptionPlanVersions WHERE Id = @Id AND Status = N'Draft'",
            new { Id = planVersionId }, transaction: tx, cancellationToken: ct));
        if (draft.PlanCode is null) throw new SubscriptionRuleException("Only a draft version can be deleted.");

        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM SubscriptionPlanVersionModules WHERE PlanVersionId = @Id;
            DELETE FROM SubscriptionPlanVersionLimits WHERE PlanVersionId = @Id;
            DELETE FROM SubscriptionPlanVersions WHERE Id = @Id AND Status = N'Draft';
            """, new { Id = planVersionId }, transaction: tx, cancellationToken: ct));
        tx.Commit();
        return new DraftVersionDeleted { PlanCode = draft.PlanCode, Version = draft.Version };
    }

    public async Task<IReadOnlyList<int>> PublishVersionAsync(int planVersionId, SubscriptionActor actor, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();

        var draft = await connection.QuerySingleOrDefaultAsync<(string? PlanCode, string? Status)>(new CommandDefinition(
            "SELECT PlanCode, Status FROM SubscriptionPlanVersions WITH (UPDLOCK) WHERE Id = @Id",
            new { Id = planVersionId }, transaction: tx, cancellationToken: ct));
        if (draft.PlanCode is null) throw new NotFoundException("Plan version", planVersionId);
        if (draft.Status != SubscriptionPlanVersionSeed.StatusDraft)
            throw new SubscriptionRuleException("This version is already published. A published version never changes.");

        var modules = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM SubscriptionPlanVersionModules WHERE PlanVersionId = @Id AND IsAddOn = 0",
            new { Id = planVersionId }, transaction: tx, cancellationToken: ct));
        if (modules == 0) throw new SubscriptionRuleException("A plan needs at least one included module before it can be published.");

        // Platform scope: publishing a version touches every company on that plan.
        var affected = (await connection.QueryAsync<int>(new CommandDefinition("""
            SELECT s.TenantId
            FROM TenantSubscriptions s
            INNER JOIN SubscriptionPlanVersions v ON v.Id = s.PlanVersionId
            WHERE v.PlanCode = @PlanCode AND v.Status = N'Published' AND s.Status <> N'Terminated'
            """, new { draft.PlanCode }, transaction: tx, cancellationToken: ct))).ToList();

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE SubscriptionPlanVersions
            SET Status = N'Archived', UpdatedAtUtc = SYSUTCDATETIME()
            WHERE PlanCode = @PlanCode AND Status = N'Published';

            UPDATE SubscriptionPlanVersions
            SET Status = N'Published', PublishedAtUtc = SYSUTCDATETIME(), PublishedByUserId = @UserId, UpdatedAtUtc = SYSUTCDATETIME()
            WHERE Id = @Id;

            -- Older readers of the plan row see the same limits as the published version.
            UPDATE p
            SET MaxUsers = (SELECT LimitValue FROM SubscriptionPlanVersionLimits WHERE PlanVersionId = @Id AND LimitKey = N'USERS'),
                MaxDrivers = (SELECT LimitValue FROM SubscriptionPlanVersionLimits WHERE PlanVersionId = @Id AND LimitKey = N'DRIVERS'),
                MaxBranches = (SELECT LimitValue FROM SubscriptionPlanVersionLimits WHERE PlanVersionId = @Id AND LimitKey = N'BRANCHES'),
                StorageQuotaGb = (SELECT LimitValue FROM SubscriptionPlanVersionLimits WHERE PlanVersionId = @Id AND LimitKey = N'STORAGE_GB'),
                AICredits = (SELECT LimitValue FROM SubscriptionPlanVersionLimits WHERE PlanVersionId = @Id AND LimitKey = N'AI_CREDITS'),
                Status = N'Active'
            FROM SubscriptionPlans p
            WHERE p.SubscriptionCode = @PlanCode;
            """, new { Id = planVersionId, draft.PlanCode, actor.UserId }, transaction: tx, cancellationToken: ct));

        var moduleCodes = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT ModuleCode FROM SubscriptionPlanVersionModules WHERE PlanVersionId = @Id AND IsAddOn = 0",
            new { Id = planVersionId }, transaction: tx, cancellationToken: ct))).ToList();
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE SubscriptionPlans SET DefaultModuleCodesJson = @Json WHERE SubscriptionCode = @PlanCode",
            new { Json = SubscriptionPlanCatalog.SerializeModuleCodes(moduleCodes), draft.PlanCode },
            transaction: tx, cancellationToken: ct));

        tx.Commit();
        return affected;
    }

    public async Task<PlanArchiveChange?> SetPlanArchivedAsync(
        System.Data.IDbConnection connection, System.Data.IDbTransaction transaction,
        string planCode, bool archived, CancellationToken ct = default)
    {
        // 1) Read the current plan under UPDLOCK.
        var plan = await connection.QuerySingleOrDefaultAsync<(string? DisplayName, string? Status)>(new CommandDefinition(
            "SELECT DisplayName, Status FROM SubscriptionPlans WITH (UPDLOCK, ROWLOCK) WHERE SubscriptionCode = @PlanCode",
            new { PlanCode = planCode }, transaction: transaction, cancellationToken: ct));
        if (plan.Status is null) return null;

        var statusBefore = plan.Status;
        var targetStatus = archived ? "Archived" : "Active";

        // 2) UPDATE the plan.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE SubscriptionPlans
            SET Status = CASE WHEN @Archived = 1 THEN N'Archived' ELSE N'Active' END,
                Visible = CASE WHEN @Archived = 1 THEN 0 ELSE 1 END
            WHERE SubscriptionCode = @PlanCode;
            """, new { PlanCode = planCode, Archived = archived }, transaction: transaction, cancellationToken: ct));

        // 3) Archive or restore versions.
        var versionIds = new List<int>();
        if (archived)
        {
            var ids = await connection.QueryAsync<int>(new CommandDefinition("""
                UPDATE SubscriptionPlanVersions
                SET Status = N'Archived', UpdatedAtUtc = SYSUTCDATETIME()
                OUTPUT INSERTED.Id
                WHERE PlanCode = @PlanCode AND Status = N'Published';
                """, new { PlanCode = planCode }, transaction: transaction, cancellationToken: ct));
            versionIds.AddRange(ids);
        }
        else
        {
            // Restore: re-publish the last version that was ever published, unless one is already published.
            var existsPublished = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT CASE WHEN EXISTS(SELECT 1 FROM SubscriptionPlanVersions WHERE PlanCode = @PlanCode AND Status = N'Published') THEN 1 ELSE 0 END",
                new { PlanCode = planCode }, transaction: transaction, cancellationToken: ct));

            if (!existsPublished)
            {
                var ids = await connection.QueryAsync<int>(new CommandDefinition("""
                    UPDATE SubscriptionPlanVersions
                    SET Status = N'Published', UpdatedAtUtc = SYSUTCDATETIME()
                    OUTPUT INSERTED.Id
                    WHERE Id = (SELECT TOP 1 Id FROM SubscriptionPlanVersions
                                WHERE PlanCode = @PlanCode AND Status = N'Archived' AND PublishedAtUtc IS NOT NULL
                                ORDER BY Version DESC);
                    """, new { PlanCode = planCode }, transaction: transaction, cancellationToken: ct));
                versionIds.AddRange(ids);
            }
        }

        return new PlanArchiveChange
        {
            PlanCode = planCode,
            PlanName = plan.DisplayName,
            StatusBefore = statusBefore,
            StatusAfter = targetStatus,
            VersionIds = versionIds
        };
    }
}
