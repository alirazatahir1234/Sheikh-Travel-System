using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Tenants.Queries;
using SheikhTravelSystem.Application.Features.Tenants;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.API.Controllers;

[Authorize]
[ApiController]
[Route("api/tenants")]
public class TenantsController : BaseApiController
{
    [AllowAnonymous]
    [HttpGet("branding")]
    public async Task<IActionResult> GetBranding()
        => Ok(await Mediator.Send(new GetTenantBrandingQuery()));

    /// <summary>Published plans available for Add Company. Requires TenantsManage, not Subscriptions.View.</summary>
    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpGet("published-plans")]
    public async Task<IActionResult> GetPublishedPlans()
        => Ok(await Mediator.Send(new GetPublishedPlansQuery()));

    [AllowInAllCompaniesScope]
    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("provision")]
    public async Task<IActionResult> Provision([FromBody] ProvisionTenantCommand command)
        => Ok(await Mediator.Send(command));

    [RequirePermission(PlatformPermissions.TenantsView)]
    [HttpGet]
    public async Task<IActionResult> GetAll()
        => Ok(await Mediator.Send(new GetTenantsQuery()));

    [RequirePermission(PlatformPermissions.TenantsView)]
    [HttpGet("management-stats")]
    public async Task<IActionResult> GetManagementStats()
        => Ok(await Mediator.Send(new GetTenantManagementStatsQuery()));

    [RequirePermission(PlatformPermissions.TenantsView)]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
        => Ok(await Mediator.Send(new GetTenantByIdQuery(id)));

    [AllowInAllCompaniesScope]
    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateTenantCommand command)
        => Ok(await Mediator.Send(command with { Id = id }));

    /// <summary>Switch a company off or on, with a reason. Audited in the same transaction.</summary>
    [AllowInAllCompaniesScope]
    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("{id:int}/status")]
    public async Task<IActionResult> SetStatus(int id, [FromBody] SetTenantStatusRequest request)
        => Ok(await Mediator.Send(new SetTenantActiveCommand(id, request.IsActive, request.Reason ?? string.Empty)));

    [AllowInAllCompaniesScope]
    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPut("{id:int}/branding")]
    public async Task<IActionResult> UpdateBranding(int id, [FromBody] UpdateTenantBrandingRequest request)
        => Ok(await Mediator.Send(new UpdateTenantBrandingCommand(
            id,
            request.Website,
            request.SupportEmail,
            request.Country,
            request.CurrencyCode,
            request.TimeZone)));

    [AllowInAllCompaniesScope]
    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPut("{id:int}/company-record")]
    public async Task<IActionResult> UpdateCompanyRecord(int id, [FromBody] UpdateTenantCompanyRecordRequest request)
        => Ok(await Mediator.Send(new UpdateTenantCompanyRecordCommand(
            id,
            request.LegalName,
            request.TradeLicenseNumber,
            request.CompanyPhone,
            request.InternalNotes,
            request.Billing)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpGet("slug-availability")]
    public async Task<IActionResult> GetSlugAvailability([FromQuery] string? slug)
        => Ok(await Mediator.Send(new GetTenantSlugAvailabilityQuery(slug)));

    [AllowInAllCompaniesScope]
    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("{id:int}/reset-admin-password")]
    public async Task<IActionResult> ResetAdminPassword(int id, [FromBody] ResetAdminPasswordRequest request)
        => Ok(await Mediator.Send(new ResetTenantAdminPasswordCommand(id, request.Mode ?? TenantAdminPasswordResetMode.Link)));
}

public record SetTenantStatusRequest(bool IsActive, string? Reason);

/// <param name="Mode">Link (default) or TemporaryPassword.</param>
public record ResetAdminPasswordRequest(string? Mode);

public record UpdateTenantCompanyRecordRequest(
    string? LegalName,
    string? TradeLicenseNumber,
    string? CompanyPhone,
    string? InternalNotes,
    TenantBillingInput? Billing = null);

public record UpdateTenantBrandingRequest(
    string? Website,
    string? SupportEmail,
    string? Country,
    string? CurrencyCode,
    string? TimeZone);
