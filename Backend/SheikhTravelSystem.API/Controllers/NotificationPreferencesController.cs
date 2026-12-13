using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Per-tenant notification preferences — the backing API for the ERP /settings/notifications
/// grid. GET lists what's been customised; PUT/DELETE change a single event row. The ERP UI
/// then lets the admin flip SMS/Push/Web per event and set a quiet-hours window that silences
/// SMS at night without touching push/web. Critical security events still fire through the
/// CriticalOverride flag.
/// </summary>
[Authorize]
[ApiController]
// Not "api/notifications/preferences": NotificationsController already serves that path
// for each user's own channel switches.
[Route("api/notifications/event-preferences")]
public class NotificationPreferencesController(
    INotificationPreferencesRepository preferences,
    ITenantContext tenantContext,
    ICurrentUserService currentUser) : ControllerBase
{
    private int ResolveTenantIdOrThrow()
        => tenantContext.TenantId
           ?? throw new UnauthorizedAccessException("Tenant context is required.");

    private string ResolveActor() =>
        User.FindFirst(ClaimTypes.Email)?.Value
        ?? currentUser.UserId?.ToString()
        ?? "operator";

    [HttpGet]
    [RequirePermission(NotificationPermissions.View)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
        => Ok(await preferences.ListAsync(ResolveTenantIdOrThrow(), cancellationToken));

    [HttpPut("{eventCode}")]
    [RequirePermission(NotificationPermissions.Manage)]
    public async Task<IActionResult> Upsert(
        string eventCode,
        [FromBody] UpsertNotificationPreferenceRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(eventCode))
            return BadRequest(new { error = "eventCode is required." });

        try
        {
            var row = await preferences.UpsertAsync(
                ResolveTenantIdOrThrow(), eventCode, request, ResolveActor(), cancellationToken);
            return Ok(row);
        }
        catch (ArgumentException ex)
        {
            // Validation error from the repo (quiet-hour range, half-set window) → 400.
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("{eventCode}")]
    [RequirePermission(NotificationPermissions.Manage)]
    public async Task<IActionResult> Delete(string eventCode, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(eventCode))
            return BadRequest(new { error = "eventCode is required." });

        await preferences.DeleteAsync(ResolveTenantIdOrThrow(), eventCode, ResolveActor(), cancellationToken);
        return NoContent();
    }
}
