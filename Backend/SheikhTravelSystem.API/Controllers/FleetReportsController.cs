using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Reports.Fleet;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Fleet-wide reports (Trip, Vehicle, Driver, Fuel, Speed, Idle, Stop, Event, Alert, Maintenance) —
/// one self-describing endpoint, see GetFleetReportQueryHandler for per-report-type builders.
/// Excludes Driver — fleet-wide reports aren't appropriate for that role.
/// </summary>
[Authorize]
[RequireProduct("ANALYTICS", LogFirst = true)]
[RequirePermission(AnalyticsPermissions.ReportView)]
[Route("api/fleet-reports")]
public class FleetReportsController : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> GetReport([FromQuery] GetFleetReportQuery query)
        => Ok(await Mediator.Send(query));
}
