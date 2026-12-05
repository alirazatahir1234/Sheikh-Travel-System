using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.API.Controllers;

[Authorize]
[ApiController]
[Route("api/guardian-ai")]
public class GuardianAiController(
    IGuardianSecurityRepository guardianRepo,
    ICurrentUserService currentUser,
    ITenantContext tenantContext) : BaseApiController
{
    private int? ResolveScopedTenantId(int? requestedTenantId)
    {
        if (currentUser.IsPlatformSuperAdmin)
            return requestedTenantId;
        return tenantContext.TenantId;
    }

    private int ResolveRequiredTenantId(int? requestedTenantId)
    {
        if (currentUser.IsPlatformSuperAdmin && requestedTenantId is > 0)
            return requestedTenantId.Value;
        return tenantContext.TenantId
            ?? throw new UnauthorizedAccessException("Tenant context is required.");
    }

    [HttpGet("overview")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetOverview([FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await guardianRepo.GetOverviewAsync(ResolveScopedTenantId(tenantId), ct));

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
        var actor = User.FindFirst(ClaimTypes.Email)?.Value ?? currentUser.UserId?.ToString() ?? "operator";
        var ok = await guardianRepo.AcknowledgeAlertAsync(ResolveScopedTenantId(tenantId), id, actor, ct);
        return ok ? Ok(new { acknowledged = true }) : NotFound();
    }

    [HttpPost("alerts/{id:long}/resolve")]
    [RequirePermission(GuardianPermissions.Acknowledge)]
    public async Task<IActionResult> ResolveAlert(long id, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var actor = User.FindFirst(ClaimTypes.Email)?.Value ?? currentUser.UserId?.ToString() ?? "operator";
        var ok = await guardianRepo.ResolveAlertAsync(ResolveScopedTenantId(tenantId), id, actor, ct);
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

    [HttpGet("kpis")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetKpis([FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await guardianRepo.GetKpisAsync(ResolveScopedTenantId(tenantId), ct));
}
