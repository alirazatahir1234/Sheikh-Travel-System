using Dapper;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionAction;
using SheikhTravelSystem.Application.Features.Tenants;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;
using Xunit;

namespace SheikhTravelSystem.Tests.Subscriptions.LiveSql;

/// <summary>
/// GPS, TravelNexus and Cargo sold separately, on a real SQL Server: three companies are created through
/// Add Company, each with one product, and each must have that product and none of the others. Then a GPS
/// company buys TravelNexus next to its plan, and the migration is run again over companies of the old kind.
/// Skipped without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class ModuleSeparationLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private const string Travel = TenantModuleCatalog.TravelAgencyModuleCode;
    private const string Cargo = TenantModuleCatalog.CargoClearanceModuleCode;

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    private async Task<(int TenantId, int AdminId)> AddCompanyAsync(string planCode, int devices = 1, string[]? modules = null)
    {
        var slug = Unique("mod");
        int tenantId;
        using (var session = fixture.Open(fixture.A))
        {
            tenantId = (await session.Ok(new ProvisionTenantCommand
            {
                Name = $"Module test {slug}", Slug = slug, PlanCode = planCode, PlanName = planCode, MaxGpsDevices = devices, ModuleCodes = modules,
                MaxUsers = null, MaxVehicles = null, MaxDrivers = null, MaxBranches = null, BillingCycle = "Monthly",
                AdminFullName = "Module Admin", AdminEmail = $"{slug}@live-sql.example", AdminPassword = "Live-Sql-Pass-1!",
                Country = "Pakistan", CurrencyCode = "PKR", TimeZone = "Asia/Karachi"
            })).TenantId;
        }

        await using var db = fixture.OpenDb();
        return (tenantId, await db.ExecuteScalarAsync<int>("SELECT TOP 1 Id FROM Users WHERE TenantId = @T ORDER BY Id", new { T = tenantId }));
    }

    private async Task<string[]> ModuleRowsAsync(int tenantId)
    {
        await using var db = fixture.OpenDb();
        return (await db.QueryAsync<string>(
            "SELECT m.ModuleCode FROM TenantModules tm JOIN Modules m ON m.Id = tm.ModuleId WHERE tm.TenantId = @T", new { T = tenantId })).ToArray();
    }

    private async Task<IReadOnlyList<string>> PermissionsAsync((int TenantId, int AdminId) company)
    {
        using var session = fixture.Open(company.TenantId, company.AdminId);
        return (await session.Get<IPermissionEngine>().EvaluateAsync(company.AdminId, company.TenantId)).PermissionCodes;
    }

    private async Task<SubscriptionState> StateAsync(int tenantId)
    {
        using var session = fixture.Open(fixture.A);
        return (await session.Get<ISubscriptionRepository>().GetStateAsync(tenantId))!;
    }

    [TravelLiveSqlFact]
    public async Task A_travel_or_cargo_company_gets_its_product_and_no_gps()
    {
        await CheckProductCompanyAsync(ProductPlanSeed.TravelStarter, Travel, "Travel.", 8_000m);
        await CheckProductCompanyAsync(ProductPlanSeed.TravelPro, Travel, "Travel.", 20_000m);
        await CheckProductCompanyAsync(ProductPlanSeed.CargoStarter, Cargo, "Cargo.", 10_000m);
        await CheckProductCompanyAsync(ProductPlanSeed.CargoPro, Cargo, "Cargo.", 25_000m);
    }

    private async Task CheckProductCompanyAsync(string plan, string module, string permission, decimal monthly)
    {
        var company = await AddCompanyAsync(plan);

        (await ModuleRowsAsync(company.TenantId)).Should().BeEquivalentTo("DASHBOARD", "ACCESS", module);

        var state = await StateAsync(company.TenantId);
        state.PlanCode.Should().Be(plan, "the chosen plan is kept, not replaced by the default one");
        state.RecurringAmount.Should().Be(monthly);
        state.AddOns.Should().BeEmpty();

        var permissions = await PermissionsAsync(company);
        permissions.Should().Contain(p => p.StartsWith(permission));
        permissions.Should().Contain(PlatformPermissions.UsersView);
        permissions.Should().NotContain(p => p.StartsWith("Vehicle.") || p.StartsWith("Driver.") || p.StartsWith("Trip.")
            || p.StartsWith("Guardian.") || p.StartsWith("Fuel.") || p.StartsWith("GPS.", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith(module == Travel ? "Cargo." : "Travel."));

        using var session = fixture.Open(company.TenantId, company.AdminId);
        var entitlements = (await session.Get<IEntitlementService>().GetAsync(company.TenantId))!;
        entitlements.LicensedModules.Should().BeEquivalentTo("DASHBOARD", "ACCESS", module);
        entitlements.IsLicensed("GPS").Should().BeFalse();
        entitlements.IsLicensed("FLEET").Should().BeFalse();
    }

    [TravelLiveSqlFact]
    public async Task A_gps_company_gets_the_whole_gps_side_and_neither_travel_nor_cargo()
    {
        var company = await AddCompanyAsync("PRO", devices: 10);

        var rows = await ModuleRowsAsync(company.TenantId);
        rows.Should().Contain(["DASHBOARD", "ACCESS", "FLEET", "GPS", "ALERTS"]).And.NotContain([Travel, Cargo]);

        var permissions = await PermissionsAsync(company);
        permissions.Should().Contain([AnalyticsPermissions.GpsView, FleetPermissions.VehicleView]);
        permissions.Should().NotContain(p => p.StartsWith("Travel.") || p.StartsWith("Cargo."));
    }

    [TravelLiveSqlFact]
    public async Task A_gps_company_buys_travelnexus_next_to_its_plan_and_ends_it_again()
    {
        var company = await AddCompanyAsync("PRO", devices: 10);
        var neighbour = await AddCompanyAsync("PRO", devices: 10);
        var planOnly = (await StateAsync(company.TenantId)).RecurringAmount;

        using (var staff = fixture.Open(fixture.A))
        {
            // The dry run shows the change and stores nothing.
            await staff.Ok(new SubscriptionActionCommand(company.TenantId, SubscriptionActionKind.AddPaidModule, "", null, Preview: true, ModuleCode: Travel));
        }
        (await StateAsync(company.TenantId)).AddOns.Should().BeEmpty();

        using (var staff = fixture.Open(fixture.A))
            await staff.Ok(new SubscriptionActionCommand(company.TenantId, SubscriptionActionKind.AddPaidModule, "Customer bought it", null, ModuleCode: Travel));

        var state = await StateAsync(company.TenantId);
        state.AddOns.Should().ContainSingle(a => a.ModuleCode == Travel && a.PriceMonthly == 6_000m);
        state.RecurringAmount.Should().Be(planOnly + 6_000m);
        (await ModuleRowsAsync(company.TenantId)).Should().Contain([Travel, "GPS"]);
        (await PermissionsAsync(company)).Should().Contain(p => p.StartsWith("Travel."));

        // The neighbour's subscription, modules and invoices are its own.
        (await StateAsync(neighbour.TenantId)).AddOns.Should().BeEmpty();
        (await ModuleRowsAsync(neighbour.TenantId)).Should().NotContain(Travel);

        // Activated by staff: the first invoice is for the plan and the module, one line each.
        using (var staff = fixture.Open(fixture.A))
            await staff.Ok(new SubscriptionActionCommand(company.TenantId, SubscriptionActionKind.Activate, "Contract signed", null));
        await using (var db = fixture.OpenDb())
        {
            var invoice = await db.QuerySingleAsync<(int Id, decimal Amount)>(
                "SELECT TOP 1 Id, Amount FROM TenantInvoices WHERE TenantId = @T ORDER BY Id DESC", new { T = company.TenantId });
            invoice.Amount.Should().Be(planOnly + 6_000m);
        }

        using (var staff = fixture.Open(fixture.A))
            await staff.Ok(new SubscriptionActionCommand(company.TenantId, SubscriptionActionKind.EndPaidModule, "Not needed", null, ModuleCode: Travel));
        var ending = await StateAsync(company.TenantId);
        ending.AddOns.Single().EndsOn.Should().NotBeNull("it works until the paid period is over");
        ending.RecurringAmount.Should().Be(planOnly);
        (await ModuleRowsAsync(company.TenantId)).Should().Contain(Travel);
    }

    [TravelLiveSqlFact]
    public async Task The_plan_list_for_add_company_says_what_is_flat_what_is_dummy_and_what_can_be_added()
    {
        using var session = fixture.Open(fixture.A);
        var plans = await session.Ok(new GetPublishedPlansQuery());

        var travel = plans.Single(p => p.PlanCode == ProductPlanSeed.TravelStarter);
        travel.PricingModel.Should().Be(SubscriptionPlanVersionSeed.PricingFlat);
        travel.PriceIsPlaceholder.Should().BeTrue();
        travel.DefaultModuleCodes.Should().NotContain("GPS");

        var pro = plans.Single(p => p.PlanCode == "PRO");
        pro.PricingModel.Should().Be(SubscriptionPlanVersionSeed.PricingPerUnit);
        pro.DefaultModuleCodes.Should().Contain("GPS").And.NotContain([Travel, Cargo]);
        pro.AddOnPrices.Select(p => p.ModuleCode).Should().Contain([Travel, Cargo]);
    }

    [TravelLiveSqlFact]
    public async Task Running_the_migration_again_keeps_gps_for_old_companies_and_gives_none_to_travel_only_ones()
    {
        // Old companies as the code used to leave them: one without any module row, one with a row set lacking GPS and an enabled feature.
        var bare = await fixture.CreateTenantAsync(Unique("old-bare"), enableTravel: false);
        var partial = await fixture.CreateTenantAsync(Unique("old-part"), enableTravel: false);
        var travelOnly = await AddCompanyAsync(ProductPlanSeed.TravelStarter);
        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("""
                INSERT INTO TenantModules (TenantId, ModuleId) SELECT @T, Id FROM Modules WHERE ModuleCode IN (N'DASHBOARD', N'FLEET');
                """, new { T = partial.TenantId });

        await ModuleSeparationMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        var first = await SnapshotAsync();
        await ModuleSeparationMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        (await SnapshotAsync()).Should().Be(first, "a second run changes nothing");

        (await ModuleRowsAsync(bare.TenantId)).Should().Contain(["GPS", "FLEET", "DASHBOARD", "ACCESS"]);
        (await ModuleRowsAsync(partial.TenantId)).Should().Contain(["GPS", "FLEET", "DASHBOARD", "ACCESS"]);
        (await ModuleRowsAsync(travelOnly.TenantId)).Should().BeEquivalentTo("DASHBOARD", "ACCESS", Travel);

        await using var check = fixture.OpenDb();
        (await check.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM SubscriptionPlanVersions v
            WHERE v.PlanCode IN (N'STARTER', N'PRO', N'ENTERPRISE')
              AND EXISTS (SELECT 1 FROM SubscriptionPlanVersionModules m
                          WHERE m.PlanVersionId = v.Id AND m.IsAddOn = 0 AND m.ModuleCode IN (N'TRAVEL_AGENCY', N'CARGO_CLEARANCE'))
            """)).Should().Be(0, "a GPS plan does not include the other products");
    }

    private async Task<(int, int, int, int, int)> SnapshotAsync()
    {
        await using var db = fixture.OpenDb();
        return await db.QuerySingleAsync<(int, int, int, int, int)>("""
            SELECT (SELECT COUNT(*) FROM TenantModules), (SELECT COUNT(*) FROM SubscriptionPlanVersionModules),
                   (SELECT COUNT(*) FROM SubscriptionPlanVersions), (SELECT COUNT(*) FROM SubscriptionPlans),
                   (SELECT COUNT(*) FROM SubscriptionOverrides)
            """);
    }
}
