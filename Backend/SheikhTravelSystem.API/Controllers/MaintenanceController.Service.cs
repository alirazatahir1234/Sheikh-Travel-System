using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Maintenance redesign: command center, the work order board with its stage gates, settings and service programs.
/// All under /api/Maintenance.
/// </summary>
public partial class MaintenanceController
{
    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("command-center")]
    public async Task<IActionResult> GetCommandCenter()
        => Ok(await Mediator.Send(new GetMaintenanceCommandCenterQuery()));

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("predictions")]
    public async Task<IActionResult> GetPredictions([FromQuery] int? branchId)
        => Ok(await Mediator.Send(new GetMaintenancePredictionsQuery(branchId)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPost("work-orders/for")]
    public async Task<IActionResult> CreateWorkOrderFor([FromBody] CreateWorkOrderForCommand body)
        => Ok(await Mediator.Send(body));

    // ── Work order board ──

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("work-orders/{id:int}/board")]
    public async Task<IActionResult> GetWorkOrderBoard(int id)
        => Ok(await Mediator.Send(new GetWorkOrderBoardQuery(id)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPost("work-orders/{id:int}/advance")]
    public async Task<IActionResult> AdvanceWorkOrder(int id)
        => Ok(await Mediator.Send(new AdvanceWorkOrderCommand(id)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPost("work-orders/{id:int}/back")]
    public async Task<IActionResult> MoveWorkOrderBack(int id, [FromBody] WorkOrderMoveDto? body)
        => Ok(await Mediator.Send(new MoveWorkOrderBackCommand(id, body?.Reason)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPost("work-orders/{id:int}/cancel")]
    public async Task<IActionResult> CancelWorkOrder(int id, [FromBody] WorkOrderMoveDto body)
        => Ok(await Mediator.Send(new CancelWorkOrderCommand(id, body.Reason ?? "")));

    [RequirePermission(MaintenancePermissions.RequestApprove)]
    [HttpPost("work-orders/{id:int}/approve")]
    public async Task<IActionResult> ApproveWorkOrder(int id)
        => Ok(await Mediator.Send(new ApproveWorkOrderCommand(id)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPut("work-orders/{id:int}/plan")]
    public async Task<IActionResult> SaveWorkOrderPlan(int id, [FromBody] SaveWorkOrderPlanDto body)
        => Ok(await Mediator.Send(new SaveWorkOrderPlanCommand(id, body)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPost("work-orders/{id:int}/lines")]
    public async Task<IActionResult> AddWorkOrderLine(int id, [FromBody] AddWorkOrderLineDto body)
        => Ok(await Mediator.Send(new AddWorkOrderLineCommand(id, body)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpDelete("work-orders/{id:int}/lines/{lineId:int}")]
    public async Task<IActionResult> RemoveWorkOrderLine(int id, int lineId)
        => Ok(await Mediator.Send(new RemoveWorkOrderLineCommand(id, lineId)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPost("work-orders/{id:int}/files")]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> UploadWorkOrderFile(int id, [FromForm] string kind, IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await Mediator.Send(new UploadWorkOrderFileCommand(
            id, kind, stream, file.FileName, file.ContentType, file.Length), cancellationToken));
    }

    // ── Settings ──

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("settings")]
    public async Task<IActionResult> GetMaintenanceSettings()
        => Ok(await Mediator.Send(new GetMaintenanceSettingsQuery()));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpPut("settings")]
    public async Task<IActionResult> SaveMaintenanceSettings([FromBody] SaveMaintenanceSettingsDto body)
        => Ok(await Mediator.Send(new SaveMaintenanceSettingsCommand(body)));

    // ── Service programs ──

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("programs")]
    public async Task<IActionResult> ListServicePrograms()
        => Ok(await Mediator.Send(new ListServiceProgramsQuery()));

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("programs/{id:int}")]
    public async Task<IActionResult> GetServiceProgram(int id)
        => Ok(await Mediator.Send(new GetServiceProgramQuery(id)));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpPost("programs")]
    public async Task<IActionResult> CreateServiceProgram([FromBody] SaveServiceProgramDto body)
        => Ok(await Mediator.Send(new CreateServiceProgramCommand(body)));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpPut("programs/{id:int}")]
    public async Task<IActionResult> UpdateServiceProgram(int id, [FromBody] SaveServiceProgramDto body)
        => Ok(await Mediator.Send(new UpdateServiceProgramCommand(id, body)));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpDelete("programs/{id:int}")]
    public async Task<IActionResult> DeleteServiceProgram(int id)
        => Ok(await Mediator.Send(new DeleteServiceProgramCommand(id)));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpPost("programs/{id:int}/vehicles")]
    public async Task<IActionResult> AttachProgramVehicles(int id, [FromBody] AttachProgramVehiclesDto body)
        => Ok(await Mediator.Send(new AttachProgramVehiclesCommand(id, body.VehicleIds)));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpDelete("programs/{id:int}/vehicles/{vehicleId:int}")]
    public async Task<IActionResult> DetachProgramVehicle(int id, int vehicleId)
        => Ok(await Mediator.Send(new DetachProgramVehicleCommand(id, vehicleId)));

    // ── AI predictions & vehicle health ──

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("ai/predictions")]
    public async Task<IActionResult> GetFleetPredictions()
        => Ok(await Mediator.Send(new GetFleetPredictionsQuery()));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPost("ai/predictions/feedback")]
    public async Task<IActionResult> SavePredictionFeedback([FromBody] PredictionFeedbackDto body)
        => Ok(await Mediator.Send(new SavePredictionFeedbackCommand(body)));

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("vehicles/{vehicleId:int}/health")]
    public async Task<IActionResult> GetVehicleHealth(int vehicleId)
        => Ok(await Mediator.Send(new GetVehicleHealthQuery(vehicleId)));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpPut("vehicles/{vehicleId:int}/profile")]
    public async Task<IActionResult> SaveVehicleMaintenanceProfile(int vehicleId, [FromBody] VehicleProfileDto body)
        => Ok(await Mediator.Send(new SaveVehicleMaintenanceProfileCommand(vehicleId, body)));
}
