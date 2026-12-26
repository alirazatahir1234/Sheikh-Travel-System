using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.API.Middleware;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GuardianAi;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Unified SheikhGo Guardian AI API controller (split into cohesive partial files by domain:
/// core overview/alerts/profiles/preferences/rules/KPIs, incidents/escalation/contacts/webhooks,
/// and protection/immobilization/SOC).
/// </summary>
[Authorize]
[RequireProduct(TenantModuleCatalog.GpsModuleCode)]
[ApiController]
[Route("api/guardian-ai")]
public partial class GuardianAiController(
    IGuardianSecurityRepository guardianRepo,
    IGuardianPhase2Repository incidentRepo,
    IGuardianPhase3Repository protectionRepo,
    SheikhTravelSystem.Infrastructure.Services.GuardianAi.IGuardianEntitlementService guardianEntitlements,
    ICurrentUserService currentUser,
    ITenantContext tenantContext,
    IAuditEngine auditEngine) : BaseApiController
{
    /// <summary>
    /// Company scope for Guardian lists, summaries and by-id actions. Null means every company, which only
    /// platform staff can get, and only while they have not picked a company.
    /// </summary>
    private int? ResolveScopedTenantId(int? requestedTenantId)
    {
        // Company users: always their own company. A request without a company must never widen to "all".
        if (!currentUser.IsPlatformSuperAdmin)
            return tenantContext.TenantId
                ?? throw new UnauthorizedAccessException("Tenant context is required.");

        if (requestedTenantId.HasValue)
            return requestedTenantId;

        // Platform staff who picked a company in the header see that company only, like every other module.
        return HasSelectedCompanyHeader() ? tenantContext.TenantId : null;
    }

    /// <summary>
    /// True when the request carries the company the caller picked (X-Tenant-Id). The middleware has already
    /// checked that company and put it in the tenant context, so the header is only read as a yes/no here.
    /// </summary>
    private bool HasSelectedCompanyHeader()
    {
        var headers = HttpContext?.Request.Headers;
        return headers is not null
            && tenantContext.TenantId is int scopedTenantId
            && headers.TryGetValue(TenantResolutionMiddleware.TenantIdHeader, out var raw)
            && int.TryParse(raw.FirstOrDefault(), out var selectedTenantId)
            && selectedTenantId == scopedTenantId;
    }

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

    /// <summary>
    /// Records an audit trail entry whenever a Platform SuperAdmin performs a cross-tenant read
    /// via the ?tenantId= query parameter (both SecurityAuditLogs and central AuditEvents).
    /// </summary>
    private async Task AuditCrossTenantReadIfApplicableAsync(
        int? requestedTenantId, string resource, CancellationToken ct)
    {
        if (!currentUser.IsPlatformSuperAdmin || requestedTenantId is not > 0)
            return;
        if (tenantContext.TenantId.HasValue && tenantContext.TenantId.Value == requestedTenantId.Value)
            return;

        var actor = ResolveActor("super-admin");
        await guardianRepo.WriteAuditAsync(
            requestedTenantId.Value,
            vehicleId: null,
            incidentId: null,
            alertId: null,
            action: "SuperAdminCrossTenantRead",
            actor: actor,
            details: $"Platform SuperAdmin read Guardian AI '{resource}' for tenant #{requestedTenantId.Value}.",
            ct: ct);

        await auditEngine.RecordAsync(new AuditEventWrite(
            EventKey: "guardian.cross_tenant_read",
            EntityType: "GuardianAi",
            Action: resource,
            Message: $"Platform SuperAdmin read Guardian AI '{resource}' for tenant #{requestedTenantId.Value}.",
            TenantId: requestedTenantId.Value,
            TargetTenantId: requestedTenantId.Value,
            ActorTenantId: tenantContext.TenantId,
            UserId: currentUser.UserId,
            IpAddress: HttpContext?.Connection.RemoteIpAddress?.ToString(),
            UserAgent: HttpContext?.Request.Headers.UserAgent.ToString()), ct);
    }

    [HttpGet("overview")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetOverview([FromQuery] int? tenantId, CancellationToken ct)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "overview", ct);
        return Ok(await guardianRepo.GetOverviewAsync(ResolveScopedTenantId(tenantId), ct));
    }

    [HttpGet("kpis")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetKpis([FromQuery] int? tenantId, CancellationToken ct)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "kpis", ct);
        return Ok(await guardianRepo.GetKpisAsync(ResolveScopedTenantId(tenantId), ct));
    }

    [HttpGet("packages")]
    [RequirePermission(GuardianPermissions.View)]
    public IActionResult GetPackages()
        => Ok(GuardianPackageCatalog.All);

    [HttpGet("entitlement")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetActiveEntitlement([FromQuery] int? tenantId, CancellationToken ct)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "entitlement", ct);
        return Ok(await guardianEntitlements.ResolveTierAsync(ResolveRequiredTenantId(tenantId), ct));
    }

    [HttpGet("alerts")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetAlerts(
        [FromQuery] int? tenantId,
        [FromQuery] string? status,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "alerts", ct);
        return Ok(await guardianRepo.GetAlertsAsync(ResolveScopedTenantId(tenantId), status, limit, ct));
    }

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
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, $"vehicles/{vehicleId}/profile", ct);
        return Ok(await guardianRepo.GetOrCreateProfileAsync(ResolveRequiredTenantId(tenantId), vehicleId, ct));
    }

    [HttpPut("vehicles/{vehicleId:int}/profile")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> UpsertVehicleProfile(
        int vehicleId,
        [FromBody] UpsertVehicleSecurityProfileDto dto,
        [FromQuery] int? tenantId,
        CancellationToken ct)
        => Ok(await guardianRepo.UpsertProfileAsync(ResolveRequiredTenantId(tenantId), vehicleId, dto, ResolveActor(), ct));

    /// <summary>Who Guardian alerts first for this vehicle (null owner → active rental → assigned driver → tenant OWNER).</summary>
    [HttpGet("vehicles/{vehicleId:int}/owner")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetVehicleOwner(
        int vehicleId, [FromQuery] int? tenantId, CancellationToken ct)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, $"vehicles/{vehicleId}/owner", ct);
        return Ok(await guardianRepo.GetOwnerAsync(ResolveRequiredTenantId(tenantId), vehicleId, ct));
    }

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
            return Ok(await guardianRepo.SetOwnerAsync(ResolveRequiredTenantId(tenantId), vehicleId, request, ResolveActor(), ct));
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

    /// <summary>Customer notification preferences: channel opt-outs, quiet hours, language, and voice-call consent.</summary>
    [HttpGet("preferences")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetNotificationPreferences(
        [FromQuery] int? vehicleId, [FromQuery] int? tenantId, CancellationToken ct)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "preferences", ct);
        return Ok(await guardianRepo.GetNotificationPreferenceAsync(
            ResolveRequiredTenantId(tenantId), currentUser.UserId, vehicleId, ct));
    }

    [HttpPut("preferences")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> UpsertNotificationPreferences(
        [FromBody] UpsertGuardianNotificationPreferenceRequest request,
        [FromQuery] int? tenantId,
        CancellationToken ct)
    {
        try
        {
            return Ok(await guardianRepo.UpsertNotificationPreferenceAsync(
                ResolveRequiredTenantId(tenantId), currentUser.UserId, request, ResolveActor(), ct));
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
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "rules", ct);
        return Ok(await guardianRepo.GetRulesAsync(ResolveScopedTenantId(tenantId), ct));
    }

    [HttpPut("rules/{ruleId:int}")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> UpdateRule(
        int ruleId, [FromBody] UpdateSecurityRuleRequest request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var updated = await guardianRepo.UpdateRuleAsync(ResolveScopedTenantId(tenantId), ruleId, request, ResolveActor(), ct);
        return updated is not null ? Ok(updated) : NotFound();
    }

    [HttpGet("tamper-events")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetTamperEvents(
        [FromQuery] int? tenantId, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "tamper-events", ct);
        return Ok(await guardianRepo.GetTamperEventsAsync(ResolveScopedTenantId(tenantId), limit, ct));
    }

    [HttpPost("events/evaluate")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> EvaluateEvent(
        [FromBody] EvaluateSecurityEventRequest request,
        [FromQuery] int? tenantId,
        CancellationToken ct)
        => Ok(await guardianRepo.EvaluateAndRecordEventAsync(ResolveRequiredTenantId(tenantId), request, ct));
}
