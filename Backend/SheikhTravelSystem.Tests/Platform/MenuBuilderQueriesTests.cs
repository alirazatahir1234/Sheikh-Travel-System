using FluentAssertions;
using SheikhTravelSystem.Application.Features.Platform;
using Xunit;

namespace SheikhTravelSystem.Tests.Platform;

public class MenuBuilderQueriesTests
{
    [Fact]
    public void IsNavModuleEnabled_travel_fleet_operations_when_bookings_routes_or_trips()
    {
        MenuBuilderQueries.IsNavModuleEnabled("travel-fleet-operations", ["routes"]).Should().BeTrue();
        MenuBuilderQueries.IsNavModuleEnabled("travel-fleet-operations", ["trips"]).Should().BeTrue();
        MenuBuilderQueries.IsNavModuleEnabled("travel-fleet-operations", ["bookings"]).Should().BeTrue();
    }

    [Fact]
    public void IsNavModuleEnabled_analytics_when_reports_audit_or_gps_tracking()
    {
        MenuBuilderQueries.IsNavModuleEnabled("analytics", ["reports"]).Should().BeTrue();
        MenuBuilderQueries.IsNavModuleEnabled("analytics", ["audit-logs"]).Should().BeTrue();
        MenuBuilderQueries.IsNavModuleEnabled("analytics", ["gps-tracking"]).Should().BeTrue();
        MenuBuilderQueries.IsNavModuleEnabled("analytics", ["vehicles"]).Should().BeFalse();
    }

    [Fact]
    public void BuildUserMenu_includes_driver_performance_under_analytics_for_gps_entitlement()
    {
        var modules = new List<MenuBuilderQueries.ModuleRow>
        {
            new(1, "Analytics", "analytics", "bar_chart", 40, true, "Analytics", null, true)
        };
        var menus = new List<MenuBuilderQueries.MenuRow>
        {
            new(1, 1, null, "Driver Performance", "/gps-tracking/driver-performance", "speed", "GPS.View",
                6, true, "Driver Performance", null, "Analytics", true, "gps-tracking", "GPS", false)
        };

        var allowed = MenuBuilderQueries.BuildUserMenu(
            modules,
            menus,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "GPS.View" },
            ["gps-tracking"],
            new Dictionary<string, bool>(),
            grantFullCatalog: false);

