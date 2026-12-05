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
        => Ok(await protectionRepo.GetDeviceHealthHistoryAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));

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

    [HttpGet("immobilization/commands")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetImmobilizationCommands(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await protectionRepo.GetImmobilizationCommandsAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));

    [HttpPost("immobilization/request")]
    [RequirePermission(GuardianPermissions.Immobilize)]
    public async Task<IActionResult> RequestImmobilization(
        [FromBody] RequestImmobilizationDto request, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await protectionRepo.RequestImmobilizationAsync(
            ResolveRequiredTenantId(tenantId), request, ResolveActor("super-admin"), ct));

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
        => Ok(await incidentRepo.GetOperatorsAsync(ResolveScopedTenantId(tenantId), ct));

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
}
