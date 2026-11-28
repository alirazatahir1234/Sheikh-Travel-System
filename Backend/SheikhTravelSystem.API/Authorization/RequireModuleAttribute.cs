using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SheikhTravelSystem.API.Middleware;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.API.Authorization;

/// <summary>
/// Requires the current tenant's entitlement to include the given product module
/// (<see cref="IEntitlementService"/>: plan modules plus overrides, cut down by the subscription
/// status). Use with <see cref="RequirePermissionAttribute"/> — module entitlement is additive
/// to RBAC. A module that is not licensed, or that the status holds back, answers 402 with a code.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequireModuleAttribute(string moduleCode) : Attribute, IAsyncAuthorizationFilter
{
    public string ModuleCode { get; } = moduleCode;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var tenantContext = http.RequestServices.GetService(typeof(ITenantContext)) as ITenantContext;
        var entitlements = http.RequestServices.GetService(typeof(IEntitlementService)) as IEntitlementService;

        if (tenantContext is null || entitlements is null)
        {
            context.Result = new StatusCodeResult(StatusCodes.Status500InternalServerError);
            return;
        }

        var tenantId = tenantContext.TenantId ?? 0;
        if (tenantId <= 0)
        {
            context.Result = new ObjectResult(new
            {
                message = "Tenant context is required for module entitlement."
            })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return;
        }

        Entitlements entitlement;
        try
        {
            entitlement = await entitlements.GetAsync(tenantId, http.RequestAborted);
        }
        catch (NotFoundException)
        {
            context.Result = new ObjectResult(new { message = "Company not found." }) { StatusCode = StatusCodes.Status403Forbidden };
            return;
        }

        // Platform staff look at a company's data without being held back by its status:
        // what counts for them is whether the company is licensed for the module at all.
        var isPlatformStaff = PlatformPermissionClaims.HasPlatformScopeExemption(http.User);
        if (isPlatformStaff ? entitlement.IsLicensed(ModuleCode) : entitlement.HasModule(ModuleCode))
            return;

        var moduleName = SubscriptionLabels.Module(ModuleCode);
        if (entitlement.IsLicensed(ModuleCode))
        {
            // Licensed, but the subscription status holds it back.
            var readOnly = entitlement.Access == AccessLevel.ReadOnly;
            await SubscriptionProblem.WriteAsync(
                http,
                readOnly ? SubscriptionBlockCodes.ReadOnly : SubscriptionBlockCodes.Suspended,
                readOnly ? "Your subscription is read-only" : "Your company's account is paused",
                entitlement.Status,
                entitlement.SuspendsOn,
                $"{moduleName} is not available until the overdue invoice is paid.");
        }
        else
        {
            await SubscriptionProblem.WriteAsync(
                http,
                SubscriptionBlockCodes.ModuleNotLicensed,
                $"{moduleName} isn't included in your {entitlement.PlanName} plan",
                entitlement.Status,
                entitlement.SuspendsOn,
                string.Equals(ModuleCode, TenantModuleCatalog.AiAssistantModuleCode, StringComparison.OrdinalIgnoreCase)
                    ? "SheikhGo AI Assistant is not enabled for this company. Ask SheikhGo to add it to your subscription."
                    : $"Ask SheikhGo to add {moduleName} to your subscription. Your data is not affected.");
        }

        context.Result = new EmptyResult();
    }
}
