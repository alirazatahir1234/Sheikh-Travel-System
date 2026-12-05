using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.CargoClearance.Commands;
using SheikhTravelSystem.Application.Features.CargoClearance.Queries;

namespace SheikhTravelSystem.API.Controllers.CargoClearance;

/// <summary>
/// CargoClear ERP customs clearance: GD/SD declarations, duty &amp; tax assessments, duty payments,
/// examinations, customs queries, release orders, and import document verification / OCR.
/// </summary>
[Authorize]
[RequireModule(TenantModuleCatalog.CargoClearanceModuleCode)]
[RequirePermission(CargoClearancePermissions.View)]
[Route("api/cargo-clearance")]
public sealed class CargoCustomsController : BaseApiController
{
    [HttpGet("shipments/{shipmentId:int}/customs")]
    public async Task<IActionResult> GetDeclarationsByShipment(int shipmentId, CancellationToken ct)
        => Ok(await Mediator.Send(new GetCustomsDeclarationsByShipmentQuery(shipmentId), ct));

    [RequirePermission(CargoClearancePermissions.CustomsManage)]
    [HttpPost("customs/declarations")]
    public async Task<IActionResult> CreateDeclaration([FromBody] CreateCustomsDeclarationCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.CustomsManage)]
    [HttpPost("customs/assessments")]
    public async Task<IActionResult> AddAssessment([FromBody] AddCustomsAssessmentCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.FinanceManage)]
    [HttpPost("customs/payments")]
    public async Task<IActionResult> RecordPayment([FromBody] RecordCustomsPaymentCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.CustomsManage)]
    [HttpPost("customs/examinations")]
    public async Task<IActionResult> RecordExamination([FromBody] RecordCustomsExaminationCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.CustomsManage)]
    [HttpPost("customs/queries")]
    public async Task<IActionResult> RaiseQuery([FromBody] RaiseCustomsQueryCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.CustomsManage)]
    [HttpPatch("customs/queries/{queryId:int}/resolve")]
    public async Task<IActionResult> ResolveQuery(int queryId, [FromBody] ResolveCustomsQueryCommand command, CancellationToken ct)
    {
        var ok = await Mediator.Send(command with { QueryId = queryId }, ct);
        return ok ? NoContent() : NotFound();
    }

    [RequirePermission(CargoClearancePermissions.CustomsManage)]
    [HttpPost("customs/releases")]
    public async Task<IActionResult> RecordRelease([FromBody] RecordCustomsReleaseCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    // Import Documents & OCR
    [RequirePermission(CargoClearancePermissions.DocumentsManage)]
    [HttpPost("documents")]
    public async Task<IActionResult> AddDocument([FromBody] AddCargoDocumentCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.DocumentsManage)]
    [HttpPatch("documents/{documentId:int}/verify")]
    public async Task<IActionResult> VerifyDocument(int documentId, [FromBody] VerifyCargoDocumentCommand command, CancellationToken ct)
    {
        var ok = await Mediator.Send(command with { DocumentId = documentId }, ct);
        return ok ? NoContent() : NotFound();
    }

    [HttpGet("documents/{documentId:int}/ocr")]
    public async Task<IActionResult> GetDocumentOcr(int documentId, CancellationToken ct)
    {
        var ocr = await Mediator.Send(new GetCargoDocumentOcrQuery(documentId), ct);
        return ocr is null ? NotFound() : Ok(ocr);
    }

    [RequirePermission(CargoClearancePermissions.DocumentsManage)]
    [HttpPost("documents/{documentId:int}/ocr")]
    public async Task<IActionResult> SaveDocumentOcr(int documentId, [FromBody] SaveCargoDocumentOcrCommand command, CancellationToken ct)
    {
        var id = await Mediator.Send(command with { DocumentId = documentId }, ct);
        return Created(string.Empty, new { id });
    }

    [RequirePermission(CargoClearancePermissions.DocumentsManage)]
    [HttpPost("documents/ocr/{ocrId:int}/verify")]
    public async Task<IActionResult> VerifyDocumentOcr(int ocrId, CancellationToken ct)
    {
        var ok = await Mediator.Send(new VerifyCargoDocumentOcrCommand(ocrId), ct);
        return ok ? NoContent() : NotFound();
    }
}
