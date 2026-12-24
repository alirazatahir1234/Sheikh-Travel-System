using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// GPS, TravelNexus and Cargo become separate products. Until now GPS was forced on for every company
/// by the code; from now on it is a module like any other and comes from the plan. So that no existing
/// company loses anything, what the code used to imply is written down first:
/// <list type="number">
/// <item>GPS, Fleet, Dashboard and Access are put into every plan version that exists today.</item>
/// <item>Every existing company gets the module rows it was working with (a company without any row used
/// to pass every module check; an enabled feature switch used to imply its module).</item>
/// <item>TravelNexus and Cargo get their own plans without GPS, and a price as an add-on to the PKR plans
/// (<see cref="ProductPlanSeed"/>, dummy prices).</item>
/// </list>
/// Schema: add-on prices on plan versions, and <c>TenantSubscriptionAddOns</c>, the paid modules of a company.
/// Idempotent.
/// </summary>
public static class ModuleSeparationMigration
{
    public const string KeptModuleReason = "Kept: the company already used this module when modules became separate products.";

    /// <summary>What every company had without anybody choosing it.</summary>
    private static readonly string[] FormerlyImplied =
        [..TenantModuleCatalog.CoreModuleCodes, TenantModuleCatalog.FleetModuleCode, TenantModuleCatalog.GpsModuleCode];

