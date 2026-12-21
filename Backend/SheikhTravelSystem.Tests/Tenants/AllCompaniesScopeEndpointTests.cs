using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.API.Controllers;
using SheikhTravelSystem.API.Middleware;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Multitenancy;

namespace SheikhTravelSystem.Tests.Tenants;

/// <summary>
/// "All companies" 409 on the Companies screen: the six staff writes under <c>/api/tenants</c> that name
/// their company in the route (or create one) opt in with <see cref="AllowInAllCompaniesScopeAttribute"/>.
/// Every other write stays refused in All mode (SG-06).
/// </summary>
public class AllCompaniesScopeEndpointTests
{
    /// <summary>Non-GET actions on TenantsController that may run in All mode.</summary>
    private static readonly string[] AllowedWrites =
    [
        nameof(TenantsController.Provision),
        nameof(TenantsController.Update),
        nameof(TenantsController.SetStatus),
        nameof(TenantsController.UpdateBranding),
        nameof(TenantsController.UpdateCompanyRecord),
        nameof(TenantsController.ResetAdminPassword),
        nameof(TenantsController.Archive),
        nameof(TenantsController.Restore),
        nameof(TenantsController.Purge),
    ];

    /// <summary>
    /// Non-GET actions that must stay refused in All mode, each with a reason. Empty today; a new write
    /// on TenantsController must be added here or to <see cref="AllowedWrites"/> (with the attribute).
    /// </summary>
    private static readonly Dictionary<string, string> BlockedWrites = new();

    private static IEnumerable<MethodInfo> Actions(Type controller) =>
        controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any());

    private static bool IsGet(MethodInfo action) =>
        action.GetCustomAttributes<HttpMethodAttribute>()
            .SelectMany(a => a.HttpMethods)
            .Any(m => string.Equals(m, "GET", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Every_TenantsController_write_is_classified()
    {
        var writes = Actions(typeof(TenantsController)).Where(a => !IsGet(a)).Select(a => a.Name).ToList();

        var unclassified = writes
            .Where(n => !AllowedWrites.Contains(n) && !BlockedWrites.ContainsKey(n))
            .ToList();
        unclassified.Should().BeEmpty(
            "every non-GET on api/tenants must be put on the allowed list (with [AllowInAllCompaniesScope]) " +
            "or on the blocked list with a reason");

        foreach (var name in writes)
        {
            var action = typeof(TenantsController).GetMethod(name)!;
            var hasAttribute = action.GetCustomAttribute<AllowInAllCompaniesScopeAttribute>() is not null;
            hasAttribute.Should().Be(AllowedWrites.Contains(name), $"{name} classification must match its attribute");
        }
    }

    [Fact]
    public void Allowed_writes_name_their_company_or_create_one_and_need_a_platform_tenants_permission()
    {
        var marked = Actions(typeof(TenantsController))
            .Where(a => a.GetCustomAttribute<AllowInAllCompaniesScopeAttribute>() is not null)
            .ToList();
        marked.Select(a => a.Name).Should().BeEquivalentTo(AllowedWrites);

        foreach (var action in marked)
        {
            IsGet(action).Should().BeFalse($"{action.Name} must be a write");

            var templates = action.GetCustomAttributes<HttpMethodAttribute>().Select(a => a.Template ?? string.Empty);
            templates.Should().OnlyContain(
                t => t.Contains("{id:int}") || t == "provision",
                $"{action.Name} must name the company in the route or create one");

            var permission = action.GetCustomAttribute<RequirePermissionAttribute>();
            permission.Should().NotBeNull($"{action.Name} must require a permission");
            permission!.Policy.Should().StartWith("Platform.Tenants.");
            PlatformPermissions.IsPlatformScopePermission(permission.Policy!).Should().BeTrue();
        }
    }

    [Fact]
    public void Attribute_is_only_on_TenantsController_writes()
    {
        typeof(AllowInAllCompaniesScopeAttribute).GetCustomAttribute<AttributeUsageAttribute>()!
            .ValidOn.Should().Be(AttributeTargets.Method);

        var controllers = typeof(TenantsController).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t));

        foreach (var controller in controllers)
        {
            foreach (var action in Actions(controller))
            {
                if (action.GetCustomAttribute<AllowInAllCompaniesScopeAttribute>() is null) continue;
                controller.Should().Be(typeof(TenantsController),
                    $"{controller.Name}.{action.Name} must not opt in to All-companies writes");
                IsGet(action).Should().BeFalse($"{action.Name}: a GET never needs the attribute");
            }
        }

        Actions(typeof(TenantCompanyAliasController))
            .Should().NotContain(a => a.GetCustomAttribute<AllowInAllCompaniesScopeAttribute>() != null);
    }

    [Fact]
    public async Task Middleware_lets_an_opted_in_write_through_in_all_scope()
    {
        var (status, nextCalled) = await InvokeMiddleware(withAttribute: true);

        nextCalled.Should().BeTrue();
        status.Should().NotBe(StatusCodes.Status409Conflict);
    }

    [Fact]
    public async Task Middleware_refuses_the_same_write_without_the_attribute()
    {
        var (status, nextCalled) = await InvokeMiddleware(withAttribute: false);

        nextCalled.Should().BeFalse();
        status.Should().Be(StatusCodes.Status409Conflict);
    }

    private static async Task<(int Status, bool NextCalled)> InvokeMiddleware(bool withAttribute)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().BuildServiceProvider(),
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("tenant_id", PlatformTenant.Id.ToString()),
                new Claim("userId", "7"),
                new Claim("permission", PlatformPermissions.TenantsDataRead),
            ], "test")),
        };
        context.Request.Method = "POST";
        context.Request.Path = "/api/tenants/5/status";
        context.Request.Headers[AllCompaniesWritePolicy.ScopeHeader] = AllCompaniesWritePolicy.AllScopeValue;
        context.Response.Body = new MemoryStream();

        var metadata = withAttribute
            ? new EndpointMetadataCollection(new AllowInAllCompaniesScopeAttribute())
            : new EndpointMetadataCollection();
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, metadata, "t"));

        var nextCalled = false;
        var middleware = new TenantResolutionMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            NullLogger<TenantResolutionMiddleware>.Instance);

        var tenantContext = new Mock<ITenantContext>();
        var lookup = new Mock<ITenantLookupService>(MockBehavior.Strict);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();

        await middleware.InvokeAsync(context, tenantContext.Object, lookup.Object, configuration);
        return (context.Response.StatusCode, nextCalled);
    }
}
