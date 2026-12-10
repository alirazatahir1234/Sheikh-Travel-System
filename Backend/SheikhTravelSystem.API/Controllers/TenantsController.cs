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

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("provision")]
    public async Task<IActionResult> Provision([FromBody] ProvisionTenantCommand command)
        => Ok(await Mediator.Send(command));

    [RequirePermission(PlatformPermissions.TenantsView)]
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] bool deleted = false)
        => Ok(await Mediator.Send(new GetTenantsQuery(deleted)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromBody] DeleteTenantRequest request)
        => Ok(await Mediator.Send(new DeleteTenantCommand(id, request.ConfirmName)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("{id:int}/restore")]
    public async Task<IActionResult> Restore(int id)
        => Ok(await Mediator.Send(new RestoreTenantCommand(id)));

    /// <summary>What a permanent delete would remove and keep. Changes nothing.</summary>
    [RequirePermission(PlatformPermissions.TenantsDelete)]
    [HttpGet("{id:int}/purge-preview")]
    public async Task<IActionResult> PurgePreview(int id)
        => Ok(await Mediator.Send(new GetTenantPurgePreviewQuery(id)));

    /// <summary>Starts the permanent delete of an archived company; it runs in the background.</summary>
    [RequirePermission(PlatformPermissions.TenantsDelete)]
    [HttpPost("{id:int}/purge")]
    public async Task<IActionResult> Purge(int id, [FromBody] DeleteTenantRequest request)
        => Ok(await Mediator.Send(new PurgeTenantCommand(id, request.ConfirmName)));

    [RequirePermission(PlatformPermissions.TenantsView)]
    [HttpGet("management-stats")]
    public async Task<IActionResult> GetManagementStats()
        => Ok(await Mediator.Send(new GetTenantManagementStatsQuery()));

    [RequirePermission(PlatformPermissions.TenantsView)]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
        => Ok(await Mediator.Send(new GetTenantByIdQuery(id)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateTenantCommand command)
        => Ok(await Mediator.Send(command with { Id = id }));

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

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("{id:int}/reset-admin-password")]
    public async Task<IActionResult> ResetAdminPassword(int id, [FromBody] ResetAdminPasswordRequest request)
        => Ok(await Mediator.Send(new ResetTenantAdminPasswordCommand(id, request.NewPassword)));
}

public record ResetAdminPasswordRequest(string NewPassword);

public record DeleteTenantRequest(string ConfirmName);

public record UpdateTenantBrandingRequest(
    string? Website,
    string? SupportEmail,
    string? Country,
    string? CurrencyCode,
    string? TimeZone);
