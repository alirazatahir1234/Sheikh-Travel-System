using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GpsTracking.TripShare;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Read-only links to one trip's playback. Creating needs Gps.TripShare (a write: the
/// link publishes data without a login, so GPS view alone is not enough); opening a link
/// needs only the token, which is signed, time-limited and scoped to one vehicle
/// and window.
/// </summary>
[Route("api/gps/trip-share")]
public class TripShareController(ITripShareService shareService) : BaseApiController
{
    [HttpPost]
    [Authorize]
    [RequirePermission(GpsPermissions.TripShare)]
    public async Task<IActionResult> Create([FromBody] CreateTripShareRequest request, CancellationToken ct)
    {
        if (request.To <= request.From || request.To - request.From > TimeSpan.FromDays(7))
        {
            return BadRequest(ApiResponse<TripShareLinkDto>.FailResponse(
                "Share window must be positive and at most 7 days."));
        }

        var link = await shareService.CreateAsync(request, ct);
        return Ok(ApiResponse<TripShareLinkDto>.SuccessResponse(link));
    }

    [HttpGet("{token}")]
    [AllowAnonymous]
    [EnableRateLimiting("portal")]
    public async Task<IActionResult> Get(string token, CancellationToken ct)
    {
        var trip = await shareService.LoadAsync(token, ct);
        return trip is null
            ? NotFound(ApiResponse<SharedTripDto>.FailResponse(
                "This trip link is invalid or has expired.", code: "trip_share_expired"))
            : Ok(ApiResponse<SharedTripDto>.SuccessResponse(trip));
    }
}
