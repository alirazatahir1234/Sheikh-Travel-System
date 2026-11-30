using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Called with the "Act as" token itself. Starting a session is under /api/tenants/{id}/impersonation.
/// </summary>
[Authorize]
[Route("api/impersonation")]
public class ImpersonationController : BaseApiController
{
    [HttpPost("stop")]
    public async Task<IActionResult> Stop()
        => Ok(await Mediator.Send(new StopImpersonationCommand()));
}
