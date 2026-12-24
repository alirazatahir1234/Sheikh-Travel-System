using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Domain.Entities;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Authentication;
using System.Security.Claims;

namespace SheikhTravelSystem.Tests.Auth;

public class AccessManagementPermissionCatalogTests
{
    [Fact]
    public void Permission_const_classes_cover_seeded_operations_finance_analytics_ai_notifications()
    {
        var catalog = PlatformPermissions.All
            .Concat(FleetPermissions.All)
            .Concat(DriverPermissions.All)
            .Concat(MaintenancePermissions.All)
            .Concat(GpsPermissions.All)
            .Concat(OperationsPermissions.All)
            .Concat(FinancePermissions.All)
            .Concat(AnalyticsPermissions.All)
            .Concat(AiPermissions.All)
            .Concat(NotificationPermissions.All)
            .Concat(WebsitePermissions.All)
            .Distinct(StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);

        catalog.Should().Contain(OperationsPermissions.BookingView);
        catalog.Should().Contain(OperationsPermissions.BookingUpdate);
        catalog.Should().Contain(OperationsPermissions.BookingDelete);
        catalog.Should().Contain(OperationsPermissions.TripView);
        catalog.Should().Contain(OperationsPermissions.TripCreate);
        catalog.Should().Contain(OperationsPermissions.TripAssign);
        catalog.Should().Contain(OperationsPermissions.RouteCreate);
        catalog.Should().Contain(FinancePermissions.PaymentView);
        catalog.Should().Contain(FinancePermissions.PaymentCreate);
        catalog.Should().Contain(FinancePermissions.FuelView);
        catalog.Should().Contain(FinancePermissions.FuelCreate);
        catalog.Should().Contain(AnalyticsPermissions.ReportView);
        catalog.Should().Contain(AnalyticsPermissions.GpsView);
        catalog.Should().Contain(AnalyticsPermissions.CustomerView);
        catalog.Should().Contain(AnalyticsPermissions.CustomerCreate);
        catalog.Should().Contain(AiPermissions.View);
        catalog.Should().Contain(AiPermissions.Manage);
        catalog.Should().Contain(AiPermissions.ExecuteWrite);
        catalog.Should().Contain(AiPermissions.Chat);
        catalog.Should().Contain(AiPermissions.ViewPredictions);
        catalog.Should().Contain(AiPermissions.RunPredictions);
        catalog.Should().Contain(AiPermissions.ViewRecommendations);
        catalog.Should().Contain(AiPermissions.RefreshRecommendations);
        catalog.Should().Contain(AiPermissions.ViewProviderHealth);
        catalog.Should().Contain(NotificationPermissions.View);
        catalog.Should().Contain(NotificationPermissions.Manage);
        catalog.Should().Contain(DriverPermissions.DriverManage);
        catalog.Should().Contain(WebsitePermissions.View);
        catalog.Should().Contain(WebsitePermissions.Edit);
        catalog.Should().Contain(WebsitePermissions.Publish);
        catalog.Count.Should().BeGreaterThanOrEqualTo(60);
    }

    [Fact]
    public void AddPermissionPolicies_registers_every_catalog_code()
    {
        var options = new AuthorizationOptions();
        PermissionPolicyRegistration.AddPermissionPolicies(options);

        foreach (var code in PlatformPermissions.All
                     .Concat(FleetPermissions.All)
                     .Concat(DriverPermissions.All)
                     .Concat(MaintenancePermissions.All)
                     .Concat(GpsPermissions.All)
                     .Concat(OperationsPermissions.All)
                     .Concat(FinancePermissions.All)
                     .Concat(AnalyticsPermissions.All)
                     .Concat(AiPermissions.All)
                     .Concat(NotificationPermissions.All)
                     .Concat(WebsitePermissions.All)
                     .Concat(GuardianPermissions.AllPolicies))
        {
            options.GetPolicy(code).Should().NotBeNull($"policy missing for {code}");
        }
    }

