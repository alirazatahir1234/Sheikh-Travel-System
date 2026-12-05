using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.API.Controllers.CargoClearance;

/// <summary>
/// CargoClear ERP finance &amp; partner settlements: customer invoices, customer receipts,
/// shipment costing/profitability, freight/clearing partners, vendor bills, and vendor payments.
/// </summary>
[Authorize]
[RequireModule(TenantModuleCatalog.CargoClearanceModuleCode)]
[RequirePermission(CargoClearancePermissions.View)]
[Route("api/cargo-clearance")]
public sealed class CargoFinanceController : BaseApiController
{
    // Customer Billing & Payments
    [RequirePermission(CargoClearancePermissions.FinanceView)]
    [HttpGet("shipments/{shipmentId:int}/invoices")]
    public async Task<IActionResult> GetInvoicesByShipment(int shipmentId, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoInvoicesByShipmentQuery(shipmentId), ct));

    [RequirePermission(CargoClearancePermissions.FinanceManage)]
    [HttpPost("invoices")]
    public async Task<IActionResult> CreateInvoice([FromBody] CreateCargoInvoiceCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.FinanceManage)]
    [HttpPost("payments")]
    public async Task<IActionResult> RecordCustomerPayment([FromBody] RecordCargoCustomerPaymentCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    // Costing & Profitability
    [RequirePermission(CargoClearancePermissions.FinanceView)]
    [HttpGet("shipments/{shipmentId:int}/profitability")]
    public async Task<IActionResult> GetProfitability(int shipmentId, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoShipmentProfitabilityQuery(shipmentId), ct));

    [RequirePermission(CargoClearancePermissions.FinanceManage)]
    [HttpPost("charges")]
    public async Task<IActionResult> AddCharge([FromBody] AddCargoShipmentChargeCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    // Partners & Vendor Settlements
    [HttpGet("partners")]
    public async Task<IActionResult> GetPartners([FromQuery] string? partnerType, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoPartnersQuery(partnerType), ct));

    [RequirePermission(CargoClearancePermissions.Manage)]
    [HttpPost("partners")]
    public async Task<IActionResult> CreatePartner([FromBody] CreateCargoPartnerCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.FinanceView)]
    [HttpGet("vendor-bills")]
    public async Task<IActionResult> GetVendorBills([FromQuery] int? partnerId, [FromQuery] string? status, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCargoVendorBillsQuery(partnerId, status), ct));

    [RequirePermission(CargoClearancePermissions.FinanceManage)]
    [HttpPost("vendor-bills")]
    public async Task<IActionResult> CreateVendorBill([FromBody] CreateCargoVendorBillCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.FinanceManage)]
    [HttpPost("vendor-payments")]
    public async Task<IActionResult> RecordVendorPayment([FromBody] RecordCargoVendorPaymentCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }
}
