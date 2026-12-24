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
            modules, menus, new HashSet<string> { "Cargo.Consignments.View", "Cargo.View" }, enabled,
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
}