    /// <summary>
    /// A RequirePermission name without a policy makes ASP.NET throw, so the endpoint answers 500 to everybody.
    /// Reads the names from the controllers themselves, so a new endpoint is covered without touching this test.
    /// </summary>
    [Fact]
    public void Every_permission_named_on_a_controller_has_a_registered_policy()
    {
        var options = new AuthorizationOptions();
        PermissionPolicyRegistration.AddPermissionPolicies(options);

        var named = typeof(RequirePermissionAttribute).Assembly.GetTypes()
            .SelectMany(type => type.GetCustomAttributes(typeof(RequirePermissionAttribute), true)
                .Concat(type.GetMethods().SelectMany(m => m.GetCustomAttributes(typeof(RequirePermissionAttribute), true))))
            .Select(attribute => ((RequirePermissionAttribute)attribute).Policy!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        named.Should().Contain(FinancePermissions.FuelView, "the scan must really find the attributes");
        named.Where(code => options.GetPolicy(code) is null).Should().BeEmpty();
    }

    [Fact]
    public void Fuel_sensor_permissions_go_to_the_agreed_roles_only()
    {
        RolesHolding("FuelSensor.View").Should().BeEquivalentTo(["TENANT_ADMIN", "OWNER", "FLEET_MANAGER", "GPS_OPERATOR"]);
        RolesHolding("FuelSensor.Manage").Should().BeEquivalentTo(["TENANT_ADMIN", "GPS_OPERATOR"]);
        RolesHolding("FuelConfig.Manage").Should().BeEquivalentTo(["TENANT_ADMIN"]);

        static IEnumerable<string> RolesHolding(string code) => TenantRolePermissionTemplates.StandardRoles
            .Where(role => role.Permissions.Contains(code)).Select(role => role.RoleCode);
    }

    [Theory]
    [InlineData("FuelSensor.View")]
    [InlineData("FuelSensor.Manage")]
    [InlineData("FuelConfig.Manage")]
    public void Fuel_sensor_permissions_are_in_the_catalog_next_to_the_other_fuel_permissions(string code)
    {
        var fuelView = PermissionRegistrySeed.Find(FinancePermissions.FuelView)!;
        var entry = PermissionRegistrySeed.Find(code);

        entry.Should().NotBeNull();
        entry!.Category.Should().Be(fuelView.Category);
        entry.ModuleKey.Should().Be(fuelView.ModuleKey);
    }

    [Fact]
    public void Role_templates_match_expected_matrix()
    {
        TenantRolePermissionTemplates.Dispatcher.Should().Contain(OperationsPermissions.BookingView);
        TenantRolePermissionTemplates.Dispatcher.Should().Contain(OperationsPermissions.BookingUpdate);
        TenantRolePermissionTemplates.Dispatcher.Should().Contain(OperationsPermissions.TripCreate);
        TenantRolePermissionTemplates.Dispatcher.Should().Contain(AiPermissions.View);
        TenantRolePermissionTemplates.Dispatcher.Should().Contain(AiPermissions.Chat);
        TenantRolePermissionTemplates.Dispatcher.Should().Contain(AiPermissions.ViewRecommendations);
        TenantRolePermissionTemplates.Dispatcher.Should().NotContain(AiPermissions.ExecuteWrite);
        TenantRolePermissionTemplates.Dispatcher.Should().NotContain(AiPermissions.RunPredictions);
        TenantRolePermissionTemplates.Dispatcher.Should().NotContain(FinancePermissions.PaymentView);

        TenantRolePermissionTemplates.Accountant.Should().Contain(FinancePermissions.PaymentView);
        TenantRolePermissionTemplates.Accountant.Should().Contain(FinancePermissions.PaymentCreate);
        TenantRolePermissionTemplates.Accountant.Should().Contain(FinancePermissions.FuelUpdate);
        TenantRolePermissionTemplates.Accountant.Should().Contain(AnalyticsPermissions.ReportView);
        TenantRolePermissionTemplates.Accountant.Should().NotContain(OperationsPermissions.BookingCreate);
        TenantRolePermissionTemplates.Accountant.Should().NotContain(GpsPermissions.CommandEngineCutoff);

        TenantRolePermissionTemplates.Driver.Should().Contain(OperationsPermissions.TripView);
        TenantRolePermissionTemplates.Driver.Should().Contain(AnalyticsPermissions.GpsView);
        TenantRolePermissionTemplates.Driver.Should().NotContain(OperationsPermissions.BookingCreate);

        TenantRolePermissionTemplates.FleetManager.Should().Contain(AiPermissions.ExecuteWrite);
        // Tracker hardware provisioning (Gps.DeviceManage) is GPS_OPERATOR / TENANT_ADMIN / SUPER_ADMIN — not FleetManager / Owner.
        TenantRolePermissionTemplates.FleetManager.Should().NotContain(GpsPermissions.DeviceManage);
        TenantRolePermissionTemplates.Owner.Should().NotContain(GpsPermissions.DeviceManage);
        TenantRolePermissionTemplates.GpsOperator.Should().Contain(GpsPermissions.DeviceManage);
        // Device Commands (Gps.Command*) are SUPER_ADMIN-only — not tenant Owner / Fleet Manager / Admin.
        TenantRolePermissionTemplates.FleetManager.Should().NotContain(GpsPermissions.CommandApprove);
        TenantRolePermissionTemplates.FleetManager.Should().NotContain(GpsPermissions.CommandSend);
        TenantRolePermissionTemplates.Owner.Should().NotContain(GpsPermissions.CommandApprove);
        TenantRolePermissionTemplates.Owner.Should().NotContain(GpsPermissions.CommandView);
        TenantRolePermissionTemplates.TenantAdmin.Should().NotContain(GpsPermissions.CommandApprove);
        TenantRolePermissionTemplates.TenantAdmin.Should().NotContain(GpsPermissions.CommandSend);
        TenantRolePermissionTemplates.GpsOperator.Should().NotContain(GpsPermissions.CommandSend);
        TenantRolePermissionTemplates.Dispatcher.Should().NotContain(GpsPermissions.CommandSend);
        TenantRolePermissionTemplates.Driver.Should().NotContain(GpsPermissions.CommandView);
        TenantRolePermissionTemplates.TenantAdmin.Should().Contain(PlatformPermissions.SettingsView);
        TenantRolePermissionTemplates.TenantAdmin.Should().Contain(AiPermissions.Manage);
        TenantRolePermissionTemplates.Dispatcher.Should().NotContain(GpsPermissions.CommandApprove);
    }
}

public class PermissionAuthorizationHandlerTests
{
    private static async Task<AuthorizationHandlerContext> EvaluateAsync(
        ClaimsPrincipal user,
        string permission)
    {
        var requirement = new PermissionRequirement(permission);
        var context = new AuthorizationHandlerContext([requirement], user, null);
        var handler = new PermissionAuthorizationHandler();
        await handler.HandleAsync(context);
        return context;
    }

