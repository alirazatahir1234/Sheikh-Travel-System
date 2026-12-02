using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.API.Controllers;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Infrastructure.Authentication;

namespace SheikhTravelSystem.Tests.Platform;

/// <summary>
/// PlatformMenus, DashboardDefinitions and WorkspaceDefinitions have no TenantId: editing them
/// changes every company. Company admins (TenantAdmin template grants these codes) must not
/// be able to write them; only a platform-tenant token may.
/// </summary>
public class PlatformCatalogWriteScopeTests
{
    [Theory]
    [InlineData(PlatformPermissions.MenusManage)]
    [InlineData(PlatformPermissions.DashboardsManage)]
    public void Global_catalog_write_permissions_are_platform_scope(string permission)
        => PlatformPermissions.IsPlatformScopePermission(permission).Should().BeTrue();

    [Theory]
    // User form lets a company admin pick a user's default dashboard / workspace.
    [InlineData(PlatformPermissions.DashboardsView)]
    // Also guards the per-company workspace switch (tenant-checked in the handler).
    [InlineData(PlatformPermissions.WorkspacesManage)]
    public void Tenant_level_reads_stay_tenant_scope(string permission)
        => PlatformPermissions.IsPlatformScopePermission(permission).Should().BeFalse();

    [Theory]
    [InlineData(PlatformPermissions.MenusManage)]
    [InlineData(PlatformPermissions.DashboardsManage)]
    public async Task Company_token_is_refused_and_platform_token_is_allowed(string permission)
    {
        var handler = new PermissionAuthorizationHandler();
        var requirement = new PermissionRequirement(permission);

        var company = User(permission, tenantId: 1001);
        var companyCtx = new AuthorizationHandlerContext([requirement], company, null);
        await handler.HandleAsync(companyCtx);
        companyCtx.HasSucceeded.Should().BeFalse();

        var platform = User(permission, tenantId: PlatformTenant.Id);
        var platformCtx = new AuthorizationHandlerContext([requirement], platform, null);
        await handler.HandleAsync(platformCtx);
        platformCtx.HasSucceeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(nameof(PlatformWorkspacesController.Update))]
    [InlineData(nameof(PlatformWorkspacesController.Create))]
    [InlineData(nameof(PlatformWorkspacesController.Deactivate))]
    public void Workspace_definition_writes_require_platform_operator(string action)
    {
        var policy = PolicyOf(action);
        policy.Should().Be(PlatformPermissions.TenantsManage);
        PlatformPermissions.IsPlatformScopePermission(policy!).Should().BeTrue();
    }

    [Fact]
    public void Company_workspace_switch_stays_available_to_company_admins()
        => PolicyOf(nameof(PlatformWorkspacesController.SetCompany))
            .Should().Be(PlatformPermissions.WorkspacesManage);

    private static string? PolicyOf(string action) =>
        typeof(PlatformWorkspacesController)
            .GetMethod(action, BindingFlags.Public | BindingFlags.Instance)!
            .GetCustomAttribute<RequirePermissionAttribute>()!
            .Policy;

    private static ClaimsPrincipal User(string permission, int tenantId) =>
        new(new ClaimsIdentity(
        [
            new Claim("permission", permission),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
}
