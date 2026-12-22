using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Read-only history over notification delivery attempts (both Guardian and ERP pipelines)
/// and over the decision-engine audit (Suppress / Correlate / Skip). Powers the
/// /notifications/history page in the ERP so ops can answer "did the SMS go out and what
/// did the gateway say?" and "which events got silenced and why?" without running SQL
/// against production.
///
/// No new storage — Branch 4 is pure read. Permissions reuse Notification.View.
/// </summary>
[Authorize]
[ApiController]
[Route("api/notifications/history")]
public class NotificationHistoryController(
    INotificationHistoryRepository history,
    ITenantContext tenantContext) : ControllerBase
{
    private const int MaxSummaryDays = 92;

    private int ResolveTenantIdOrThrow()
        => tenantContext.TenantId
           ?? throw new UnauthorizedAccessException("Tenant context is required.");

    [HttpGet("deliveries")]
    [RequirePermission(NotificationPermissions.View)]
    public async Task<IActionResult> GetDeliveries(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] string? channel,
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var query = new NotificationHistoryQuery(
            ResolveTenantIdOrThrow(), fromDate, toDate, channel, status, search, page, pageSize, reason);
        return Ok(await history.GetDeliveriesAsync(query, cancellationToken));
    }

    /// <summary>Outcomes per channel and the causes behind what did not arrive. Default: the last 7 days; at most 92.</summary>
    [HttpGet("summary")]
    [RequirePermission(NotificationPermissions.View)]
    public async Task<IActionResult> GetSummary(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        CancellationToken cancellationToken = default)
    {
        var to = toDate ?? DateTime.UtcNow;
        var from = fromDate ?? to.AddDays(-7);
        if (from < to.AddDays(-MaxSummaryDays))
            from = to.AddDays(-MaxSummaryDays);
        return Ok(await history.GetSummaryAsync(ResolveTenantIdOrThrow(), from, to, cancellationToken));
    }

    [HttpGet("suppressions")]
    [RequirePermission(NotificationPermissions.View)]
    public async Task<IActionResult> GetSuppressions(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] string? decision,   // "status" on the wire would be misleading for AiDecisionAudit
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var query = new NotificationHistoryQuery(
            ResolveTenantIdOrThrow(), fromDate, toDate, Channel: null, Status: decision, Search: search, page, pageSize);
        return Ok(await history.GetSuppressionsAsync(query, cancellationToken));
    }
}
