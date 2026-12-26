using FluentAssertions;
using Moq;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Infrastructure.Services.Subscriptions;
using SheikhTravelSystem.Tests.Subscriptions;

namespace SheikhTravelSystem.Tests.Platform;

/// <summary>
/// Grant-on-enable / revoke-on-disable: the administrator roles of a company receive an opt-in module's
/// permissions exactly when that module is switched on, and every role of the company loses them when it is
/// switched off.
/// </summary>
public class ModulePermissionGrantTests
{
    private const int Tenant = 42;

    private readonly Mock<IPlatformRepository> _platform = new();
    private readonly Mock<IPlatformScope> _scope = new();
    private readonly Mock<ITenantModuleService> _modules = new();
    private readonly Mock<ITenantRoleSeedService> _roles = new();
    private readonly Mock<IAuditService> _audit = new();

    public ModulePermissionGrantTests()
    {
        _platform.Setup(p => p.EnsureTenantExistsAsync(Tenant, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
    }

    private static string AnotherToggleableModule()
        => ModuleRegistrySeed.All.First(e => ModuleRegistrySeed.IsToggleable(e)
                                             && !ModulePermissionGrants.Modules.Contains(e.Code, StringComparer.OrdinalIgnoreCase)).Code;

    // ── The map ─────────────────────────────────────────────────────────────

    [Fact]
    public void Grant_map_covers_exactly_the_opt_in_modules_outside_the_role_templates()
    {
        ModulePermissionGrants.Modules.Should().BeEquivalentTo([
            TenantModuleCatalog.TravelAgencyModuleCode, TenantModuleCatalog.RentalModuleCode, TenantModuleCatalog.CargoClearanceModuleCode]);
        ModulePermissionGrants.PermissionsFor(TenantModuleCatalog.TravelAgencyModuleCode).Should().BeEquivalentTo(TravelPermissions.All);
        ModulePermissionGrants.PermissionsFor(TenantModuleCatalog.RentalModuleCode).Should().BeEquivalentTo(RentalPermissions.All);
        ModulePermissionGrants.PermissionsFor(TenantModuleCatalog.CargoClearanceModuleCode).Should()
            .BeEquivalentTo([.. CargoClearancePermissions.All, .. CargoTransportPermissions.All]);
        ModulePermissionGrants.PermissionsFor("FLEET").Should().BeEmpty();
        ModulePermissionGrants.Roles.Should().BeEquivalentTo(["TENANT_ADMIN", "OWNER"]);
    }

    [Fact]
    public void Every_granted_permission_is_registered_and_belongs_to_its_module()
    {
        foreach (var module in ModulePermissionGrants.Modules)
        {
            foreach (var code in ModulePermissionGrants.PermissionsFor(module))
            {
                PermissionRegistrySeed.All.Should().Contain(e => e.PermissionCode == code, $"{code} must be a registered permission");
                PermissionRegistrySeed.InferHierarchy(code).ModuleKey.Should().Be(module, $"{code} must map to {module}");
            }
        }

        // The templates stay free of opt-in module permissions (PermissionEngineTests rely on this).
        foreach (var (_, permissions) in TenantRolePermissionTemplates.StandardRoles)
            permissions.Should().NotContain(p => ModulePermissionGrants.Modules.Any(m => ModulePermissionGrants.PermissionsFor(m).Contains(p)));
    }

    [Fact]
    public void Newly_enabled_is_the_difference_restricted_to_modules_with_a_grant()
    {
        var before = new[] { "FLEET", "GPS" };
        var after = new[] { "FLEET", "GPS", TenantModuleCatalog.TravelAgencyModuleCode, AnotherToggleableModule() };

        ModulePermissionGrants.NewlyEnabled(before, after).Should().BeEquivalentTo([TenantModuleCatalog.TravelAgencyModuleCode]);
        ModulePermissionGrants.NewlyEnabled(after, after).Should().BeEmpty();
        ModulePermissionGrants.NewlyEnabled(after, before).Should().BeEmpty("disabling never produces a grant");
        ModulePermissionGrants.NewlyEnabled([], ["travel_agency"]).Should().ContainSingle("module codes compare case-insensitively");
        ModulePermissionGrants.CodesFor([TenantModuleCatalog.TravelAgencyModuleCode, TenantModuleCatalog.RentalModuleCode])
            .Should().BeEquivalentTo(TravelPermissions.All.Concat(RentalPermissions.All));
    }

    [Fact]
    public void Newly_disabled_is_the_reverse_difference_and_revokes_only_codes_no_enabled_module_still_grants()
    {
        var before = new[] { "FLEET", TenantModuleCatalog.CargoClearanceModuleCode, TenantModuleCatalog.RentalModuleCode };
        var after = new[] { "FLEET", TenantModuleCatalog.RentalModuleCode };

        ModulePermissionGrants.NewlyDisabled(before, after).Should().BeEquivalentTo([TenantModuleCatalog.CargoClearanceModuleCode]);
        ModulePermissionGrants.NewlyDisabled(after, before).Should().BeEmpty("enabling never revokes");
        ModulePermissionGrants.NewlyDisabled(["FLEET", "GPS"], ["GPS"]).Should().BeEmpty("modules without a grant are ignored");

        ModulePermissionGrants.CodesToRevoke([TenantModuleCatalog.CargoClearanceModuleCode], after)
            .Should().BeEquivalentTo([.. CargoClearancePermissions.All, .. CargoTransportPermissions.All]);
        ModulePermissionGrants.CodesToRevoke([TenantModuleCatalog.CargoClearanceModuleCode], [TenantModuleCatalog.CargoClearanceModuleCode])
            .Should().BeEmpty("a code still granted by an enabled module is kept");
    }

    // ── SubscriptionModuleSync ──────────────────────────────────────────────
    // A company's modules are its plan plus overrides. The module rows are written from that in
    // one place, and that place is where the grant-on-enable rule now runs.

    private static readonly string[] PlanModules = ["DASHBOARD", "FLEET", "GPS", "CRM"];

    private readonly Mock<ISubscriptionRepository> _subscriptions = new();

    private SubscriptionModuleSync Sync() => new(_subscriptions.Object, _platform.Object, _modules.Object, _roles.Object, _audit.Object);

    private void Licensed(params OverrideRecord[] overrides)
    {
        var state = SubscriptionDecisionsTests.State(SubscriptionStatus.Active, dueOn: null) with { TenantId = Tenant };
        _subscriptions.Setup(r => r.GetEntitlementDataAsync(Tenant, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EntitlementData(
                state, PlanModules.Select(m => new PlanModuleRecord(m, false)).ToList(), [], overrides,
                new UsageCounts(0, 0, 0, 0, 0), null, null, 0m, null));
    }

    private static OverrideRecord Override(string kind, string module)
        => new(1, Tenant, kind, module, null, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1), null,
            OverrideRecord.StatusActive, "test", 1, "Admin", DateTime.UtcNow, 1, "Admin", DateTime.UtcNow);

    private static IReadOnlyList<string> Rows(params string[] modules)
        => ModuleRegistrySeed.ExpandToggleableWithDependencies(modules.Concat(TenantModuleCatalog.CoreModuleCodes));

    [Fact]
    public async Task Enabling_TravelNexus_grants_its_permissions_once_and_only_for_the_new_module()
    {
        Licensed(Override(OverrideRecord.KindAddModule, TenantModuleCatalog.TravelAgencyModuleCode));
        _platform.Setup(p => p.GetTenantModuleCodesOrderedAsync(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Rows(PlanModules));

        await Sync().SyncAsync(Tenant);

        _platform.Verify(p => p.ReplaceTenantModulesAsync(Tenant,
            It.Is<IReadOnlyList<string>>(l => l.Contains(TenantModuleCatalog.TravelAgencyModuleCode) && l.Contains("FLEET")), It.IsAny<CancellationToken>()), Times.Once);
        _modules.Verify(m => m.SyncLegacyJsonAsync(Tenant, It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Once);
        _roles.Verify(r => r.GrantModulePermissionsAsync(Tenant,
            It.Is<IReadOnlyCollection<string>>(m => m.Count == 1 && m.Contains(TenantModuleCatalog.TravelAgencyModuleCode)), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_sync_that_finds_the_module_rows_already_right_writes_and_grants_nothing()
    {
        Licensed(Override(OverrideRecord.KindAddModule, TenantModuleCatalog.TravelAgencyModuleCode));
        _platform.Setup(p => p.GetTenantModuleCodesOrderedAsync(Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Rows([.. PlanModules, TenantModuleCatalog.TravelAgencyModuleCode]));

        await Sync().SyncAsync(Tenant);

        _platform.Verify(p => p.ReplaceTenantModulesAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
        _roles.Verify(r => r.GrantModulePermissionsAsync(It.IsAny<int>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Disabling_TravelNexus_revokes_its_permissions_from_the_company_and_grants_nothing()
    {
        Licensed(); // the override that added it has ended
        _platform.Setup(p => p.GetTenantModuleCodesOrderedAsync(Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Rows([.. PlanModules, TenantModuleCatalog.TravelAgencyModuleCode]));
        _roles.Setup(r => r.RevokePermissionsAsync(Tenant, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(4);

        await Sync().SyncAsync(Tenant);

        _platform.Verify(p => p.ReplaceTenantModulesAsync(Tenant,
            It.Is<IReadOnlyList<string>>(l => !l.Contains(TenantModuleCatalog.TravelAgencyModuleCode)), It.IsAny<CancellationToken>()), Times.Once);
        _roles.Verify(r => r.GrantModulePermissionsAsync(It.IsAny<int>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()), Times.Never);
        _roles.Verify(r => r.RevokePermissionsAsync(Tenant,
            It.Is<IReadOnlyCollection<string>>(c => c.Count == TravelPermissions.All.Length && c.All(TravelPermissions.All.Contains)),
            It.IsAny<CancellationToken>()), Times.Once);
        _audit.Verify(a => a.LogAsync("ModulePermissionsRevoked", "Tenant", Tenant, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Enabling_a_module_revokes_nothing()
    {
        Licensed(Override(OverrideRecord.KindAddModule, TenantModuleCatalog.CargoClearanceModuleCode));
        _platform.Setup(p => p.GetTenantModuleCodesOrderedAsync(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Rows(PlanModules));

        await Sync().SyncAsync(Tenant);

        _roles.Verify(r => r.GrantModulePermissionsAsync(Tenant,
            It.Is<IReadOnlyCollection<string>>(m => m.Contains(TenantModuleCatalog.CargoClearanceModuleCode)), It.IsAny<CancellationToken>()), Times.Once);
        _roles.Verify(r => r.RevokePermissionsAsync(It.IsAny<int>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Cargo_is_in_no_subscription_plan_by_default()
    {
        foreach (var plan in SubscriptionPlanCatalog.All)
            plan.DefaultModuleCodes.Should().NotContain(TenantModuleCatalog.CargoClearanceModuleCode, $"{plan.SubscriptionCode} must not include Cargo");
    }

    [Fact]
    public async Task A_plan_module_switched_off_for_the_company_is_left_out_of_its_module_rows()
    {
        Licensed(Override(OverrideRecord.KindRemoveModule, "CRM"));
        _platform.Setup(p => p.GetTenantModuleCodesOrderedAsync(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Rows(PlanModules));

        await Sync().SyncAsync(Tenant);

        _platform.Verify(p => p.ReplaceTenantModulesAsync(Tenant,
            It.Is<IReadOnlyList<string>>(l => !l.Contains("CRM") && l.Contains("FLEET")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_company_without_a_managed_subscription_is_left_alone()
    {
        _subscriptions.Setup(r => r.GetEntitlementDataAsync(Tenant, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EntitlementData?)null);

        await Sync().SyncAsync(Tenant);

        _platform.Verify(p => p.ReplaceTenantModulesAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
