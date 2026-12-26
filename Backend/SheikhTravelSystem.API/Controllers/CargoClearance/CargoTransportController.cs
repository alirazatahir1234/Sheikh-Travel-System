using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;
using SheikhTravelSystem.Application.Features.CargoTransport.Commands;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;
using SheikhTravelSystem.Application.Features.CargoTransport.Queries;

namespace SheikhTravelSystem.API.Controllers.CargoClearance;

/// <summary>Goods transport: cargo customers, bilties, loading vehicles and live cargo.</summary>
[Authorize]
[RequireModule(TenantModuleCatalog.CargoClearanceModuleCode)]
[RequirePermission(CargoTransportPermissions.View)]
[Route("api/cargo")]
public sealed class CargoTransportController : BaseApiController
{
    // Customers and places
    [HttpGet("parties")]
    public async Task<IActionResult> SearchParties([FromQuery] string? search, CancellationToken ct)
        => Ok(await Mediator.Send(new SearchCargoPartiesQuery(search), ct));

    [RequirePermission(CargoTransportPermissions.Manage)]
    [HttpPost("parties")]
    public async Task<IActionResult> CreateParty([FromBody] CreateCargoPartyCommand command, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, await Mediator.Send(command, ct));

    /// <summary>The company's country and currency, for the freight fields of a new bilty.</summary>
    [HttpGet("company")]
    public async Task<IActionResult> GetCompany(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoCompanyDefaultsQuery(), ct));

    [HttpGet("places")]
    public async Task<IActionResult> GetPlaces(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoPlacesQuery(), ct));

    // Bilties
    [HttpGet("bilties")]
    public async Task<IActionResult> GetBilties(
        [FromQuery] BiltyStatus? status, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default)
        => Ok(await Mediator.Send(new GetBiltiesQuery(status, search, page, pageSize), ct));

    [HttpGet("bilties/summary")]
    public async Task<IActionResult> GetSummary(CancellationToken ct)
        => Ok(await Mediator.Send(new GetBiltySummaryQuery(), ct));

    [HttpGet("bilties/{id:int}")]
    public async Task<IActionResult> GetBilty(int id, CancellationToken ct)
        => await Mediator.Send(new GetBiltyQuery(id), ct) is { } bilty ? Ok(bilty) : NotFound();

    /// <summary>A scanned QR code. The code of another company's bilty is simply not found.</summary>
    [HttpGet("bilties/by-code/{code}")]
    public async Task<IActionResult> FindByCode(string code, CancellationToken ct)
        => await Mediator.Send(new FindBiltyByCodeQuery(code), ct) is int id ? Ok(new { id }) : NotFound();

    [HttpGet("bilties/{id:int}/track")]
    public async Task<IActionResult> GetBiltyTrack(int id, CancellationToken ct)
        => await Mediator.Send(new GetBiltyTrackQuery(id), ct) is { } track ? Ok(track) : NotFound();

    [RequirePermission(CargoTransportPermissions.Manage)]
    [HttpPost("bilties")]
    public async Task<IActionResult> CreateBilty([FromBody] CreateBiltyCommand command, CancellationToken ct)
    {
        var saved = await Mediator.Send(command, ct);
        return CreatedAtAction(nameof(GetBilty), new { id = saved.Id }, saved);
    }

    [RequirePermission(CargoTransportPermissions.Manage)]
    [HttpPut("bilties/{id:int}")]
    public async Task<IActionResult> UpdateBilty(int id, [FromBody] BiltyInput bilty, CancellationToken ct)
        => await Mediator.Send(new UpdateBiltyCommand(id, bilty), ct) ? NoContent() : NotFound();

    [RequirePermission(CargoTransportPermissions.Manage)]
    [HttpPost("bilties/{id:int}/cancel")]
    public async Task<IActionResult> CancelBilty(int id, [FromBody] CancelBiltyCommand command, CancellationToken ct)
        => await Mediator.Send(command with { Id = id }, ct) ? NoContent() : NotFound();

    [RequirePermission(CargoTransportPermissions.LoadsManage)]
    [HttpPost("bilties/{id:int}/deliver")]
    public async Task<IActionResult> DeliverBilty(int id, [FromBody] DeliverBiltyCommand command, CancellationToken ct)
        => await Mediator.Send(command with { Id = id }, ct) ? NoContent() : NotFound();

    // The company's own vehicles, when it has no GPS & Fleet (409 when it has)
    [RequirePermission(CargoTransportPermissions.LoadsManage)]
    [HttpPost("vehicles")]
    public async Task<IActionResult> CreateVehicle([FromBody] CargoVehicleInput vehicle, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, new { id = await Mediator.Send(new CreateCargoVehicleCommand(vehicle), ct) });

    [RequirePermission(CargoTransportPermissions.LoadsManage)]
    [HttpPut("vehicles/{id:int}")]
    public async Task<IActionResult> UpdateVehicle(int id, [FromBody] CargoVehicleInput vehicle, CancellationToken ct)
        => await Mediator.Send(new UpdateCargoVehicleCommand(id, vehicle), ct) ? NoContent() : NotFound();

    [RequirePermission(CargoTransportPermissions.LoadsManage)]
    [HttpPost("vehicles/{id:int}/stop")]
    public async Task<IActionResult> StopVehicle(int id, CancellationToken ct)
        => await Mediator.Send(new StopCargoVehicleCommand(id), ct) ? NoContent() : NotFound();

    // Loads
    [HttpGet("loads/vehicles")]
    public async Task<IActionResult> GetVehicles(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoVehiclesQuery(), ct));

    [HttpGet("loads/live")]
    public async Task<IActionResult> GetLiveLoads(CancellationToken ct)
        => Ok(await Mediator.Send(new GetLiveCargoLoadsQuery(), ct));

    [HttpGet("loads/{id:int}")]
    public async Task<IActionResult> GetLoad(int id, CancellationToken ct)
        => await Mediator.Send(new GetCargoLoadQuery(id), ct) is { } load ? Ok(load) : NotFound();

    [HttpGet("loads/{id:int}/track")]
    public async Task<IActionResult> GetLoadTrack(int id, CancellationToken ct)
        => await Mediator.Send(new GetCargoLoadTrackQuery(id), ct) is { } track ? Ok(track) : NotFound();

    [RequirePermission(CargoTransportPermissions.LoadsManage)]
    [HttpPost("loads")]
    public async Task<IActionResult> CreateLoad([FromBody] CreateCargoLoadCommand command, CancellationToken ct)
    {
        var saved = await Mediator.Send(command, ct);
        return CreatedAtAction(nameof(GetLoad), new { id = saved.Id }, saved);
    }

    [RequirePermission(CargoTransportPermissions.LoadsManage)]
    [HttpPost("loads/{id:int}/unload")]
    public async Task<IActionResult> Unload(int id, [FromBody] UnloadCargoCommand command, CancellationToken ct)
        => await Mediator.Send(command with { LoadId = id }, ct) ? NoContent() : NotFound();
}
