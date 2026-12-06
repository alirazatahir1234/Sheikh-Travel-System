using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Unified SheikhGo Guardian AI API controller (split into partial files by domain:
/// core overview/alerts/rules/KPIs, incidents/escalation/contacts, and protection/immobilization/SOC).
/// </summary>
[Authorize]
[ApiController]
[Route("api/guardian-ai")]
public partial class GuardianAiController(
    IGuardianSecurityRepository guardianRepo,
    IGuardianPhase2Repository incidentRepo,
    IGuardianPhase3Repository protectionRepo,
    ICurrentUserService currentUser,
    ITenantContext tenantContext) : BaseApiController
{
    private int? ResolveScopedTenantId(int? requestedTenantId)
        => currentUser.IsPlatformSuperAdmin ? requestedTenantId : tenantContext.TenantId;

    private int ResolveRequiredTenantId(int? requestedTenantId)
    {
        if (currentUser.IsPlatformSuperAdmin && requestedTenantId is > 0)
            return requestedTenantId.Value;
        return tenantContext.TenantId
            ?? throw new UnauthorizedAccessException("Tenant context is required.");
    }

    private string ResolveActor(string fallback = "operator")
        => User.FindFirst(ClaimTypes.Email)?.Value
           ?? currentUser.UserId?.ToString()
           ?? fallback;

    [HttpGet("overview")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetOverview([FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await guardianRepo.GetOverviewAsync(ResolveScopedTenantId(tenantId), ct));

    [HttpGet("kpis")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetKpis([FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await guardianRepo.GetKpisAsync(ResolveScopedTenantId(tenantId), ct));

    [HttpGet("packages")]
    [RequirePermission(GuardianPermissions.View)]
    public IActionResult GetPackages()
        => Ok(GuardianPackageCatalog.All);

    [HttpGet("alerts")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetAlerts(
        [FromQuery] int? tenantId,
        [FromQuery] string? status,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
        => Ok(await guardianRepo.GetAlertsAsync(ResolveScopedTenantId(tenantId), status, limit, ct));

    [HttpPost("alerts/{id:long}/acknowledge")]
    [RequirePermission(GuardianPermissions.Acknowledge)]
    public async Task<IActionResult> AcknowledgeAlert(long id, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var ok = await guardianRepo.AcknowledgeAlertAsync(ResolveScopedTenantId(tenantId), id, ResolveActor(), ct);
        return ok ? Ok(new { acknowledged = true }) : NotFound();
    }

    [HttpPost("alerts/{id:long}/resolve")]
    [RequirePermission(GuardianPermissions.Acknowledge)]
    public async Task<IActionResult> ResolveAlert(long id, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var ok = await guardianRepo.ResolveAlertAsync(ResolveScopedTenantId(tenantId), id, ResolveActor(), ct);
        return ok ? Ok(new { resolved = true }) : NotFound();
    }

    [HttpGet("vehicles/{vehicleId:int}/profile")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetVehicleProfile(
        int vehicleId, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await guardianRepo.GetOrCreateProfileAsync(ResolveRequiredTenantId(tenantId), vehicleId, ct));

    [HttpPut("vehicles/{vehicleId:int}/profile")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> UpsertVehicleProfile(
        int vehicleId,
        [FromBody] UpsertVehicleSecurityProfileDto dto,
        [FromQuery] int? tenantId,
        CancellationToken ct)
        => Ok(await guardianRepo.UpsertProfileAsync(ResolveRequiredTenantId(tenantId), vehicleId, dto, ct));

    /// <summary>Who Guardian alerts first for this vehicle (null owner → the tenant's OWNER users).</summary>
    [HttpGet("vehicles/{vehicleId:int}/owner")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetVehicleOwner(
        int vehicleId, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await guardianRepo.GetOwnerAsync(ResolveRequiredTenantId(tenantId), vehicleId, ct));

    [HttpPut("vehicles/{vehicleId:int}/owner")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> SetVehicleOwner(
        int vehicleId,
        [FromBody] SetVehicleSecurityOwnerRequest request,
        [FromQuery] int? tenantId,
        CancellationToken ct)
    {
        try
        {
            return Ok(await guardianRepo.SetOwnerAsync(ResolveRequiredTenantId(tenantId), vehicleId, request, ct));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("rules")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetRules([FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await guardianRepo.GetRulesAsync(ResolveScopedTenantId(tenantId), ct));

    [HttpPut("rules/{ruleId:int}")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> UpdateRule(
        int ruleId, [FromBody] UpdateSecurityRuleRequest request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var updated = await guardianRepo.UpdateRuleAsync(ResolveScopedTenantId(tenantId), ruleId, request, ct);
        return updated is not null ? Ok(updated) : NotFound();
    }

    [HttpGet("tamper-events")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetTamperEvents(
        [FromQuery] int? tenantId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await guardianRepo.GetTamperEventsAsync(ResolveScopedTenantId(tenantId), limit, ct));

    [HttpPost("events/evaluate")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> EvaluateEvent(
        [FromBody] EvaluateSecurityEventRequest request,
        [FromQuery] int? tenantId,
        CancellationToken ct)
        => Ok(await guardianRepo.EvaluateAndRecordEventAsync(ResolveRequiredTenantId(tenantId), request, ct));
}
