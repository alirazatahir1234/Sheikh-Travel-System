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
public class GuardianAiPhase2Controller(
    IGuardianPhase2Repository phase2Repo,
    ICurrentUserService currentUser) : BaseApiController
{
    private int? ResolveScopedTenantId(int? requestedTenantId)
        => currentUser.IsPlatformSuperAdmin ? requestedTenantId : currentUser.TenantId;

    private int ResolveRequiredTenantId(int? requestedTenantId)
    {
        if (currentUser.IsPlatformSuperAdmin && requestedTenantId is > 0)
            return requestedTenantId.Value;
        return currentUser.TenantId
            ?? throw new UnauthorizedAccessException("Tenant context is required.");
    }

    [HttpGet("risk-assessments")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetRiskAssessments(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await phase2Repo.GetRiskAssessmentsAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));

    [HttpGet("deliveries")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetDeliveries(
        [FromQuery] int? tenantId, [FromQuery] long? alertId, [FromQuery] long? incidentId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await phase2Repo.GetDeliveriesAsync(ResolveScopedTenantId(tenantId), alertId, incidentId, limit, ct));

    [HttpPost("alerts/{id:long}/escalate")]
    [RequirePermission(GuardianPermissions.Acknowledge)]
    public async Task<IActionResult> EscalateAlert(
        long id, [FromQuery] int targetLevel = 5, [FromQuery] int? tenantId = null, CancellationToken ct = default)
    {
        var actor = currentUser.Email ?? currentUser.UserId.ToString() ?? "operator";
        return Ok(await phase2Repo.EscalateAlertAsync(ResolveScopedTenantId(tenantId), id, targetLevel, actor, ct));
    }

    [HttpGet("vehicles/{vehicleId:int}/emergency-contacts")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetEmergencyContacts(
        int vehicleId, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await phase2Repo.GetEmergencyContactsAsync(ResolveRequiredTenantId(tenantId), vehicleId, ct));

    [HttpPost("vehicles/{vehicleId:int}/emergency-contacts")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> AddEmergencyContact(
        int vehicleId, [FromBody] UpsertEmergencyContactDto dto, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await phase2Repo.AddEmergencyContactAsync(ResolveRequiredTenantId(tenantId), vehicleId, dto, ct));

    [HttpDelete("emergency-contacts/{contactId:int}")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> DeleteEmergencyContact(
        int contactId, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var deleted = await phase2Repo.DeleteEmergencyContactAsync(ResolveRequiredTenantId(tenantId), contactId, ct);
        return deleted ? NoContent() : NotFound();
    }

    [HttpGet("incidents")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetIncidents(
        [FromQuery] int? tenantId, [FromQuery] string? status, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await phase2Repo.GetTheftIncidentsAsync(ResolveScopedTenantId(tenantId), status, limit, ct));

    [HttpPost("incidents/report-stolen")]
    [RequirePermission(GuardianPermissions.IncidentManage)]
    public async Task<IActionResult> ReportVehicleStolen(
        [FromBody] ReportVehicleStolenRequest request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var actor = currentUser.Email ?? currentUser.UserId.ToString() ?? "owner";
        return Ok(await phase2Repo.ReportVehicleStolenAsync(
            ResolveRequiredTenantId(tenantId), currentUser.UserId, actor, request, ct));
    }

    [HttpPatch("incidents/{id:long}")]
    [RequirePermission(GuardianPermissions.IncidentManage)]
    public async Task<IActionResult> UpdateIncident(
        long id, [FromBody] UpdateTheftIncidentRequest request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var actor = currentUser.Email ?? currentUser.UserId.ToString() ?? "operator";
        var updated = await phase2Repo.UpdateTheftIncidentAsync(ResolveScopedTenantId(tenantId), id, request, actor, ct);
        return updated is not null ? Ok(updated) : NotFound();
    }

    [HttpGet("incidents/{id:long}/locations")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetIncidentLocations(
        long id, [FromQuery] int? tenantId, [FromQuery] int limit = 200, CancellationToken ct = default)
        => Ok(await phase2Repo.GetIncidentLocationsAsync(ResolveScopedTenantId(tenantId), id, limit, ct));

    [AllowAnonymous]
    [HttpGet("incidents/share/{token}")]
    public async Task<IActionResult> GetLiveSharedIncident(string token, CancellationToken ct)
    {
        var incident = await phase2Repo.GetLiveSharedIncidentAsync(token, ct);
        return incident is not null ? Ok(incident) : NotFound();
    }

    [HttpGet("audit-logs")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] int? tenantId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await phase2Repo.GetAuditLogsAsync(ResolveScopedTenantId(tenantId), limit, ct));
}
