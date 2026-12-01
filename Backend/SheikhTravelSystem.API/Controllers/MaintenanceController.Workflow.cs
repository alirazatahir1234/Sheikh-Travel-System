using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.MaintenanceModule;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// SG-25 maintenance v2 endpoints for the Fleet v2 "Service" screens (api/maintenance/...).
/// Tenant is resolved from the JWT by ITenantContext; no route or query carries a tenant id.
/// </summary>
public partial class MaintenanceController
{
    /// <summary>Overview cards + issue queue. from/to = spend window in UTC (both or neither; default this month).</summary>
    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("overview")]
    public async Task<IActionResult> GetOverview([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await Mediator.Send(new GetMaintenanceOverviewQuery(from, to)));

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("predictions")]
    public async Task<IActionResult> GetPredictions()
        => Ok(await Mediator.Send(new GetMaintenancePredictionsQuery()));

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("vehicles/{vehicleId:int}/profile")]
    public async Task<IActionResult> GetVehicleProfile(int vehicleId)
        => Ok(await Mediator.Send(new GetVehicleMaintenanceProfileQuery(vehicleId)));

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("work-orders/{id:int}/workflow")]
    public async Task<IActionResult> GetWorkOrderWorkflow(int id)
        => Ok(await Mediator.Send(new GetWorkOrderWorkflowQuery(id)));

    [RequirePermission(MaintenancePermissions.RequestApprove)]
    [HttpPost("work-orders/{id:int}/approve")]
    public async Task<IActionResult> ApproveWorkOrder(int id)
        => Ok(await Mediator.Send(new ApproveWorkOrderCommand(id)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPut("work-orders/{id:int}/workflow")]
    public async Task<IActionResult> UpdateWorkOrderWorkflow(int id, [FromBody] UpdateWorkOrderWorkflowDto body)
        => Ok(await Mediator.Send(new UpdateWorkOrderWorkflowCommand(id, body)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpPost("work-orders/{id:int}/items")]
    public async Task<IActionResult> AddWorkOrderItem(int id, [FromBody] AddWorkOrderItemDto body)
        => Ok(await Mediator.Send(new AddWorkOrderItemCommand(id, body)));

    [RequirePermission(MaintenancePermissions.WorkOrderManage)]
    [HttpDelete("work-orders/{id:int}/items/{itemId:int}")]
    public async Task<IActionResult> DeleteWorkOrderItem(int id, int itemId)
        => Ok(await Mediator.Send(new DeleteWorkOrderItemCommand(id, itemId)));

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("programs")]
    public async Task<IActionResult> GetPrograms()
        => Ok(await Mediator.Send(new ListMaintenanceProgramsQuery()));

    [RequirePermission(MaintenancePermissions.View)]
    [HttpGet("programs/{id:int}")]
    public async Task<IActionResult> GetProgram(int id)
        => Ok(await Mediator.Send(new GetMaintenanceProgramQuery(id)));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpPost("programs")]
    public async Task<IActionResult> CreateProgram([FromBody] SaveMaintenanceProgramDto body)
        => Ok(await Mediator.Send(new CreateMaintenanceProgramCommand(body)));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpPut("programs/{id:int}")]
    public async Task<IActionResult> UpdateProgram(int id, [FromBody] SaveMaintenanceProgramDto body)
        => Ok(await Mediator.Send(new UpdateMaintenanceProgramCommand(id, body)));

    [RequirePermission(MaintenancePermissions.Manage)]
    [HttpPost("programs/{id:int}/attach")]
    public async Task<IActionResult> AttachProgram(int id, [FromBody] AttachMaintenanceProgramDto body)
        => Ok(await Mediator.Send(new AttachMaintenanceProgramCommand(id, body)));
}
