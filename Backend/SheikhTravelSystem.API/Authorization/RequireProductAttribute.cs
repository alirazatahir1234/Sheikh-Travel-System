using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.API.Middleware;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.API.Authorization;

/// <summary>
/// The company must have bought one of the given modules, whatever its users' permissions are:
/// a TravelNexus or Cargo company gets no GPS or fleet data, and the other way round.
/// Only the licence is checked. What an unpaid company may still do is decided elsewhere
/// (<see cref="TenantSubscriptionAccessMiddleware"/> and the read-only rule), which keeps SOS and
/// location sharing open. Anonymous actions check their own key or token and are skipped.
/// Every product controller carries this or <see cref="RequireModuleAttribute"/>; a test enforces it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RequireProductAttribute(params string[] moduleCodes) : Attribute, IAsyncAuthorizationFilter
{
    /// <summary>Any one of these is enough.</summary>
    public IReadOnlyList<string> ModuleCodes { get; } = moduleCodes;

    /// <summary>
    /// This API was open to every company before. A company with GPS that turns out not to be licensed is
    /// only logged until <see cref="SubscriptionManagementOptions.BlockUnlicensedModules"/> is switched on;
    /// a company without GPS is blocked from the start.
    /// </summary>
    public bool LogFirst { get; set; }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any()) return;

        var http = context.HttpContext;
        var tenantId = http.RequestServices.GetRequiredService<ITenantContext>().TenantId ?? 0;
        if (tenantId <= 0)
        {
            context.Result = new ObjectResult(new { message = "Tenant context is required for module entitlement." })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return;
        }

        Entitlements entitlement;
        try
        {
            entitlement = await http.RequestServices.GetRequiredService<IEntitlementService>().GetAsync(tenantId, http.RequestAborted);
        }
        catch (NotFoundException)
        {
            context.Result = new ObjectResult(new { message = "Company not found." }) { StatusCode = StatusCodes.Status403Forbidden };
            return;
        }

        if (ModuleCodes.Any(entitlement.IsLicensed)) return;

        if (LogFirst && entitlement.IsLicensed(TenantModuleCatalog.GpsModuleCode)
            && !http.RequestServices.GetRequiredService<IOptionsMonitor<SubscriptionManagementOptions>>().CurrentValue.BlockUnlicensedModules)
        {
            http.RequestServices.GetRequiredService<ILogger<RequireProductAttribute>>().LogWarning(
                "Tenant {TenantId} used {Path} without a licence for {Modules}; it will be blocked once BlockUnlicensedModules is on",
                tenantId, http.Request.Path.Value, string.Join(" or ", ModuleCodes));
            return;
        }

        var moduleName = SubscriptionLabels.Module(ModuleCodes[0]);
        await SubscriptionProblem.WriteAsync(
            http,
            SubscriptionBlockCodes.ModuleNotLicensed,
            $"{moduleName} isn't included in your {entitlement.PlanName} plan",
            entitlement.Status,
            entitlement.SuspendsOn,
            $"Ask SheikhGo to add {moduleName} to your subscription. Your data is not affected.");
        context.Result = new EmptyResult();
    }
}
