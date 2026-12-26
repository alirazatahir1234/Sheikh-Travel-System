using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.API.Controllers.CargoClearance;

/// <summary>
/// CargoClear ERP warehouse receiving, local deliveries &amp; POD, notification rules,
/// master configuration (exchange rates, charge categories), and analytical reports.
/// </summary>
[Authorize]
[RequireModule(TenantModuleCatalog.CargoClearanceModuleCode)]
[RequirePermission(CargoClearancePermissions.View)]
[Route("api/cargo-clearance")]
public sealed class CargoOperationsController : BaseApiController
{
    // Warehouse Receiving & Handover
    [HttpGet("warehouse")]
    public async Task<IActionResult> GetWarehouseReceipts([FromQuery] int? shipmentId, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoWarehouseReceiptsQuery(shipmentId), ct));

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("warehouse")]
    public async Task<IActionResult> CreateWarehouseReceipt([FromBody] CreateCargoWarehouseReceiptCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("warehouse/{receiptId:int}/handover")]
    public async Task<IActionResult> HandoverWarehouseReceipt(int receiptId, [FromBody] HandoverCargoWarehouseReceiptCommand command, CancellationToken ct)
    {
        var ok = await Mediator.Send(command with { ReceiptId = receiptId }, ct);
        return ok ? NoContent() : NotFound();
    }

    // Local Deliveries & POD
    [HttpGet("shipments/{shipmentId:int}/deliveries")]
    public async Task<IActionResult> GetDeliveries(int shipmentId, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoDeliveriesByShipmentQuery(shipmentId), ct));

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("deliveries")]
    public async Task<IActionResult> ScheduleDelivery([FromBody] ScheduleCargoDeliveryCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("deliveries/{deliveryId:int}/complete")]
    public async Task<IActionResult> CompleteDelivery(int deliveryId, [FromBody] CompleteCargoDeliveryCommand command, CancellationToken ct)
    {
        var ok = await Mediator.Send(command with { DeliveryId = deliveryId }, ct);
        return ok ? NoContent() : NotFound();
    }

    [HttpGet("company-defaults")]
    public async Task<IActionResult> GetCompanyDefaults(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoCompanyDefaultsQuery(), ct));

    // Notification Rules & Status Alerts
    [HttpGet("notification-rules")]
    public async Task<IActionResult> GetNotificationRules(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoNotificationRulesQuery(), ct));

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("notification-rules")]
    public async Task<IActionResult> UpsertNotificationRule([FromBody] UpsertCargoNotificationRuleCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Ok(new { id });
    }

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("notifications/send")]
    public async Task<IActionResult> SendStatusNotification([FromBody] SendCargoStatusNotificationCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    // Master Settings
    [RequirePermission(CargoClearancePermissions.FinanceView)]
    [HttpGet("settings/exchange-rates")]
    public async Task<IActionResult> GetExchangeRates(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoExchangeRatesQuery(), ct));

    [RequirePermission(CargoClearancePermissions.FinanceManage)]
    [HttpPost("settings/exchange-rates")]
    public async Task<IActionResult> CreateExchangeRate([FromBody] CreateCargoExchangeRateCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [HttpGet("settings/charge-categories")]
    public async Task<IActionResult> GetChargeCategories(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoChargeCategoriesQuery(), ct));

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("settings/charge-categories")]
    public async Task<IActionResult> CreateChargeCategory([FromBody] CreateCargoChargeCategoryCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    // Reports & Analytics
    [HttpGet("reports/shipment-register")]
    public async Task<IActionResult> GetShipmentRegister(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] string? status,
        [FromQuery] string? transportMode,
        CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoShipmentRegisterReportQuery(fromDate, toDate, status, transportMode), ct));

    [RequirePermission(CargoClearancePermissions.FinanceView)]
    [HttpGet("reports/outstanding")]
    public async Task<IActionResult> GetOutstanding(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoOutstandingReportQuery(), ct));

    [RequirePermission(CargoClearancePermissions.FinanceView)]
    [HttpGet("reports/revenue-summary")]
    public async Task<IActionResult> GetRevenueSummary(
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoRevenueSummaryReportQuery(fromDate, toDate), ct));

    [RequirePermission(CargoClearancePermissions.FinanceView)]
    [HttpGet("reports/branch-performance")]
    public async Task<IActionResult> GetBranchPerformance(CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoBranchPerformanceQuery(), ct));
}
