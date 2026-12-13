using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.API.Controllers;

public partial class GuardianAiController
{
    [HttpGet("device-health")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetDeviceHealth(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "device-health", ct);
        return Ok(await protectionRepo.GetDeviceHealthHistoryAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));
    }

    [HttpPost("device-health")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> RecordDeviceHealth(
        [FromBody] RecordDeviceHealthRequest request, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await protectionRepo.RecordDeviceHealthAsync(ResolveRequiredTenantId(tenantId), request, ct));

    [HttpPost("anomalies/analyze")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> AnalyzeAnomaly(
        [FromBody] GpsAnomalyCheckRequest request, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await protectionRepo.AnalyzeAndRecordAnomalyAsync(ResolveRequiredTenantId(tenantId), request, ct));

    [HttpGet("unknown-alarms")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetUnknownAlarmLogs(
        [FromQuery] int? tenantId, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "unknown-alarms", ct);
        return Ok(await protectionRepo.GetUnknownAlarmLogsAsync(ResolveScopedTenantId(tenantId), limit, ct));
    }

    [HttpGet("immobilization/commands")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetImmobilizationCommands(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "immobilization/commands", ct);
        return Ok(await protectionRepo.GetImmobilizationCommandsAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));
    }

    [HttpPost("immobilization/request")]
    [RequirePermission(GuardianPermissions.Immobilize)]
    public async Task<IActionResult> RequestImmobilization(
        [FromBody] RequestImmobilizationDto request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var effectiveTenantId = ResolveRequiredTenantId(tenantId);
        if (!currentUser.IsPlatformSuperAdmin)
        {
            var tier = await guardianEntitlements.ResolveTierAsync(effectiveTenantId, ct);
            if (!tier.IncludesSafeRemoteImmobilization)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    message = $"Safe remote immobilization requires the Guardian Enterprise package (current tier: {tier.Name})."
                });
            }
        }

        return Ok(await protectionRepo.RequestImmobilizationAsync(
            effectiveTenantId, request, ResolveActor("super-admin"), ct));
    }

    /// <summary>Second-person approval required before an engineStop command is queued for Traccar dispatch.</summary>
    [HttpPost("immobilization/{id:long}/approve")]
    [RequirePermission(GuardianPermissions.Immobilize)]
    public async Task<IActionResult> ApproveImmobilization(long id, [FromQuery] int? tenantId, CancellationToken ct)
    {
        try
        {
            var approved = await protectionRepo.ApproveImmobilizationCommandAsync(
                ResolveScopedTenantId(tenantId), id, ResolveActor("super-admin"), ct);
            return approved is not null ? Ok(approved) : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("immobilization/{id:long}/acknowledge")]
    [RequirePermission(GuardianPermissions.Immobilize)]
    public async Task<IActionResult> AcknowledgeImmobilization(long id, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var ok = await protectionRepo.AcknowledgeImmobilizationCommandAsync(
            ResolveScopedTenantId(tenantId), id, ResolveActor("super-admin"), ct);
        return ok ? Ok(new { acknowledged = true }) : NotFound();
    }

    [HttpGet("operators")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetOperators([FromQuery] int? tenantId, CancellationToken ct)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "operators", ct);
        return Ok(await incidentRepo.GetOperatorsAsync(ResolveScopedTenantId(tenantId), ct));
    }

    [HttpPost("operators")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> AddOperator(
        [FromBody] CreateSecurityOperatorRequest request, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await incidentRepo.AddOperatorAsync(ResolveRequiredTenantId(tenantId), request, ct));

    [HttpPatch("operators/{operatorId:int}/duty")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> SetOperatorDuty(
        int operatorId, [FromBody] UpdateOperatorDutyRequest request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var ok = await incidentRepo.SetOperatorDutyAsync(ResolveScopedTenantId(tenantId), operatorId, request.IsOnDuty, ct);
        return ok ? Ok(new { updated = true }) : NotFound();
    }

    // ── Wave 5: Event Bus Health, Behavior Baselines & Dual/Backup Anti-Jamming Trackers ──

    [HttpGet("event-bus/status")]
    [RequirePermission(GuardianPermissions.View)]
    public IActionResult GetEventBusStatus()
        => Ok(eventBus.GetStatus());

    [HttpGet("baselines")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetBehaviorBaselines(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, CancellationToken ct)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "baselines", ct);
        return Ok(await behaviorBaselines.GetBaselinesAsync(ResolveScopedTenantId(tenantId), vehicleId, ct));
    }

    [HttpPost("baselines/{vehicleId:int}/retrain")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> RetrainBehaviorBaseline(
        int vehicleId, [FromQuery] int lookbackDays = 30, [FromQuery] int? tenantId = null, CancellationToken ct = default)
    {
        var result = await behaviorBaselines.RebuildBaselineAsync(
            ResolveRequiredTenantId(tenantId), vehicleId, lookbackDays, ct);
        return result is not null ? Ok(result) : NotFound(new { message = "Vehicle not found." });
    }

    [HttpGet("backup-trackers")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetBackupTrackers(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, CancellationToken ct)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "backup-trackers", ct);
        return Ok(await dualTrackers.GetBackupTrackersAsync(ResolveScopedTenantId(tenantId), vehicleId, ct));
    }

    [HttpPut("vehicles/{vehicleId:int}/backup-tracker")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> UpsertBackupTracker(
        int vehicleId, [FromBody] UpsertBackupTrackerRequest request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        try
        {
            return Ok(await dualTrackers.UpsertBackupTrackerAsync(
                ResolveRequiredTenantId(tenantId), vehicleId, request, ResolveActor(), ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("vehicles/{vehicleId:int}/backup-tracker/heartbeat")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> RecordBackupTrackerHeartbeat(
        int vehicleId, [FromBody] BackupTrackerHeartbeatRequest request, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await dualTrackers.RecordBackupHeartbeatAsync(ResolveRequiredTenantId(tenantId), vehicleId, request, ct));

    [HttpGet("backup-trackers/failover-logs")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetTrackerFailoverLogs(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "backup-trackers/failover-logs", ct);
        return Ok(await dualTrackers.GetFailoverLogsAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));
    }
}
