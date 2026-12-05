using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.API.Controllers;

public partial class GuardianAiController
{
    [HttpGet("risk-assessments")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetRiskAssessments(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await incidentRepo.GetRiskAssessmentsAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));

    [HttpGet("deliveries")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetDeliveries(
        [FromQuery] int? tenantId, [FromQuery] long? alertId, [FromQuery] long? incidentId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await incidentRepo.GetDeliveriesAsync(ResolveScopedTenantId(tenantId), alertId, incidentId, limit, ct));

    [HttpPost("alerts/{id:long}/escalate")]
    [RequirePermission(GuardianPermissions.Acknowledge)]
    public async Task<IActionResult> EscalateAlert(
        long id, [FromQuery] int targetLevel = 5, [FromQuery] int? tenantId = null, CancellationToken ct = default)
        => Ok(await incidentRepo.EscalateAlertAsync(ResolveScopedTenantId(tenantId), id, targetLevel, ResolveActor(), ct));

    [HttpGet("vehicles/{vehicleId:int}/emergency-contacts")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetEmergencyContacts(
        int vehicleId, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await incidentRepo.GetEmergencyContactsAsync(ResolveRequiredTenantId(tenantId), vehicleId, ct));

    [HttpPost("vehicles/{vehicleId:int}/emergency-contacts")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> AddEmergencyContact(
        int vehicleId, [FromBody] UpsertEmergencyContactDto dto, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await incidentRepo.AddEmergencyContactAsync(ResolveRequiredTenantId(tenantId), vehicleId, dto, ct));

    [HttpDelete("emergency-contacts/{contactId:int}")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> DeleteEmergencyContact(
        int contactId, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var deleted = await incidentRepo.DeleteEmergencyContactAsync(ResolveRequiredTenantId(tenantId), contactId, ct);
        return deleted ? NoContent() : NotFound();
    }

    [HttpGet("incidents")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetIncidents(
        [FromQuery] int? tenantId, [FromQuery] string? status, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await incidentRepo.GetTheftIncidentsAsync(ResolveScopedTenantId(tenantId), status, limit, ct));

    [HttpPost("incidents/report-stolen")]
    [RequirePermission(GuardianPermissions.IncidentManage)]
    public async Task<IActionResult> ReportVehicleStolen(
        [FromBody] ReportVehicleStolenRequest request, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await incidentRepo.ReportVehicleStolenAsync(
            ResolveRequiredTenantId(tenantId), currentUser.UserId, ResolveActor("owner"), request, ct));

    [HttpPatch("incidents/{id:long}")]
    [RequirePermission(GuardianPermissions.IncidentManage)]
    public async Task<IActionResult> UpdateIncident(
        long id, [FromBody] UpdateTheftIncidentRequest request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var updated = await incidentRepo.UpdateTheftIncidentAsync(ResolveScopedTenantId(tenantId), id, request, ResolveActor(), ct);
        return updated is not null ? Ok(updated) : NotFound();
    }

    [HttpPost("incidents/{id:long}/assign-operator")]
    [RequirePermission(GuardianPermissions.IncidentManage)]
    public async Task<IActionResult> AssignOperatorToIncident(
        long id, [FromBody] AssignIncidentOperatorRequest request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var updated = await incidentRepo.AssignOperatorToIncidentAsync(
            ResolveScopedTenantId(tenantId), id, request.OperatorId, ResolveActor(), ct);
        return updated is not null ? Ok(updated) : NotFound();
    }

    [HttpGet("incidents/{id:long}/locations")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetIncidentLocations(
        long id, [FromQuery] int? tenantId, [FromQuery] int limit = 200, CancellationToken ct = default)
        => Ok(await incidentRepo.GetIncidentLocationsAsync(ResolveScopedTenantId(tenantId), id, limit, ct));

    [AllowAnonymous]
    [HttpGet("incidents/share/{token}")]
    public async Task<IActionResult> GetLiveSharedIncident(string token, CancellationToken ct)
    {
        var incident = await incidentRepo.GetLiveSharedIncidentAsync(token, ct);
        return incident is not null ? Ok(incident) : NotFound();
    }

    [AllowAnonymous]
    [HttpPost("voice/dtmf")]
    public async Task<IActionResult> HandleVoiceDtmf(
        [FromQuery] long alertId,
        [FromQuery] string? sig,
        [FromForm(Name = "Digits")] string? digits,
        [FromServices] Microsoft.Extensions.Options.IOptions<SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianVoiceOptions> voiceOptions,
        CancellationToken ct)
    {
        if (!SheikhTravelSystem.Infrastructure.Services.GuardianAi.GuardianVoiceSecurity.VerifyCallbackSignature(
                alertId, sig, voiceOptions.Value.AuthToken))
        {
            return Unauthorized();
        }

        if (digits == "1")
        {
            await guardianRepo.AcknowledgeAlertAsync(null, alertId, "voice-dtmf-owner", ct);
            return Content(
                "<Response><Say>Thank you. Your vehicle activity has been marked as authorized.</Say></Response>",
                "application/xml");
        }

        if (digits == "2")
        {
            await incidentRepo.EscalateAlertAsync(null, alertId, 5, "voice-dtmf-emergency", ct);
            return Content(
                "<Response><Say>Emergency confirmed. SheikhGo Security Operations Center and your emergency contacts are being notified immediately. Please contact local law enforcement.</Say></Response>",
                "application/xml");
        }

        return Content(
            "<Response><Say>Invalid selection. Escalating alert to SheikhGo Security Operations Center.</Say></Response>",
            "application/xml");
    }

    [HttpGet("audit-logs")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] int? tenantId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await incidentRepo.GetAuditLogsAsync(ResolveScopedTenantId(tenantId), limit, ct));
}
