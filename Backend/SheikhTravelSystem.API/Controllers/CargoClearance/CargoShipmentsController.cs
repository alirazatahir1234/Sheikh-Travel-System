using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.API.Controllers.CargoClearance;

/// <summary>
/// CargoClear ERP shipments, importers CRM, PSW trader authorizations, tracking, follow-ups, and demurrage.
/// </summary>
[Authorize]
[RequireModule(TenantModuleCatalog.CargoClearanceModuleCode)]
[RequirePermission(CargoClearancePermissions.View)]
[Route("api/cargo-clearance")]
public sealed class CargoShipmentsController : BaseApiController
{
    [HttpGet("dashboard/summary")]
    public async Task<IActionResult> GetDashboardSummary(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoDashboardSummaryQuery(), ct));

    // Importers & PSW Authorizations
    [HttpGet("importers")]
    public async Task<IActionResult> GetImporters([FromQuery] string? search, [FromQuery] bool? isActive, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoImportersQuery(search, isActive), ct));

    [HttpGet("importers/{id:int}")]
    public async Task<IActionResult> GetImporterById(int id, CancellationToken ct)
    {
        var importer = await Mediator.Send(new GetCargoImporterByIdQuery(id), ct);
        return importer is null ? NotFound() : Ok(importer);
    }

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("importers")]
    public async Task<IActionResult> CreateImporter([FromBody] CreateCargoImporterCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return CreatedAtAction(nameof(GetImporterById), new { id }, new { id });
    }

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPut("importers/{id:int}")]
    public async Task<IActionResult> UpdateImporter(int id, [FromBody] UpdateCargoImporterCommand command, CancellationToken ct)
    {
        var ok = await Mediator.Send(command with { Id = id }, ct);
        return ok ? NoContent() : NotFound();
    }

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpDelete("importers/{id:int}")]
    public async Task<IActionResult> DeleteImporter(int id, CancellationToken ct)
    {
        var ok = await Mediator.Send(new DeleteCargoImporterCommand(id), ct);
        return ok ? NoContent() : NotFound();
    }

    [HttpGet("psw-authorizations")]
    public async Task<IActionResult> GetPswAuthorizations([FromQuery] int? importerId, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoPswAuthorizationsQuery(importerId), ct));

    [RequirePermission(CargoClearancePermissions.CustomsManage)]
    [HttpPost("psw-authorizations")]
    public async Task<IActionResult> CreatePswAuthorization([FromBody] CreateCargoPswAuthorizationCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    // Shipments & Tracking
    [HttpGet("shipments")]
    public async Task<IActionResult> GetShipments(
        [FromQuery] string? status,
        [FromQuery] string? transportMode,
        [FromQuery] int? importerId,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] string? search,
        CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoShipmentsQuery(status, transportMode, importerId, fromDate, toDate, search), ct));

    [HttpGet("shipments/{id:int}")]
    public async Task<IActionResult> GetShipmentById(int id, CancellationToken ct)
    {
        var shipment = await Mediator.Send(new GetCargoShipmentByIdQuery(id), ct);
        return shipment is null ? NotFound() : Ok(shipment);
    }

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("shipments")]
    public async Task<IActionResult> CreateShipment([FromBody] CreateCargoShipmentCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return CreatedAtAction(nameof(GetShipmentById), new { id }, new { id });
    }

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("shipments/{id:int}/tracking")]
    public async Task<IActionResult> AddTrackingEvent(int id, [FromBody] AddCargoTrackingEventCommand command, CancellationToken ct)
    {
        var ok = await Mediator.Send(command with { ShipmentId = id }, ct);
        return ok ? NoContent() : NotFound();
    }

    [HttpGet("portal/track/{shipmentNo}")]
    public async Task<IActionResult> TrackByShipmentNo(string shipmentNo, CancellationToken ct)
    {
        var result = await Mediator.Send(new TrackCargoShipmentByNumberQuery(shipmentNo), ct);
        return result is null ? NotFound() : Ok(result);
    }

    // Follow-ups & Demurrage
    [HttpGet("follow-ups")]
    public async Task<IActionResult> GetFollowUpTasks([FromQuery] int? shipmentId, [FromQuery] string? status, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoFollowUpTasksQuery(shipmentId, status), ct));

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("follow-ups")]
    public async Task<IActionResult> CreateFollowUpTask([FromBody] CreateCargoFollowUpTaskCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPatch("follow-ups/{id:int}/status")]
    public async Task<IActionResult> UpdateFollowUpTaskStatus(int id, [FromBody] UpdateCargoFollowUpTaskStatusCommand command, CancellationToken ct)
    {
        var ok = await Mediator.Send(command with { TaskId = id }, ct);
        return ok ? NoContent() : NotFound();
    }

    [RequirePermission(CargoClearancePermissions.FinanceView)]
    [HttpGet("demurrage")]
    public async Task<IActionResult> GetDemurrageRecords([FromQuery] string? status, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoDemurrageRecordsQuery(status), ct));

    [RequirePermission(CargoClearancePermissions.FinanceManage)]
    [HttpPost("demurrage")]
    public async Task<IActionResult> CreateDemurrageRecord([FromBody] CreateCargoDemurrageCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }
}
