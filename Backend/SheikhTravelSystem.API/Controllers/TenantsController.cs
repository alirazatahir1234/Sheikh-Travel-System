using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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

    /// <summary>Sign-in page: which company owns this host? Verified domains of active companies only.</summary>
    [AllowAnonymous]
    [EnableRateLimiting("public")]
    [HttpGet("resolve-host")]
    public async Task<IActionResult> ResolveHost([FromQuery] string? host)
        => Ok(await Mediator.Send(new ResolveTenantHostQuery(host)));

    [RequirePermission(PlatformPermissions.TenantsView)]
    [HttpGet("{id:int}/domains")]
    public async Task<IActionResult> GetDomains(int id)
        => Ok(await Mediator.Send(new GetTenantDomainsQuery(id)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("{id:int}/domains")]
    public async Task<IActionResult> AddDomain(int id, [FromBody] AddTenantDomainRequest request)
        => Ok(await Mediator.Send(new AddTenantDomainCommand(id, request.Hostname)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("{id:int}/domains/{domainId:int}/verify")]
    public async Task<IActionResult> VerifyDomain(int id, int domainId)
        => Ok(await Mediator.Send(new VerifyTenantDomainCommand(id, domainId)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("{id:int}/domains/{domainId:int}/primary")]
    public async Task<IActionResult> SetPrimaryDomain(int id, int domainId)
        => Ok(await Mediator.Send(new SetPrimaryTenantDomainCommand(id, domainId)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpDelete("{id:int}/domains/{domainId:int}")]
    public async Task<IActionResult> RemoveDomain(int id, int domainId)
        => Ok(await Mediator.Send(new RemoveTenantDomainCommand(id, domainId)));

    [RequirePermission(PlatformPermissions.TenantsImpersonate)]
    [HttpGet("{id:int}/impersonation/users")]
    public async Task<IActionResult> GetImpersonationUsers(int id)
        => Ok(await Mediator.Send(new GetImpersonationUsersQuery(id)));

    [RequirePermission(PlatformPermissions.TenantsImpersonate)]
    [HttpPost("{id:int}/impersonation")]
    public async Task<IActionResult> StartImpersonation(int id, [FromBody] StartImpersonationBody body)
        => Ok(await Mediator.Send(new StartImpersonationCommand(id, body.UserId, body.Reason ?? string.Empty)));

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

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateTenantCommand command)
        => Ok(await Mediator.Send(command with { Id = id }));

    /// <summary>Suspend (reason required) or re-activate a company. Audited.</summary>
    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("{id:int}/status")]
    public async Task<IActionResult> SetStatus(int id, [FromBody] SetTenantStatusRequest request)
        => Ok(await Mediator.Send(new SetTenantStatusCommand(id, request.Activate, request.Reason)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPut("{id:int}/branding")]
    public async Task<IActionResult> UpdateBranding(int id, [FromBody] UpdateTenantBrandingRequest request)
        => Ok(await Mediator.Send(new UpdateTenantBrandingCommand(
            id,
            request.Website,
            request.SupportEmail,
            request.Country,
            request.CurrencyCode,
            request.TimeZone,
            request.TenantType,
            request.IndustryType)));

    [RequirePermission(PlatformPermissions.TenantsManage)]
    [HttpPost("{id:int}/reset-admin-password")]
    public async Task<IActionResult> ResetAdminPassword(int id, [FromBody] ResetAdminPasswordRequest request)
        => Ok(await Mediator.Send(new ResetTenantAdminPasswordCommand(id, request.NewPassword)));
}

public record ResetAdminPasswordRequest(string NewPassword);

public record AddTenantDomainRequest(string Hostname);

public record UpdateTenantBrandingRequest(
    string? Website,
    string? SupportEmail,
    string? Country,
    string? CurrencyCode,
    string? TimeZone,
    // Null = leave unchanged; "" = clear.
    string? TenantType = null,
    string? IndustryType = null);

public sealed record StartImpersonationBody(int UserId, string? Reason);