    [Fact]
    public async Task Succeeds_when_permission_claim_present()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("permission", OperationsPermissions.BookingView)
        ], "test"));

        var ctx = await EvaluateAsync(user, OperationsPermissions.BookingView);
        ctx.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task Fails_when_permission_missing()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("permission", FinancePermissions.PaymentView)
        ], "test"));

        var ctx = await EvaluateAsync(user, OperationsPermissions.BookingCreate);
        ctx.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task SuperAdmin_role_alone_does_not_bypass_permissions()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("role", PlatformRoles.SuperAdmin),
            new Claim("tenant_id", PlatformTenant.Id.ToString())
        ], "test"));

        var ctx = await EvaluateAsync(user, GpsPermissions.CommandEngineCutoff);
        ctx.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task Platform_scope_permission_requires_claim_and_platform_tenant()
    {
        var withClaimWrongTenant = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("permission", GpsPermissions.CommandSend),
            new Claim("tenant_id", "1001")
        ], "test"));
        (await EvaluateAsync(withClaimWrongTenant, GpsPermissions.CommandSend)).HasSucceeded.Should().BeFalse();

        var withClaimPlatformTenant = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("permission", GpsPermissions.CommandSend),
            new Claim("tenant_id", PlatformTenant.Id.ToString())
        ], "test"));
        (await EvaluateAsync(withClaimPlatformTenant, GpsPermissions.CommandSend)).HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task TenantAdmin_role_alone_does_not_grant_Platform_permissions()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("role", PlatformRoles.TenantAdmin)
        ], "test"));

        (await EvaluateAsync(user, PlatformPermissions.SettingsView)).HasSucceeded.Should().BeFalse();
        (await EvaluateAsync(user, PlatformPermissions.TenantsManage)).HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task Fleet_manager_role_alone_does_not_satisfy_Driver_View()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("role", "FLEET_MANAGER")
        ], "test"));

        (await EvaluateAsync(user, DriverPermissions.DriverView)).HasSucceeded.Should().BeFalse();
        (await EvaluateAsync(user, DriverPermissions.DriverUpdate)).HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task Driver_View_requires_permission_claim()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("permission", DriverPermissions.DriverView)
        ], "test"));

        (await EvaluateAsync(user, DriverPermissions.DriverView)).HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task Ai_View_satisfies_fine_grained_read_operations()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("permission", AiPermissions.View)
        ], "test"));

        (await EvaluateAsync(user, AiPermissions.Chat)).HasSucceeded.Should().BeTrue();
        (await EvaluateAsync(user, AiPermissions.ViewRecommendations)).HasSucceeded.Should().BeTrue();
        (await EvaluateAsync(user, AiPermissions.ViewPredictions)).HasSucceeded.Should().BeTrue();
        (await EvaluateAsync(user, AiPermissions.RunPredictions)).HasSucceeded.Should().BeFalse();
        (await EvaluateAsync(user, AiPermissions.ViewProviderHealth)).HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task Ai_Manage_satisfies_fine_grained_admin_operations()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("permission", AiPermissions.Manage)
        ], "test"));

        (await EvaluateAsync(user, AiPermissions.RunPredictions)).HasSucceeded.Should().BeTrue();
        (await EvaluateAsync(user, AiPermissions.RefreshRecommendations)).HasSucceeded.Should().BeTrue();
        (await EvaluateAsync(user, AiPermissions.ViewProviderHealth)).HasSucceeded.Should().BeTrue();
    }
}

