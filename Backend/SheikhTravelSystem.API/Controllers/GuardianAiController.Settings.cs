using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.API.Controllers;

public partial class GuardianAiController
{
    /// <summary>
    /// Tenant-wide Guardian AI settings (auto-arming feature flag + default delay).
    /// SuperAdmin can read any tenant's row via ?tenantId=; others get their own.
    /// </summary>
    [HttpGet("settings")]
    [RequirePermission(GuardianPermissions.View)]
    public async Task<IActionResult> GetSettings(
        [FromQuery] int? tenantId, CancellationToken ct = default)
    {
        await AuditCrossTenantReadIfApplicableAsync(tenantId, "settings", ct);
        return Ok(await guardianRepo.GetSettingsAsync(ResolveRequiredTenantId(tenantId), ct));
    }

    [HttpPut("settings")]
    [RequirePermission(GuardianPermissions.Manage)]
    public async Task<IActionResult> UpdateSettings(
        [FromBody] UpsertGuardianAiSettingsRequest request,
        [FromQuery] int? tenantId,
        CancellationToken ct = default)
        => Ok(await guardianRepo.UpsertSettingsAsync(
            ResolveRequiredTenantId(tenantId), request, ResolveActor(), ct));
}
