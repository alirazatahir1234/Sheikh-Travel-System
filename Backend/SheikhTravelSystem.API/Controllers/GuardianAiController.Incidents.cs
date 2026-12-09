using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.API.Controllers;

public partial class GuardianAiController
{
    [HttpGet("risk-assessments")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetRiskAssessments(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "risk-assessments", ct);
        return Ok(await incidentRepo.GetRiskAssessmentsAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));
    }

    [HttpGet("deliveries")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetDeliveries(
        [FromQuery] int? tenantId, [FromQuery] long? alertId, [FromQuery] long? incidentId, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "deliveries", ct);
        return Ok(await incidentRepo.GetDeliveriesAsync(ResolveScopedTenantId(tenantId), alertId, incidentId, limit, ct));
    }

    [HttpPost("alerts/{id:long}/escalate")]
    [RequirePermission(GuardianPermissions.Acknowledge)]
    public async Task<IActionResult> EscalateAlert(
        long id, [FromQuery] int targetLevel = 5, [FromQuery] int? tenantId = null, CancellationToken ct = default)
        => Ok(await incidentRepo.EscalateAlertAsync(ResolveScopedTenantId(tenantId), id, targetLevel, ResolveActor(), ct));

    [HttpGet("vehicles/{vehicleId:int}/emergency-contacts")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetEmergencyContacts(
        int vehicleId, [FromQuery] int? tenantId, CancellationToken ct)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, $"vehicles/{vehicleId}/emergency-contacts", ct);
        return Ok(await incidentRepo.GetEmergencyContactsAsync(ResolveRequiredTenantId(tenantId), vehicleId, ct));
    }

    [HttpPost("vehicles/{vehicleId:int}/emergency-contacts")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> AddEmergencyContact(
        int vehicleId, [FromBody] UpsertEmergencyContactDto dto, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await incidentRepo.AddEmergencyContactAsync(ResolveRequiredTenantId(tenantId), vehicleId, dto, ResolveActor(), ct));

    [HttpDelete("emergency-contacts/{contactId:int}")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> DeleteEmergencyContact(
        int contactId, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var deleted = await incidentRepo.DeleteEmergencyContactAsync(ResolveRequiredTenantId(tenantId), contactId, ResolveActor(), ct);
        return deleted ? NoContent() : NotFound();
    }

    [HttpGet("incidents")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetIncidents(
        [FromQuery] int? tenantId, [FromQuery] string? status, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "incidents", ct);
        return Ok(await incidentRepo.GetTheftIncidentsAsync(ResolveScopedTenantId(tenantId), status, limit, ct));
    }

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
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, $"incidents/{id}/locations", ct);
        return Ok(await incidentRepo.GetIncidentLocationsAsync(ResolveScopedTenantId(tenantId), id, limit, ct));
    }

    /// <summary>Exports a structured authority/police report (JSON or CSV) with incident timeline and GPS trail.</summary>
    [HttpGet("incidents/{id:long}/report")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetIncidentReport(
        long id, [FromQuery] int? tenantId, [FromQuery] string? format = "json", CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, $"incidents/{id}/report", ct);
        var report = await incidentRepo.GetIncidentReportAsync(ResolveScopedTenantId(tenantId), id, ct);
        if (report is null)
            return NotFound();

        if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            var csv = GuardianIncidentReportFormatter.ToCsv(report);
            var bytes = System.Text.Encoding.UTF8.GetBytes(csv);
            return File(bytes, "text/csv", $"{report.Incident.IncidentNumber}-report.csv");
        }

        return Ok(report);
    }

    /// <summary>Sends a high-frequency GPS reporting command to the tracker during an active theft incident.</summary>
    [HttpPost("incidents/{id:long}/high-frequency-tracking")]
    [RequirePermission(GuardianPermissions.IncidentManage)]
    public async Task<IActionResult> EnableHighFrequencyTracking(
        long id,
        [FromQuery] int intervalSeconds = 10,
        [FromQuery] int? tenantId = null,
        [FromServices] SheikhTravelSystem.Application.Features.GpsTracking.Traccar.ITraccarClient? traccar = null,
        [FromServices] SheikhTravelSystem.Application.Common.Interfaces.IDbConnectionFactory? dbFactory = null,
        CancellationToken ct = default)
    {
        var scopedTenant = ResolveScopedTenantId(tenantId);
        var report = await incidentRepo.GetIncidentReportAsync(scopedTenant, id, ct);
        if (report is null)
            return NotFound();

        var clampedInterval = Math.Clamp(intervalSeconds, 5, 60);
        var sent = false;
        if (traccar is not null && dbFactory is not null)
        {
            using var conn = dbFactory.CreateConnection();
            var traccarDeviceId = await Dapper.SqlMapper.ExecuteScalarAsync<int?>(conn, new Dapper.CommandDefinition("""
                SELECT TOP 1 gd.TraccarDeviceId
                FROM dbo.Vehicles v
                INNER JOIN dbo.GpsDevices gd ON gd.Id = v.GpsDeviceId AND gd.IsDeleted = 0
                WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                """, new { report.Incident.VehicleId, report.Incident.TenantId }, cancellationToken: ct));

            if (traccarDeviceId is > 0)
            {
                sent = await traccar.SendCommandAsync(
                    traccarDeviceId.Value,
                    "custom",
                    new Dictionary<string, object> { ["data"] = $"TIMER,{clampedInterval},{clampedInterval}#" },
                    ct);
            }
        }

        await guardianRepo.WriteAuditAsync(
            report.Incident.TenantId,
            report.Incident.VehicleId,
            report.Incident.Id,
            alertId: null,
            action: "HighFrequencyTrackingRequested",
            actor: ResolveActor(),
            details: $"High-frequency tracking ({clampedInterval}s interval) {(sent ? "dispatched to tracker" : "logged (tracker/Traccar unavailable)")}.",
            ct: ct);

        return Ok(new { incidentId = id, intervalSeconds = clampedInterval, dispatched = sent });
    }

    [HttpPost("incidents/{id:long}/share/revoke")]
    [RequirePermission(GuardianPermissions.IncidentManage)]
    public async Task<IActionResult> RevokeLiveShareLink(
        long id, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var revoked = await incidentRepo.RevokeLiveShareTokenAsync(ResolveScopedTenantId(tenantId), id, ResolveActor(), ct);
        return revoked ? Ok(new { revoked = true, revokedAtUtc = DateTime.UtcNow }) : NotFound();
    }

    [AllowAnonymous]
    [EnableRateLimiting("guardian-share")]
    [HttpGet("incidents/share/{token}")]
    public async Task<IActionResult> GetLiveSharedIncident(string token, CancellationToken ct)
    {
        var incident = await incidentRepo.GetLiveSharedIncidentAsync(token, ct);
        return incident is not null ? Ok(incident) : NotFound();
    }

    [AllowAnonymous]
    [EnableRateLimiting("guardian-webhook")]
    [HttpPost("voice/dtmf")]
    public async Task<IActionResult> HandleVoiceDtmf(
        [FromQuery] long alertId,
        [FromQuery] string? sig,
        [FromForm(Name = "Digits")] string? digits,
        [FromServices] IOptions<GuardianVoiceOptions> voiceOptions,
        CancellationToken ct)
    {
        var opts = voiceOptions.Value;
        if (!GuardianVoiceSecurity.VerifyCallbackSignature(alertId, sig, opts.AuthToken))
            return Unauthorized();

        if (!await ValidateTwilioSignatureIfRequiredAsync(opts, ct))
            return Unauthorized();

        if (digits == "1")
        {
            await guardianRepo.AcknowledgeAlertAsync(null, alertId, "voice-dtmf-owner", ct);
            return Content(
                "<Response><Say>Thank you. Your vehicle activity has been marked as authorized.</Say></Response>",
                "application/xml");
        }

        if (digits == "2")
        {
            // Confirming theft via keypad opens an active TheftIncident (with live share token) AND escalates to Level 5.
            await incidentRepo.OpenIncidentFromAlertAsync(
                alertId, "voice-dtmf-emergency", "Confirmed theft via automated voice call keypad (Press 2).", ct);
            await incidentRepo.EscalateAlertAsync(null, alertId, 5, "voice-dtmf-emergency", ct);
            return Content(
                "<Response><Say>Emergency theft incident opened. SheikhGo Security Operations Center and your emergency contacts are being notified immediately. Please contact local law enforcement.</Say></Response>",
                "application/xml");
        }

        return Content(
            "<Response><Say>Invalid selection. Escalating alert to SheikhGo Security Operations Center.</Say></Response>",
            "application/xml");
    }

    [AllowAnonymous]
    [EnableRateLimiting("guardian-webhook")]
    [HttpPost("voice/status")]
    public async Task<IActionResult> HandleVoiceStatusCallback(
        [FromQuery] long alertId,
        [FromQuery] string? sig,
        [FromForm(Name = "CallSid")] string? callSid,
        [FromForm(Name = "CallStatus")] string? callStatus,
        [FromServices] IOptions<GuardianVoiceOptions> voiceOptions,
        CancellationToken ct)
    {
        var opts = voiceOptions.Value;
        if (!GuardianVoiceSecurity.VerifyStatusCallbackSignature(alertId, sig, opts.AuthToken))
            return Unauthorized();

        if (!await ValidateTwilioSignatureIfRequiredAsync(opts, ct))
            return Unauthorized();

        await incidentRepo.HandleVoiceCallStatusAsync(alertId, callSid, callStatus, ct);
        return Ok(new { received = true });
    }

    [HttpGet("audit-logs")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] int? tenantId, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "audit-logs", ct);
        return Ok(await incidentRepo.GetAuditLogsAsync(ResolveScopedTenantId(tenantId), limit, ct));
    }

    private async Task<bool> ValidateTwilioSignatureIfRequiredAsync(
        GuardianVoiceOptions opts, CancellationToken ct)
    {
        if (!opts.RequireTwilioSignature)
            return true;

        var headerSig = Request.Headers["X-Twilio-Signature"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(headerSig))
            return false;

        var fullUrl = $"{Request.Scheme}://{Request.Host}{Request.PathBase}{Request.Path}{Request.QueryString}";
        var form = await Request.ReadFormAsync(ct);
        var pairs = form.Select(kvp => new KeyValuePair<string, string>(kvp.Key, kvp.Value.ToString()));
        return GuardianVoiceSecurity.VerifyTwilioRequestSignature(fullUrl, pairs, headerSig, opts.AuthToken);
    }
}
