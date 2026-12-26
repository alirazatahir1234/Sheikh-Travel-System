using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.API.Controllers;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using Xunit;

namespace SheikhTravelSystem.Tests.Security.Modules;

/// <summary>GPS, TravelNexus and Cargo are sold separately: the API of one answers 402 to a company that bought another.</summary>
public class ProductGateTests
{
    /// <summary>
    /// Controllers every company may reach whatever it bought. A new controller is either put here on purpose
    /// or carries <see cref="RequireProductAttribute"/> / <see cref="RequireModuleAttribute"/>.
    /// </summary>
    private static readonly HashSet<string> Foundation = new(StringComparer.Ordinal)
    {
        // Sign-in, users, settings, home, notifications, own billing.
        "AuthController", "UsersController", "ProfileController", "SettingsController", "DashboardController",
        "NotificationsController", "NotificationHistoryController", "NotificationPreferencesController",
        "AuditLogsController", "CompanyController", "FeatureRegistryController", "TenantCompanyAliasController",
        "TenantsController", "LookupController", "MySubscriptionController",
        // Gated action by action: the assistant itself needs the AI module, device tokens belong to everybody.
        "AiController",
        // The customer's own sign-in, not a company user's.
        "CustomerPortalController", "CustomerPortalAuthController", "PortalPaymentsController", "TripFeedbackPublicController",
        // Opened with the secret link a customer was sent.
        "PublicTrackingController", "PublicTrackingPageController",
        // WhatsApp is not a product module; its own permissions apply.
        "WhatsAppInboxController", "WhatsAppAutomationController", "WhatsAppWebhookController",
        // Public website and development tools.
        "WebsitePublicController", "WebsiteAdminController", "PublicLeadsController", "DevController"
    };

    private static bool IsPlatformStaffOnly(Type controller)
        => controller.Name.StartsWith("Platform", StringComparison.Ordinal)
           || controller.GetCustomAttributes<RouteAttribute>(inherit: false).Any(r => r.Template.StartsWith("api/platform", StringComparison.OrdinalIgnoreCase))
           || controller.Name is "AdminCrossTenantController" or "AdminSystemController" or "MigrationsController" or "OpsController"
               or "PermissionCoverageController";

    private static IEnumerable<Type> Controllers => typeof(BaseApiController).Assembly.GetTypes()
        .Where(t => !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t));

    [Fact]
    public void Every_controller_names_its_product_or_is_part_of_the_foundation()
    {
        var undeclared = Controllers
            .Where(c => !c.GetCustomAttributes<RequireProductAttribute>().Any() && !c.GetCustomAttributes<RequireModuleAttribute>().Any())
            .Where(c => !Foundation.Contains(c.Name) && !IsPlatformStaffOnly(c))
            .Select(c => c.Name).OrderBy(n => n);

        undeclared.Should().BeEmpty("an API without a product gate is open to companies that did not buy it");
    }

    [Fact]
    public void Every_gate_names_a_module_that_exists_and_only_modules_that_used_to_be_open_log_first()
    {
        foreach (var gate in Controllers.SelectMany(c => c.GetCustomAttributes<RequireProductAttribute>()))
        {
            gate.ModuleCodes.Should().NotBeEmpty().And.OnlyContain(code => TenantModuleCatalog.All.Any(m => m.Code == code));
            if (gate.ModuleCodes.Contains("GPS") || gate.ModuleCodes.Contains("FLEET"))
                gate.LogFirst.Should().BeFalse("every existing company was given GPS and Fleet by the migration");
        }
    }

    private static async Task<(int Status, bool Passed)> CallAsync<TController>(string[] licensed, bool anonymous = false, bool block = false)
    {
        var entitlement = new Entitlements(
            7, SubscriptionStatus.Active, AccessLevel.Full, TenantModuleCatalog.WithProductRules(licensed),
            TenantModuleCatalog.WithProductRules(licensed), new Dictionary<string, LimitUsage>(), null, null, true, "Test plan", 1, "v");
        var entitlements = new Mock<IEntitlementService>();
        entitlements.Setup(e => e.GetAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(entitlement);
        var tenant = new Mock<ITenantContext>();
        tenant.SetupGet(t => t.TenantId).Returns(anonymous ? null : 7);

        var services = new ServiceCollection().AddLogging().AddOptions()
            .AddSingleton(entitlements.Object).AddSingleton(tenant.Object)
            .Configure<SubscriptionManagementOptions>(o => o.BlockUnlicensedModules = block)
            .BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = new MemoryStream();
        var action = new ActionDescriptor { EndpointMetadata = anonymous ? [new AllowAnonymousAttribute()] : [] };
        var context = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), action), []);

        await typeof(TController).GetCustomAttribute<RequireProductAttribute>()!.OnAuthorizationAsync(context);
        return (http.Response.StatusCode, context.Result is null);
    }

    [Theory]
    [InlineData(TenantModuleCatalog.CargoClearanceModuleCode)]
    [InlineData(TenantModuleCatalog.TravelAgencyModuleCode)]
    public async Task A_company_without_gps_gets_402_from_gps_fleet_and_the_other_gps_side_apis(string product)
    {
        (await CallAsync<GpsTrackingController>([product])).Should().Be((402, false));
        (await CallAsync<VehiclesController>([product])).Should().Be((402, false));
        (await CallAsync<DriverAppController>([product])).Should().Be((402, false));
        (await CallAsync<TripsController>([product])).Should().Be((402, false));
        (await CallAsync<CustomersController>([product])).Should().Be((402, false), "log-first is only for companies with GPS");
        (await CallAsync<ReportsController>([product])).Should().Be((402, false));
    }

    [Fact]
    public async Task A_gps_company_works_as_before()
    {
        (await CallAsync<GpsTrackingController>(["GPS"])).Passed.Should().BeTrue();
        (await CallAsync<VehiclesController>(["GPS"])).Passed.Should().BeTrue();
        (await CallAsync<TripsController>(["GPS"])).Passed.Should().BeTrue();
        (await CallAsync<CustomersController>(["GPS"])).Passed.Should().BeTrue("only logged until the switch is on");
        (await CallAsync<CustomersController>(["GPS"], block: true)).Should().Be((402, false));
        (await CallAsync<CustomersController>(["GPS", "CRM"], block: true)).Passed.Should().BeTrue();
    }

    [Fact]
    public async Task Anonymous_actions_are_left_to_their_own_key()
        => (await CallAsync<GpsTrackingController>([], anonymous: true)).Passed.Should().BeTrue();
}