public class JwtLegacyAdminBridgeTests
{
    [Fact]
    public void GenerateAccessToken_maps_legacy_Admin_to_TENANT_ADMIN_and_permissions()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Secret"] = "unit-test-secret-key-at-least-32-chars!!",
                ["JwtSettings:Issuer"] = "test",
                ["JwtSettings:Audience"] = "test",
                ["JwtSettings:ExpiryMinutes"] = "60"
            })
            .Build();

        var jwt = new JwtTokenService(config);
        var user = new User
        {
            Id = 1,
            TenantId = 1,
            Email = "admin@test.com",
            FullName = "Admin",
            Role = UserRole.Admin,
            PasswordHash = "x",
            IsActive = true
        };

        var access = new Application.Common.Interfaces.UserAccessContext(
            1, 1,
            [PlatformRoles.TenantAdmin],
            TenantRolePermissionTemplates.TenantAdmin);

        var token = jwt.GenerateAccessToken(user, access: access);
        token.Should().NotBeNullOrWhiteSpace();

        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var parsed = handler.ReadJwtToken(token);
        parsed.Claims.Should().Contain(c => c.Type == "role" && c.Value == PlatformRoles.TenantAdmin);
        parsed.Claims.Should().Contain(c => c.Type == "permission" && c.Value == OperationsPermissions.BookingView);
        parsed.Claims.Should().Contain(c => c.Type == "permission" && c.Value == AiPermissions.View);
    }

    [Fact]
    public void GenerateDriverAccessToken_includes_DRIVER_permissions()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Secret"] = "unit-test-secret-key-at-least-32-chars!!",
                ["JwtSettings:Issuer"] = "test",
                ["JwtSettings:Audience"] = "test",
                ["JwtSettings:ExpiryMinutes"] = "480"
            })
            .Build();

        var jwt = new JwtTokenService(config);
        var token = jwt.GenerateDriverAccessToken(10, 20, 1, "Driver", "03001234567");
        var parsed = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(token);

        parsed.Claims.Should().Contain(c => c.Type == "role" && c.Value == "DRIVER");
        parsed.Claims.Should().Contain(c => c.Type == "permission" && c.Value == OperationsPermissions.TripView);
        parsed.Claims.Should().Contain(c => c.Type == "permission" && c.Value == NotificationPermissions.View);
    }
}