    /// <summary>Modules an enabled feature switch (legacy key) used to open without a module row.</summary>
    private static readonly string[] ImpliedByFeature =
        [TenantModuleCatalog.BookingsModuleCode, TenantModuleCatalog.TravelRoutesModuleCode, "CRM", "FINANCE", "ANALYTICS"];

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open) connection.Open();

        var gpsBefore = await CountGpsCompaniesAsync(connection, cancellationToken);

        await CreateSchemaAsync(connection, cancellationToken);
        await PinFormerlyImpliedModulesAsync(connection, cancellationToken);
        var kept = await KeepCompanyModulesAsync(connection, cancellationToken);
        await SeedProductPlansAsync(connection, cancellationToken);
        await SeedAddOnPricesAsync(connection, cancellationToken);
        await MapCargoPermissionsAsync(connection, cancellationToken);

        var gpsAfter = await CountGpsCompaniesAsync(connection, cancellationToken);
        logger.LogInformation(
            "ModuleSeparationMigration applied: companies with GPS {Before} before, {After} after; {Kept} module rows written for existing companies.",
            gpsBefore, gpsAfter, kept);
    }

    private static Task<int> CountGpsCompaniesAsync(IDbConnection connection, CancellationToken ct)
        => connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(DISTINCT tm.TenantId)
            FROM TenantModules tm INNER JOIN Modules m ON m.Id = tm.ModuleId
            WHERE m.ModuleCode = @Gps
            """, new { Gps = TenantModuleCatalog.GpsModuleCode }, cancellationToken: ct));

    private static async Task CreateSchemaAsync(IDbConnection connection, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH(N'dbo.SubscriptionPlanVersionModules', N'PriceMonthly') IS NULL
                ALTER TABLE dbo.SubscriptionPlanVersionModules ADD PriceMonthly DECIMAL(18,2) NULL;
            IF COL_LENGTH(N'dbo.SubscriptionPlanVersionModules', N'PriceYearly') IS NULL
                ALTER TABLE dbo.SubscriptionPlanVersionModules ADD PriceYearly DECIMAL(18,2) NULL;
            IF COL_LENGTH(N'dbo.SubscriptionPlanVersionModules', N'PriceIsPlaceholder') IS NULL
                ALTER TABLE dbo.SubscriptionPlanVersionModules
                    ADD PriceIsPlaceholder BIT NOT NULL CONSTRAINT DF_SubPlanVerModules_Placeholder DEFAULT (0);
            IF COL_LENGTH(N'dbo.SubscriptionPlanVersions', N'PriceIsPlaceholder') IS NULL
                ALTER TABLE dbo.SubscriptionPlanVersions
                    ADD PriceIsPlaceholder BIT NOT NULL CONSTRAINT DF_SubPlanVer_Placeholder DEFAULT (0);

            IF OBJECT_ID(N'dbo.TenantSubscriptionAddOns', N'U') IS NULL
            CREATE TABLE dbo.TenantSubscriptionAddOns (
                Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_TenantSubscriptionAddOns PRIMARY KEY,
                TenantId INT NOT NULL CONSTRAINT FK_TenantSubscriptionAddOns_Tenants REFERENCES dbo.Tenants(Id),
                ModuleCode NVARCHAR(50) NOT NULL,
                PriceMonthly DECIMAL(18,2) NOT NULL,
                PriceYearly DECIMAL(18,2) NULL,
                CurrencyCode NVARCHAR(10) NOT NULL,
                StartsOn DATE NOT NULL,
                EndsOn DATE NULL,
                Status NVARCHAR(20) NOT NULL,
                AddedByUserId INT NULL,
                AddedByName NVARCHAR(200) NULL,
                AddedAtUtc DATETIME2(0) NOT NULL CONSTRAINT DF_TenantSubscriptionAddOns_Added DEFAULT SYSUTCDATETIME(),
                EndedByUserId INT NULL,
                UpdatedAtUtc DATETIME2(0) NULL
            );
            """, cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_TenantSubscriptionAddOns_Active')
                CREATE UNIQUE NONCLUSTERED INDEX UX_TenantSubscriptionAddOns_Active
                ON dbo.TenantSubscriptionAddOns (TenantId, ModuleCode) WHERE Status = N'Active';
            """, cancellationToken: ct));
    }

    // ── What the code used to imply is written down ─────────────────────────────────────────

    private static async Task PinFormerlyImpliedModulesAsync(IDbConnection connection, CancellationToken ct)
    {
        // The product plans below are the only ones without GPS; on a second run they must stay that way.
        var productPlans = ProductPlanSeed.All.Select(p => p.PlanCode).ToArray();

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE pm SET IsAddOn = 0
            FROM SubscriptionPlanVersionModules pm
            INNER JOIN SubscriptionPlanVersions v ON v.Id = pm.PlanVersionId
            WHERE pm.IsAddOn = 1 AND pm.ModuleCode IN @Codes AND v.PlanCode NOT IN @ProductPlans;

            INSERT INTO SubscriptionPlanVersionModules (PlanVersionId, ModuleCode, IsAddOn)
            SELECT v.Id, m.ModuleCode, 0
            FROM SubscriptionPlanVersions v
            CROSS JOIN (SELECT ModuleCode FROM Modules WHERE ModuleCode IN @Codes) m
            WHERE v.PlanCode NOT IN @ProductPlans
              AND NOT EXISTS (
                  SELECT 1 FROM SubscriptionPlanVersionModules x WHERE x.PlanVersionId = v.Id AND x.ModuleCode = m.ModuleCode);
            """, new { Codes = FormerlyImplied, ProductPlans = productPlans }, cancellationToken: ct));

        var plans = (await connection.QueryAsync<(string Code, string? Json)>(new CommandDefinition("""
            SELECT SubscriptionCode AS Code, DefaultModuleCodesJson AS Json
            FROM SubscriptionPlans
            WHERE SubscriptionCode NOT IN @ProductPlans AND DefaultModuleCodesJson IS NOT NULL
            """, new { ProductPlans = productPlans }, cancellationToken: ct))).ToList();
        foreach (var (code, json) in plans)
        {
            var modules = SubscriptionPlanCatalog.ParseModuleCodes(json);
            if (modules.Count == 0 || FormerlyImplied.All(m => modules.Contains(m, StringComparer.OrdinalIgnoreCase))) continue;
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE SubscriptionPlans SET DefaultModuleCodesJson = @Json WHERE SubscriptionCode = @Code",
                new { Code = code, Json = SubscriptionPlanCatalog.SerializeModuleCodes(modules.Union(FormerlyImplied, StringComparer.OrdinalIgnoreCase)) },
                cancellationToken: ct));
        }

        // Switching one of these off never had an effect; left open it would start to have one now.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE SubscriptionOverrides
            SET Status = N'Removed', ClosedAtUtc = SYSUTCDATETIME(),
                ClosedReason = N'Closed when modules became separate products: this module was always on.'
            WHERE Kind = N'RemoveModule' AND Status IN (N'Active', N'Pending') AND [Key] IN @Codes;
            """, new { Codes = FormerlyImplied }, cancellationToken: ct));
    }

    private sealed class CompanyRow
    {
        public int Id { get; set; }
        public int? PlanVersionId { get; set; }
        public string? EnabledModulesJson { get; set; }
    }

    /// <summary>
    /// Module rows of every company that exists now. A company created by the new code already has exactly
    /// the modules of its plan; it is recognised by a product plan and left alone if this runs again.
    /// </summary>
    private static async Task<int> KeepCompanyModulesAsync(IDbConnection connection, CancellationToken ct)
    {
        var companies = (await connection.QueryAsync<CompanyRow>(new CommandDefinition("""
            SELECT t.Id, s.PlanVersionId, t.EnabledModulesJson
            FROM Tenants t
            LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
            LEFT JOIN SubscriptionPlanVersions v ON v.Id = s.PlanVersionId
            WHERE v.PlanCode IS NULL OR v.PlanCode NOT IN @ProductPlans
            ORDER BY t.Id
            """, new { ProductPlans = ProductPlanSeed.All.Select(p => p.PlanCode).ToArray() }, cancellationToken: ct))).ToList();

        var rows = (await connection.QueryAsync<(int TenantId, string ModuleCode)>(new CommandDefinition("""
            SELECT tm.TenantId, m.ModuleCode FROM TenantModules tm INNER JOIN Modules m ON m.Id = tm.ModuleId
            """, cancellationToken: ct))).ToLookup(r => r.TenantId, r => r.ModuleCode);

        var hasFeatures = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID(N'dbo.TenantFeatures', N'U') IS NULL THEN 0 ELSE 1 END", cancellationToken: ct)) == 1;
        var features = (hasFeatures
                ? await connection.QueryAsync<(int TenantId, string FeatureKey)>(new CommandDefinition(
                    "SELECT TenantId, FeatureKey FROM TenantFeatures WHERE COALESCE(IsEnabled, 1) = 1", cancellationToken: ct))
                : [])
            .ToLookup(f => f.TenantId, f => f.FeatureKey);

        var written = 0;
        foreach (var company in companies)
        {
            var have = rows[company.Id].ToHashSet(StringComparer.OrdinalIgnoreCase);
            var wanted = new HashSet<string>(FormerlyImplied, StringComparer.OrdinalIgnoreCase);
            var viaFeature = TenantModuleCatalog.CodesFromLegacyKeys(features[company.Id])
                .Where(c => ImpliedByFeature.Contains(c, StringComparer.OrdinalIgnoreCase) && !have.Contains(c))
                .ToList();

            using var tx = connection.BeginTransaction();
            if (have.Count == 0)
            {
                wanted.UnionWith(company.PlanVersionId is { } versionId
                    ? await PlanAndOverridesAsync(connection, tx, company.Id, versionId, ct)
                    : LegacyOrDefault(company.EnabledModulesJson));
            }

            if (viaFeature.Count > 0)
            {
                // Taken away on purpose by an override: that stays off.
                var removed = (await connection.QueryAsync<string>(new CommandDefinition("""
                    SELECT [Key] FROM SubscriptionOverrides
                    WHERE TenantId = @TenantId AND Kind = N'RemoveModule' AND Status = N'Active'
                    """, new { TenantId = company.Id }, transaction: tx, cancellationToken: ct)))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var code in viaFeature.Where(c => !removed.Contains(c)))
                {
                    wanted.Add(code);
                    if (company.PlanVersionId is { } planVersionId)
                        await KeepAsOverrideAsync(connection, tx, company.Id, planVersionId, code, ct);
                }
            }

            var missing = wanted.Where(c => !have.Contains(c)).ToList();
            foreach (var code in missing)
            {
                written += await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO TenantModules (TenantId, ModuleId)
                    SELECT @TenantId, m.Id FROM Modules m
                    WHERE m.ModuleCode = @Code
                      AND NOT EXISTS (SELECT 1 FROM TenantModules tm WHERE tm.TenantId = @TenantId AND tm.ModuleId = m.Id);
                    """, new { TenantId = company.Id, Code = code }, transaction: tx, cancellationToken: ct));
            }

            if (missing.Count > 0)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE Tenants SET EnabledModulesJson = @Json, UpdatedAt = GETUTCDATE() WHERE Id = @TenantId",
                    new
                    {
                        TenantId = company.Id,
                        Json = TenantModuleCatalog.SerializeLegacyKeys(TenantModuleCatalog.LegacyKeysFromCodes(have.Concat(missing)))
                    }, transaction: tx, cancellationToken: ct));
            }

            tx.Commit();
        }

        return written;
    }

    private static IEnumerable<string> LegacyOrDefault(string? json)
    {
        try
        {
            var keys = string.IsNullOrWhiteSpace(json) ? null : System.Text.Json.JsonSerializer.Deserialize<string[]>(json);
            if (keys is { Length: > 0 }) return TenantModuleCatalog.CodesFromLegacyKeys(keys);
        }
        catch (System.Text.Json.JsonException)
        {
            // Unreadable list: the company was treated as having the defaults.
        }

        return TenantModuleCatalog.DefaultModuleCodes;
    }

    private static async Task<IEnumerable<string>> PlanAndOverridesAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId, int planVersionId, CancellationToken ct)
    {
        return await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT m.ModuleCode FROM (
                SELECT ModuleCode FROM SubscriptionPlanVersionModules WHERE PlanVersionId = @PlanVersionId AND IsAddOn = 0
                UNION
                SELECT [Key] FROM SubscriptionOverrides
                WHERE TenantId = @TenantId AND Kind = N'AddModule' AND Status = N'Active'
                  AND (ExpiresOn IS NULL OR ExpiresOn >= CAST(SYSUTCDATETIME() AS DATE))
            ) m
            WHERE NOT EXISTS (
                SELECT 1 FROM SubscriptionOverrides o
                WHERE o.TenantId = @TenantId AND o.Kind = N'RemoveModule' AND o.Status = N'Active' AND o.[Key] = m.ModuleCode)
            """, new { TenantId = tenantId, PlanVersionId = planVersionId }, transaction: tx, cancellationToken: ct));
    }

    private static Task KeepAsOverrideAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId, int planVersionId, string code, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (
                SELECT 1 FROM SubscriptionPlanVersionModules WHERE PlanVersionId = @PlanVersionId AND ModuleCode = @Code AND IsAddOn = 0)
            AND NOT EXISTS (
                SELECT 1 FROM SubscriptionOverrides
                WHERE TenantId = @TenantId AND [Key] = @Code AND Kind IN (N'AddModule', N'RemoveModule') AND Status IN (N'Active', N'Pending'))
            INSERT INTO SubscriptionOverrides (
                TenantId, Kind, [Key], StartsOn, Status, Reason, RequestedByName, ApprovedByName, ApprovedAtUtc)
            VALUES (@TenantId, N'AddModule', @Code, CAST(SYSUTCDATETIME() AS DATE), N'Active', @Reason,
                    N'System migration', N'System migration', SYSUTCDATETIME());
            """, new { TenantId = tenantId, PlanVersionId = planVersionId, Code = code, Reason = KeptModuleReason },
            transaction: tx, cancellationToken: ct));

    // ── Plans and add-on prices ─────────────────────────────────────────────────────────────

    private static async Task SeedProductPlansAsync(IDbConnection connection, CancellationToken ct)
    {
        foreach (var plan in ProductPlanSeed.All)
        {
            using var tx = connection.BeginTransaction();
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (SELECT 1 FROM SubscriptionPlans WHERE SubscriptionCode = @PlanCode)
                INSERT INTO SubscriptionPlans (
                    SubscriptionCode, DisplayName, Description, PlanType, Status, SortOrder, Visible, GPSEnabled, DefaultModuleCodesJson)
                SELECT @PlanCode, @Name, @Description, N'Standard', N'Active',
                       COALESCE((SELECT MAX(SortOrder) FROM SubscriptionPlans), 0) + 10, 1, 0, @ModulesJson;
                """, new
            {
                plan.PlanCode, plan.Name, plan.Description,
                ModulesJson = SubscriptionPlanCatalog.SerializeModuleCodes(plan.Modules)
            }, transaction: tx, cancellationToken: ct));

            var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM SubscriptionPlanVersions WHERE PlanCode = @PlanCode",
                new { plan.PlanCode }, transaction: tx, cancellationToken: ct));
            if (exists == 0)
            {
                var versionId = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                    INSERT INTO SubscriptionPlanVersions (
                        PlanCode, Version, Status, PricingModel, CurrencyCode, UnitPriceMonthly, PriceYearly, YearlyDiscountPct,
                        OfferMonthly, OfferQuarterly, OfferYearly, MinUnits, TrialDays, AllowSelfUpgrade, PriceIsPlaceholder,
                        ChangeNotes, PublishedAtUtc)
                    VALUES (
                        @PlanCode, 1, @Published, @Flat, @Currency, @PriceMonthly, @PriceYearly, 15,
                        1, 0, 1, 1, 14, 0, 1, @Notes, SYSUTCDATETIME());
                    SELECT CAST(SCOPE_IDENTITY() AS INT);
                    """, new
                {
                    plan.PlanCode, plan.PriceMonthly, plan.PriceYearly,
                    Published = SubscriptionPlanVersionSeed.StatusPublished,
                    Flat = SubscriptionPlanVersionSeed.PricingFlat,
                    Currency = SubscriptionPlanPricing.CurrencyPkr,
                    Notes = ProductPlanSeed.DummyPriceNote
                }, transaction: tx, cancellationToken: ct));

                await connection.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO SubscriptionPlanVersionModules (PlanVersionId, ModuleCode, IsAddOn) VALUES (@VersionId, @Code, 0)",
                    plan.Modules.Select(code => new { VersionId = versionId, Code = code }), transaction: tx, cancellationToken: ct));
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO SubscriptionPlanVersionLimits (PlanVersionId, LimitKey, LimitValue, IsHard, Note)
                    VALUES (@VersionId, @Key, @Value, @IsHard, @Note)
                    """, plan.Limits.Select(l => new { VersionId = versionId, l.Key, l.Value, l.IsHard, l.Note }),
                    transaction: tx, cancellationToken: ct));
            }

            tx.Commit();
        }
    }

    /// <summary>
    /// TravelNexus and Cargo can be bought next to every PKR plan that does not include them. A price
    /// that is already there, and a plan in another currency, are left alone.
    /// </summary>
    private static async Task SeedAddOnPricesAsync(IDbConnection connection, CancellationToken ct)
    {
        foreach (var addOn in ProductPlanSeed.AddOnPrices)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE pm SET PriceMonthly = @PriceMonthly, PriceIsPlaceholder = 1
                FROM SubscriptionPlanVersionModules pm
                INNER JOIN SubscriptionPlanVersions v ON v.Id = pm.PlanVersionId
                WHERE pm.ModuleCode = @ModuleCode AND pm.IsAddOn = 1 AND pm.PriceMonthly IS NULL
                  AND v.CurrencyCode = @Currency AND v.Status <> @Archived;

                INSERT INTO SubscriptionPlanVersionModules (PlanVersionId, ModuleCode, IsAddOn, PriceMonthly, PriceIsPlaceholder)
                SELECT v.Id, @ModuleCode, 1, @PriceMonthly, 1
                FROM SubscriptionPlanVersions v
                WHERE v.CurrencyCode = @Currency AND v.Status <> @Archived
                  AND NOT EXISTS (
                      SELECT 1 FROM SubscriptionPlanVersionModules x WHERE x.PlanVersionId = v.Id AND x.ModuleCode = @ModuleCode);
                """, new
            {
                addOn.ModuleCode, addOn.PriceMonthly,
                Currency = SubscriptionPlanPricing.CurrencyPkr,
                Archived = SubscriptionPlanVersionSeed.StatusArchived
            }, cancellationToken: ct));
        }
    }

    /// <summary>Cargo permissions had no module, so they passed for a company without Cargo.</summary>
    private static Task MapCargoPermissionsAsync(IDbConnection connection, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH(N'dbo.Permissions', N'ModuleKey') IS NOT NULL
                UPDATE Permissions SET ModuleKey = @Cargo WHERE PermissionCode IN @Codes AND (ModuleKey IS NULL OR ModuleKey = N'');
            """, new { Cargo = TenantModuleCatalog.CargoClearanceModuleCode, Codes = CargoClearancePermissions.All },
            cancellationToken: ct));
}
