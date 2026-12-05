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
public class GuardianAiPhase3Controller(
    IGuardianPhase3Repository phase3Repo,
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

    [HttpGet("device-health")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetDeviceHealth(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await phase3Repo.GetDeviceHealthHistoryAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));

    [HttpPost("device-health")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> RecordDeviceHealth(
        [FromBody] RecordDeviceHealthRequest request, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await phase3Repo.RecordDeviceHealthAsync(ResolveRequiredTenantId(tenantId), request, ct));

    [HttpPost("anomalies/analyze")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> AnalyzeAnomaly(
        [FromBody] GpsAnomalyCheckRequest request, [FromQuery] int? tenantId, CancellationToken ct)
        => Ok(await phase3Repo.AnalyzeAndRecordAnomalyAsync(ResolveRequiredTenantId(tenantId), request, ct));

    [HttpGet("immobilization/commands")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetImmobilizationCommands(
        [FromQuery] int? tenantId, [FromQuery] int? vehicleId, [FromQuery] int limit = 100, CancellationToken ct = default)
        => Ok(await phase3Repo.GetImmobilizationCommandsAsync(ResolveScopedTenantId(tenantId), vehicleId, limit, ct));

    [HttpPost("immobilization/request")]
    [RequirePermission(GuardianPermissions.Immobilize)]
    public async Task<IActionResult> RequestImmobilization(
        [FromBody] RequestImmobilizationDto request, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var actor = currentUser.Email ?? currentUser.UserId.ToString() ?? "super-admin";
        return Ok(await phase3Repo.RequestImmobilizationAsync(ResolveRequiredTenantId(tenantId), request, actor, ct));
    }

    [HttpPost("immobilization/{id:long}/acknowledge")]
    [RequirePermission(GuardianPermissions.Immobilize)]
    public async Task<IActionResult> AcknowledgeImmobilization(long id, [FromQuery] int? tenantId, CancellationToken ct)
    {
        var actor = currentUser.Email ?? currentUser.UserId.ToString() ?? "super-admin";
        var ok = await phase3Repo.AcknowledgeImmobilizationCommandAsync(ResolveScopedTenantId(tenantId), id, actor, ct);
        return ok ? Ok(new { acknowledged = true }) : NotFound();
    }
}
