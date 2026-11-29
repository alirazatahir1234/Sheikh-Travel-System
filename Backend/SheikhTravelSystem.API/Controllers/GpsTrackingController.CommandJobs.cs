using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Channels.GetCommandChannels;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.DeleteCommandAutomation;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.DeleteCommandSchedule;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.ListCommandAutomationRuns;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.ListCommandAutomations;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.ListCommandSchedules;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.RunCommandScheduleNow;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.SaveCommandAutomation;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.SaveCommandSchedule;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.SetCommandAutomationEnabled;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.SetCommandScheduleEnabled;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Command Center → Bulk &amp; schedules and Automations. The company is the signed-in user's
/// (from the token); every list and change is limited to it.
/// </summary>
public partial class GpsTrackingController
{
    [RequirePermission(GpsPermissions.CommandView)]
    [HttpGet("commands/channels")]
    public async Task<IActionResult> GetCommandChannels()
        => Ok(await Mediator.Send(new GetCommandChannelsQuery()));

    // ── Schedules ───────────────────────────────────────────────────────────

    [RequirePermission(GpsPermissions.CommandView)]
    [HttpGet("commands/schedules")]
    public async Task<IActionResult> ListCommandSchedules()
        => Ok(await Mediator.Send(new ListCommandSchedulesQuery()));

    [RequirePermission(GpsPermissions.CommandSchedule)]
    [HttpPost("commands/schedules")]
    public async Task<IActionResult> CreateCommandSchedule([FromBody] SaveCommandScheduleDto body)
        => Ok(await Mediator.Send(new SaveCommandScheduleCommand(null, body)));

    [RequirePermission(GpsPermissions.CommandSchedule)]
    [HttpPut("commands/schedules/{id:int}")]
    public async Task<IActionResult> UpdateCommandSchedule(int id, [FromBody] SaveCommandScheduleDto body)
        => Ok(await Mediator.Send(new SaveCommandScheduleCommand(id, body)));

    [RequirePermission(GpsPermissions.CommandSchedule)]
    [HttpPost("commands/schedules/{id:int}/pause")]
    public async Task<IActionResult> PauseCommandSchedule(int id)
        => Ok(await Mediator.Send(new SetCommandScheduleEnabledCommand(id, false)));

    [RequirePermission(GpsPermissions.CommandSchedule)]
    [HttpPost("commands/schedules/{id:int}/resume")]
    public async Task<IActionResult> ResumeCommandSchedule(int id)
        => Ok(await Mediator.Send(new SetCommandScheduleEnabledCommand(id, true)));

    [RequirePermission(GpsPermissions.CommandSchedule)]
    [HttpPost("commands/schedules/{id:int}/run-now")]
    public async Task<IActionResult> RunCommandScheduleNow(int id)
        => Ok(await Mediator.Send(new RunCommandScheduleNowCommand(id)));

    [RequirePermission(GpsPermissions.CommandSchedule)]
    [HttpDelete("commands/schedules/{id:int}")]
    public async Task<IActionResult> DeleteCommandSchedule(int id)
        => Ok(await Mediator.Send(new DeleteCommandScheduleCommand(id)));

    // ── Automations ─────────────────────────────────────────────────────────

    [RequirePermission(GpsPermissions.CommandView)]
    [HttpGet("commands/automations")]
    public async Task<IActionResult> ListCommandAutomations()
        => Ok(await Mediator.Send(new ListCommandAutomationsQuery()));

    [RequirePermission(GpsPermissions.CommandAutomate)]
    [HttpPost("commands/automations")]
    public async Task<IActionResult> CreateCommandAutomation([FromBody] SaveCommandAutomationDto body)
        => Ok(await Mediator.Send(new SaveCommandAutomationCommand(null, body)));

    [RequirePermission(GpsPermissions.CommandAutomate)]
    [HttpPut("commands/automations/{id:int}")]
    public async Task<IActionResult> UpdateCommandAutomation(int id, [FromBody] SaveCommandAutomationDto body)
        => Ok(await Mediator.Send(new SaveCommandAutomationCommand(id, body)));

    [RequirePermission(GpsPermissions.CommandAutomate)]
    [HttpPost("commands/automations/{id:int}/enable")]
    public async Task<IActionResult> EnableCommandAutomation(int id)
        => Ok(await Mediator.Send(new SetCommandAutomationEnabledCommand(id, true)));

    [RequirePermission(GpsPermissions.CommandAutomate)]
    [HttpPost("commands/automations/{id:int}/disable")]
    public async Task<IActionResult> DisableCommandAutomation(int id)
        => Ok(await Mediator.Send(new SetCommandAutomationEnabledCommand(id, false)));

    [RequirePermission(GpsPermissions.CommandAutomate)]
    [HttpDelete("commands/automations/{id:int}")]
    public async Task<IActionResult> DeleteCommandAutomation(int id)
        => Ok(await Mediator.Send(new DeleteCommandAutomationCommand(id)));

    [RequirePermission(GpsPermissions.CommandView)]
    [HttpGet("commands/automations/{id:int}/runs")]
    public async Task<IActionResult> ListCommandAutomationRuns(int id, [FromQuery] int take = 100)
        => Ok(await Mediator.Send(new ListCommandAutomationRunsQuery(id, take)));
}
