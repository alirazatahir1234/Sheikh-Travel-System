using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Command Center endpoints. The roster lives here (guarded by Gps.CommandView) so operators who
/// may send commands no longer need Gps.DeviceManage just to see their vehicles.
/// </summary>
public partial class GpsTrackingController
{
    [RequirePermission(GpsPermissions.CommandView)]
    [HttpGet("commands/devices")]
    public async Task<IActionResult> GetCommandDevices()
        => Ok(await Mediator.Send(new GetCommandDevicesQuery()));

    [RequirePermission(GpsPermissions.CommandView)]
    [HttpGet("commands/activity")]
    public async Task<IActionResult> GetCommandActivity(
        [FromQuery] int? gpsDeviceId = null,
        [FromQuery] int? vehicleId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? commandType = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
        => Ok(await Mediator.Send(new GetCommandActivityQuery(
            gpsDeviceId, vehicleId, status, commandType, from, to, page, pageSize)));

    [RequirePermission(GpsPermissions.CommandView)]
    [HttpGet("commands/settings")]
    public async Task<IActionResult> GetCommandCenterSettings()
        => Ok(await Mediator.Send(new GetCommandCenterSettingsQuery()));

    [RequirePermission(GpsPermissions.CommandApprove)]
    [HttpPut("commands/settings")]
    public async Task<IActionResult> UpdateCommandCenterSettings([FromBody] CommandCenterSettings settings)
        => Ok(await Mediator.Send(new UpdateCommandCenterSettingsCommand(settings)));

    [RequirePermission(GpsPermissions.CommandSend)]
    [HttpPost("commands/bulk")]
    public async Task<IActionResult> BulkSendCommand([FromBody] BulkSendDeviceCommandDto body)
        => Ok(await Mediator.Send(new BulkSendDeviceCommandCommand(body)));
}