        allowed.Should().ContainSingle()
            .Which.Items.Should().ContainSingle(i => i.Route == "/gps-tracking/driver-performance");
    }

    [Fact]
    public void IsMenuItemEnabledByModule_vehicle_view_requires_fleet_entitlement()
    {
        MenuBuilderQueries.IsMenuItemEnabledByModule("Vehicle.View", ["vehicles"], "FLEET").Should().BeTrue();
        MenuBuilderQueries.IsMenuItemEnabledByModule("Vehicle.View", ["routes"], "FLEET").Should().BeFalse();
    }

    [Fact]
    public void IsMenuItemEnabledByModule_travel_permissions_require_legacy_keys()
    {
        MenuBuilderQueries.IsMenuItemEnabledByModule("Booking.View", ["routes"], null).Should().BeFalse();
        MenuBuilderQueries.IsMenuItemEnabledByModule("Trip.View", ["routes"], null).Should().BeFalse();
        MenuBuilderQueries.IsMenuItemEnabledByModule("Route.View", ["routes"], null).Should().BeTrue();

        MenuBuilderQueries.IsMenuItemEnabledByModule("Booking.View", ["bookings"], null).Should().BeTrue();
        MenuBuilderQueries.IsMenuItemEnabledByModule("Trip.View", ["trips"], null).Should().BeTrue();
        MenuBuilderQueries.IsMenuItemEnabledByModule("Booking.View", ["trips"], null).Should().BeTrue();
    }

    [Fact]
    public void BuildUserMenu_grantFullCatalog_includes_Platform_Tenants_without_permission_set()
    {
        var modules = new List<MenuBuilderQueries.ModuleRow>
        {
            new(1, "Organization", "organization", "corporate_fare", 10, true, "Organization", null, true)
        };
        var menus = new List<MenuBuilderQueries.MenuRow>
        {
            new(1, 1, null, "Companies", "/platform/tenants", "business", "Platform.Tenants.View",
                10, true, "Companies", null, null, true, null, null, false)
        };

        var denied = MenuBuilderQueries.BuildUserMenu(
            modules, menus, new HashSet<string>(), ["organization", "platform"],
            new Dictionary<string, bool>(), grantFullCatalog: false);
        denied.Should().BeEmpty();

        var allowed = MenuBuilderQueries.BuildUserMenu(
            modules, menus, new HashSet<string>(), ["organization", "platform"],
            new Dictionary<string, bool>(), grantFullCatalog: true);
        allowed.Should().ContainSingle()
            .Which.Items.Should().ContainSingle(i => i.Route == "/platform/tenants");
    }

    /// <summary>No built-in workspace lists the cargo module, so without its exception owners and dispatchers never see it.</summary>
    [Theory]
    [InlineData("DISPATCHER", true, new[] { "/cargo" })]
    [InlineData("ACCOUNTANT", true, new[] { "/cargo" })]
    [InlineData("OWNER", true, new[] { "/cargo", "/cargo-clearance" })]
    [InlineData("OWNER", false, new string[0])]
    public void Bilties_show_in_every_workspace_when_the_company_has_cargo_and_the_role_may_see_them(string role, bool companyHasCargo, string[] expected)
    {
        var modules = new List<MenuBuilderQueries.ModuleRow> { new(17, "Cargo", "cargo-clearance", "box", 60, true, "Cargo & Customs", null, true) };
        var menus = new List<MenuBuilderQueries.MenuRow>
        {
            new(1, 17, null, "Bilties", "/cargo", "box", "Cargo.Consignments.View", 1, true, "Bilties", null, null, true, null, "CARGO_CLEARANCE", false),
            new(2, 17, null, "Cargo Dashboard", "/cargo-clearance", "box", "Cargo.View", 2, true, "Cargo Dashboard", null, null, true, null, "CARGO_CLEARANCE", false),
        };
        string[] enabled = companyHasCargo ? ["dashboard", "cargo-clearance"] : ["dashboard"];

        var menu = MenuBuilderQueries.BuildUserMenu(
            modules, menus, role == "OWNER" ? ["Cargo.Consignments.View", "Cargo.View"] : new HashSet<string> { "Cargo.Consignments.View" }, enabled,
            new Dictionary<string, bool>(), workspaceModuleKeys: ["operations", "fleet", "dashboard"]);

        MenuBuilderQueries.FilterByPrimaryRole(menu, role).SelectMany(m => m.Items).Select(i => i.Route).Should().BeEquivalentTo(expected);
    }

    [Fact]
    public void BuildUserMenu_omits_alerts_sidebar_module_and_route_even_when_visible_in_db()
    {
        var modules = new List<MenuBuilderQueries.ModuleRow>
        {
            new(1, "Alerts", "alerts", "notifications_active", 35, true, "Alerts", "Fleet alert events and rules", true),
            new(2, "Fleet Tracking", "gps-tracking", "gps_fixed", 30, true, "Fleet Tracking", null, true)
        };
        var menus = new List<MenuBuilderQueries.MenuRow>
        {
            new(1, 1, null, "Alerts", "/gps-tracking/alerts", "notifications_active", "Gps.AlertView",
                10, true, "Alerts", null, "Alerts", true, null, "ALERTS", true),
            new(2, 2, null, "Alerts", "/gps-tracking/alerts", "notifications_active", "Gps.AlertView",
                11, true, "Alerts", null, "Alerts", true, null, "ALERTS", true),
            new(3, 2, null, "Live Map", "/gps-tracking/live", "my_location", "GPS.View",
                1, true, "Live Map", null, "GPS", true, null, "GPS", true)
        };

        var result = MenuBuilderQueries.BuildUserMenu(
            modules,
            menus,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Gps.AlertView", "GPS.View" },
            ["gps-tracking", "alerts"],
            new Dictionary<string, bool>(),
            grantFullCatalog: true);

        result.Should().ContainSingle()
            .Which.Id.Should().Be("gps-tracking");
        result[0].Items.Should().ContainSingle(i => i.Route == "/gps-tracking/live");
    }

    [Fact]
    public void RemoveAlertsSidebarMenuMigration_runs_after_AlertsMenuMigration_and_before_FleetAssignmentRepair()
    {
        var names = SheikhTravelSystem.Infrastructure.Persistence.Migrations.DatabaseMigrationRegistry.All
            .Select(m => m.Name)
            .ToList();

        var seedIndex = names.IndexOf("AlertsMenuMigration");
        var removeIndex = names.IndexOf("RemoveAlertsSidebarMenuMigration");
        var repairIndex = names.IndexOf("FleetAssignmentRepairMigration");

        seedIndex.Should().BeGreaterThanOrEqualTo(0);
        removeIndex.Should().BeGreaterThan(seedIndex);
        repairIndex.Should().BeGreaterThan(removeIndex);
    }

    [Fact]
    public void SyncGpsDeviceManageAndMenuMigration_runs_before_FleetAssignmentRepair()
    {
        var names = SheikhTravelSystem.Infrastructure.Persistence.Migrations.DatabaseMigrationRegistry.All
            .Select(m => m.Name)
            .ToList();

        var syncIndex = names.IndexOf("SyncGpsDeviceManageAndMenuMigration");
        var repairIndex = names.IndexOf("FleetAssignmentRepairMigration");

        syncIndex.Should().BeGreaterThanOrEqualTo(0);
        repairIndex.Should().BeGreaterThan(syncIndex);
    }

    // ── Products sold without GPS ───────────────────────────────────────────────────────────

    private static readonly List<MenuBuilderQueries.ModuleRow> ProductModules =
    [
        new(1, "Dashboard", "dashboard", "dashboard", 1, false, null, null, true),
        new(2, "Fleet", "fleet", "local_shipping", 10, true, null, null, true),
        new(3, "Fleet Tracking", "gps_tracking", "my_location", 20, true, null, null, true),
        new(4, "TravelNexus", "travel-nexus", "flight_takeoff", 30, true, null, null, true),
        new(5, "Cargo", "cargo-clearance", "inventory_2", 40, true, null, null, true),
        new(6, "Access Control", "access_control", "admin_panel_settings", 50, true, null, null, true)
    ];

    private static readonly List<MenuBuilderQueries.MenuRow> ProductMenus =
    [
        Row(1, 1, "Dashboard", "/dashboard", "Platform.Dashboard.View", "DASHBOARD"),
        Row(2, 2, "Vehicles", "/vehicles", "Vehicle.View", "FLEET"),
        Row(3, 3, "Live Map", "/gps-tracking/live", "GPS.View", "GPS"),
        Row(4, 4, "Invoices & Payments", "/travel/finance", "Travel.Finance.View", "TRAVEL_AGENCY"),
        Row(5, 5, "Shipments", "/cargo-clearance/shipments", "Cargo.View", "CARGO_CLEARANCE"),
        Row(6, 6, "Users", "/users", "Platform.Users.View", "ACCESS"),
        Row(7, 6, "Allowance Rules", "/driver-allowance-rules", "Platform.Roles.Manage", "ACCESS")
    ];

    private static MenuBuilderQueries.MenuRow Row(int id, int moduleId, string name, string route, string permission, string moduleKey)
        => new(id, moduleId, null, name, route, "circle", permission, id, true, null, null, null, true, null, moduleKey, false);

    /// <summary>The menu as GetUserMenuQuery builds it for an operational user: workspace focus, then the role's domain.</summary>
    private static List<string> RoutesFor(string role, string[] permissions, string[] enabled, string[] workspaceKeys)
    {
        var menu = MenuBuilderQueries.BuildUserMenu(ProductModules, ProductMenus,
            permissions.ToHashSet(StringComparer.OrdinalIgnoreCase), enabled, new Dictionary<string, bool>(), workspaceKeys);
        return MenuBuilderQueries.FilterByPrimaryRole(menu, role).SelectMany(m => m.Items).Select(i => i.Route).ToList();
    }

    [Theory]
    [InlineData("ACCOUNTANT")]
    [InlineData("DISPATCHER")]
    [InlineData("FLEET_MANAGER")]
    [InlineData("TENANT_ADMIN")]
    public void A_travel_company_sees_TravelNexus_and_no_fleet_whatever_the_role_is_called(string role)
    {
        var routes = RoutesFor(role, ["Travel.Finance.View", "GPS.View", "Vehicle.View", "Cargo.View"],
            ["dashboard", "users", "travel-agency"], ["finance", "analytics", "dashboard"]);

        routes.Should().Equal("/travel/finance");
    }

    [Fact]
    public void A_cargo_company_sees_Cargo_only()
        => RoutesFor("DISPATCHER", ["Cargo.View", "Travel.Finance.View", "GPS.View"],
                ["dashboard", "users", "cargo-clearance"], ["operations", "fleet", "dashboard", "customers"])
            .Should().Equal("/cargo-clearance/shipments");

    [Fact]
    public void A_GPS_company_sees_neither_TravelNexus_nor_Cargo()
        => RoutesFor("TENANT_ADMIN", ["Cargo.View", "Travel.Finance.View", "GPS.View", "Vehicle.View"],
                ["dashboard", "users", "vehicles", "drivers", "gps-tracking"], [])
            .Should().BeEquivalentTo("/vehicles", "/gps-tracking/live");

    [Theory]
    [InlineData("travel-agency", false)]
    [InlineData("cargo-clearance", false)]
    [InlineData("vehicles", true)]
    public void Driver_allowance_rules_are_offered_only_with_fleet(string enabledKey, bool offered)
    {
        var routes = RoutesFor("TENANT_ADMIN", ["Platform.Users.View", "Platform.Roles.Manage"],
            ["dashboard", "users", "driver-allowance-rules", enabledKey], []);

        routes.Should().Contain("/users");
        routes.Contains("/driver-allowance-rules").Should().Be(offered);
    }

    [Fact]
    public void TravelNexus_still_needs_its_permission()
        => RoutesFor("ACCOUNTANT", ["Payment.View"], ["dashboard", "users", "travel-agency"], ["finance"])
            .Should().BeEmpty();

    [Theory]
    [InlineData("travel-agency", "/dashboard")]
    [InlineData("cargo-clearance", "/dashboard")]
    [InlineData("gps-tracking", "/payments")]
    [InlineData("vehicles", "/payments")]
    public void Only_a_company_with_fleet_starts_on_the_workspace_home(string enabledKey, string expected)
    {
        var finance = new ResolvedWorkspaceDto("finance", "Finance", "/payments", null, null, "role", ["finance"]);

        WorkspaceBuilderQueries.WithCompanyHome(finance, ["dashboard", "users", enabledKey]).HomeRoute.Should().Be(expected);
    }
}
