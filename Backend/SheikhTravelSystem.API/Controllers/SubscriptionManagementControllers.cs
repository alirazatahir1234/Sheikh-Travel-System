using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.AddOverride;
using SheikhTravelSystem.Application.Features.Subscriptions.ArchivePlan;
using SheikhTravelSystem.Application.Features.Subscriptions.RestorePlan;
using SheikhTravelSystem.Application.Features.Subscriptions.ChangeDeviceLicence;
using SheikhTravelSystem.Application.Features.Subscriptions.CloseChangeRequest;
using SheikhTravelSystem.Application.Features.Subscriptions.CreateManualInvoice;
using SheikhTravelSystem.Application.Features.Subscriptions.GetInvoiceDocument;
using SheikhTravelSystem.Application.Features.Subscriptions.GetMigrationReview;
using SheikhTravelSystem.Application.Features.Subscriptions.GetMyEntitlements;
using SheikhTravelSystem.Application.Features.Subscriptions.GetMySubscription;
using SheikhTravelSystem.Application.Features.Subscriptions.GetPlanCatalog;
using SheikhTravelSystem.Application.Features.Subscriptions.GetPlanVersion;
using SheikhTravelSystem.Application.Features.Subscriptions.GetSubscriptionsPage;
using SheikhTravelSystem.Application.Features.Subscriptions.GetTenantActivity;
using SheikhTravelSystem.Application.Features.Subscriptions.GetTenantBilling;
using SheikhTravelSystem.Application.Features.Subscriptions.GetTenantDeviceLicences;
using SheikhTravelSystem.Application.Features.Subscriptions.GetTenantEntitlements;
using SheikhTravelSystem.Application.Features.Subscriptions.GetTenantSubscription;
using SheikhTravelSystem.Application.Features.Subscriptions.GetVerticalCatalog;
using SheikhTravelSystem.Application.Features.Subscriptions.IssueCreditNote;
using SheikhTravelSystem.Application.Features.Subscriptions.PublishPlanVersion;
using SheikhTravelSystem.Application.Features.Subscriptions.RecordPayment;
using SheikhTravelSystem.Application.Features.Subscriptions.RunLifecycle;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;
using SheikhTravelSystem.Application.Features.Subscriptions.SavePlanVersion;
using SheikhTravelSystem.Application.Features.Subscriptions.SendInvoice;
using SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionAction;
using SheikhTravelSystem.Application.Features.Subscriptions.TenantBillingRequest;
using SheikhTravelSystem.Application.Features.Subscriptions.UpdateOverride;
using SheikhTravelSystem.Application.Features.Subscriptions.VoidInvoice;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// Platform scope: every company's subscription. Each route needs a <c>Platform.*</c> permission,
/// which only a platform-tenant token can hold; the tenant id in the route names the company
/// being administered and every read of it is audited.
/// </summary>
[Authorize]
[ApiController]
[Route("api/platform/subscriptions")]
public class PlatformSubscriptionManagementController : BaseApiController
{
    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet]
    public async Task<IActionResult> GetPage([FromQuery] string? status, [FromQuery] string? plan, [FromQuery] string? q, [FromQuery] string? filter)
        => Ok(await Mediator.Send(new GetSubscriptionsPageQuery(status, plan, q, filter)));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("migration-review")]
    public async Task<IActionResult> GetMigrationReview()
        => Ok(await Mediator.Send(new GetMigrationReviewQuery()));

    [RequirePermission(SubscriptionPermissions.Suspend)]
    [HttpPost("lifecycle/run")]
    public async Task<IActionResult> RunLifecycle()
        => Ok(await Mediator.Send(new RunSubscriptionLifecycleCommand()));

    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("change-requests/{requestId:int}/close")]
    public async Task<IActionResult> CloseChangeRequest(int requestId, [FromBody] CloseChangeRequestBody body)
        => Ok(await Mediator.Send(new CloseChangeRequestCommand(requestId, body.Done, body.Note)));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("{tenantId:int}")]
    public async Task<IActionResult> GetDetail(int tenantId)
        => Ok(await Mediator.Send(new GetTenantSubscriptionQuery(tenantId)));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("{tenantId:int}/entitlements")]
    public async Task<IActionResult> GetEntitlements(int tenantId)
        => Ok(await Mediator.Send(new GetTenantEntitlementsQuery(tenantId)));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("{tenantId:int}/devices")]
    public async Task<IActionResult> GetDevices(int tenantId)
        => Ok(await Mediator.Send(new GetTenantDeviceLicencesQuery(tenantId)));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("{tenantId:int}/billing")]
    public async Task<IActionResult> GetBilling(int tenantId)
        => Ok(await Mediator.Send(new GetTenantBillingQuery(tenantId)));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("{tenantId:int}/activity")]
    public async Task<IActionResult> GetActivity(int tenantId, [FromQuery] string? type, [FromQuery] int take = 100)
        => Ok(await Mediator.Send(new GetTenantActivityQuery(tenantId, type, take)));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("{tenantId:int}/invoices/{invoiceId:int}")]
    public async Task<IActionResult> GetInvoice(int tenantId, int invoiceId)
        => Ok(await Mediator.Send(new GetInvoiceDocumentQuery(tenantId, invoiceId)));

    // ── Lifecycle actions. "/preview" stores nothing and answers with the "What happens" box. ──

    private async Task<IActionResult> Act(int tenantId, SubscriptionActionKind action, SubscriptionActionBody? body, bool preview)
    {
        body ??= new SubscriptionActionBody();
        return Ok(await Mediator.Send(new SubscriptionActionCommand(
            tenantId, action, body.Reason ?? string.Empty, body.RowVersion, preview,
            body.TrialDays, body.EffectiveOn, body.KeepIngestDays, body.ConfirmCode,
            body.ExtensionType, body.Until, body.PlanVersionId, body.BillingCycle, body.Units,
            body.Immediately ?? true, body.AutoRenew, body.ModuleCode)));
    }

    [RequirePermission(SubscriptionPermissions.Suspend)]
    [HttpPost("{tenantId:int}/start-trial")]
    public Task<IActionResult> StartTrial(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.StartTrial, body, false);

    [RequirePermission(SubscriptionPermissions.Suspend)]
    [HttpPost("{tenantId:int}/activate")]
    public Task<IActionResult> Activate(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Activate, body, false);

    [RequirePermission(SubscriptionPermissions.Suspend)]
    [HttpPost("{tenantId:int}/activate/preview")]
    public Task<IActionResult> ActivatePreview(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Activate, body, true);

    [RequirePermission(SubscriptionPermissions.Suspend)]
    [HttpPost("{tenantId:int}/suspend")]
    public Task<IActionResult> Suspend(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Suspend, body, false);

    [RequirePermission(SubscriptionPermissions.Suspend)]
    [HttpPost("{tenantId:int}/suspend/preview")]
    public Task<IActionResult> SuspendPreview(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Suspend, body, true);

    [RequirePermission(SubscriptionPermissions.Suspend)]
    [HttpPost("{tenantId:int}/reactivate")]
    public Task<IActionResult> Reactivate(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Reactivate, body, false);

    [RequirePermission(SubscriptionPermissions.Suspend)]
    [HttpPost("{tenantId:int}/reactivate/preview")]
    public Task<IActionResult> ReactivatePreview(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Reactivate, body, true);

    [RequirePermission(SubscriptionPermissions.Extend)]
    [HttpPost("{tenantId:int}/extend")]
    public Task<IActionResult> Extend(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Extend, body, false);

    [RequirePermission(SubscriptionPermissions.Extend)]
    [HttpPost("{tenantId:int}/extend/preview")]
    public Task<IActionResult> ExtendPreview(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Extend, body, true);

    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/change-plan")]
    public Task<IActionResult> ChangePlan(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.ChangePlan, body, false);

    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/change-plan/preview")]
    public Task<IActionResult> ChangePlanPreview(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.ChangePlan, body, true);

    /// <summary>Adds a module the company's plan sells for its own price.</summary>
    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/paid-modules/add")]
    public Task<IActionResult> AddPaidModule(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.AddPaidModule, body, false);

    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/paid-modules/add/preview")]
    public Task<IActionResult> AddPaidModulePreview(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.AddPaidModule, body, true);

    /// <summary>Ends a paid module with the period that is paid for.</summary>
    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/paid-modules/end")]
    public Task<IActionResult> EndPaidModule(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.EndPaidModule, body, false);

    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/paid-modules/end/preview")]
    public Task<IActionResult> EndPaidModulePreview(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.EndPaidModule, body, true);

    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/cancel")]
    public Task<IActionResult> Cancel(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Cancel, body, false);

    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/cancel/preview")]
    public Task<IActionResult> CancelPreview(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Cancel, body, true);

    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/undo-cancel")]
    public Task<IActionResult> UndoCancel(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.UndoCancel, body, false);

    [RequirePermission(SubscriptionPermissions.ChangePlan)]
    [HttpPost("{tenantId:int}/auto-renew")]
    public Task<IActionResult> SetAutoRenew(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.SetAutoRenew, body, false);

    [RequirePermission(SubscriptionPermissions.Terminate)]
    [HttpPost("{tenantId:int}/terminate")]
    public Task<IActionResult> Terminate(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Terminate, body, false);

    [RequirePermission(SubscriptionPermissions.Terminate)]
    [HttpPost("{tenantId:int}/terminate/preview")]
    public Task<IActionResult> TerminatePreview(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.Terminate, body, true);

    [RequirePermission(SubscriptionPermissions.Terminate)]
    [HttpPost("{tenantId:int}/terminate/reject")]
    public Task<IActionResult> RejectTermination(int tenantId, [FromBody] SubscriptionActionBody? body)
        => Act(tenantId, SubscriptionActionKind.RejectTermination, body, false);

    // ── Overrides ───────────────────────────────────────────────────────────────────────────

    [RequirePermission(SubscriptionPermissions.Override)]
    [HttpPost("{tenantId:int}/overrides")]
    public async Task<IActionResult> AddOverride(int tenantId, [FromBody] AddOverrideBody body)
        => Ok(await Mediator.Send(new AddSubscriptionOverrideCommand(
            tenantId, body.Kind ?? string.Empty, body.Key ?? string.Empty, body.Value, body.ExpiresOn, body.Reason ?? string.Empty)));

    [RequirePermission(SubscriptionPermissions.Override)]
    [HttpPost("{tenantId:int}/overrides/{overrideId:int}/{update}")]
    public async Task<IActionResult> UpdateOverride(int tenantId, int overrideId, string update, [FromBody] UpdateOverrideBody? body)
    {
        OverrideUpdate? kind = update.ToLowerInvariant() switch
        {
            "approve" => OverrideUpdate.Approve,
            "reject" => OverrideUpdate.Reject,
            "remove" => OverrideUpdate.Remove,
            "expiry" => OverrideUpdate.SetExpiry,
            _ => null
        };
        if (kind is null) return NotFound();
        return Ok(await Mediator.Send(new UpdateSubscriptionOverrideCommand(
            tenantId, overrideId, kind.Value, body?.Reason ?? string.Empty, body?.ExpiresOn)));
    }

    // ── Invoices and payments ───────────────────────────────────────────────────────────────

    [RequirePermission(SubscriptionPermissions.RecordPayment)]
    [HttpPost("{tenantId:int}/invoices")]
    public async Task<IActionResult> CreateInvoice(int tenantId, [FromBody] ManualInvoiceBody body)
        => Ok(await Mediator.Send(new CreateManualSubscriptionInvoiceCommand(
            tenantId, body.Description ?? string.Empty, body.Amount, body.DueOn, body.PeriodStart, body.PeriodEnd, body.Reason ?? string.Empty)));

    /// <summary>Multipart form: the payment fields plus the proof file. Idempotency-Key header optional.</summary>
    [RequirePermission(SubscriptionPermissions.RecordPayment)]
    [HttpPost("{tenantId:int}/invoices/{invoiceId:int}/payments")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> RecordPayment(int tenantId, int invoiceId, [FromForm] RecordPaymentForm form, CancellationToken ct)
    {
        byte[]? proof = null;
        if (form.Proof is { Length: > 0 } file)
        {
            if (file.Length > RecordSubscriptionPaymentCommandValidator.MaxProofBytes)
                return BadRequest(ApiResponse<object>.FailResponse("The proof must be a file of at most 10 MB."));
            await using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            proof = buffer.ToArray();
        }

        // The same key records the payment once, however often the request is repeated.
        var key = Guid.TryParse(Request.Headers["Idempotency-Key"].FirstOrDefault(), out var header)
            ? header
            : form.IdempotencyKey ?? Guid.NewGuid();

        return Ok(await Mediator.Send(new RecordSubscriptionPaymentCommand(
            tenantId, invoiceId, form.Amount, form.CurrencyCode ?? string.Empty,
            form.ReceivedOn ?? DateOnly.FromDateTime(DateTime.UtcNow), form.Method ?? string.Empty,
            form.Reference ?? string.Empty, key, form.Reason ?? string.Empty,
            form.Proof?.FileName, form.Proof?.ContentType, proof, form.EmailReceipt), ct));
    }

    [RequirePermission(SubscriptionPermissions.RecordPayment)]
    [HttpPost("{tenantId:int}/invoices/{invoiceId:int}/payments/preview")]
    public async Task<IActionResult> PreviewPayment(int tenantId, int invoiceId, [FromBody] PaymentPreviewBody body)
        => Ok(await Mediator.Send(new RecordSubscriptionPaymentCommand(
            tenantId, invoiceId, body.Amount, body.CurrencyCode ?? string.Empty, DateOnly.FromDateTime(DateTime.UtcNow),
            string.Empty, string.Empty, Guid.Empty, string.Empty, null, null, null, false, Preview: true)));

    [RequirePermission(SubscriptionPermissions.RecordPayment)]
    [HttpPost("{tenantId:int}/invoices/{invoiceId:int}/void")]
    public async Task<IActionResult> VoidInvoice(int tenantId, int invoiceId, [FromBody] ReasonBody body)
        => Ok(await Mediator.Send(new VoidSubscriptionInvoiceCommand(tenantId, invoiceId, body.Reason ?? string.Empty)));

    [RequirePermission(SubscriptionPermissions.RecordPayment)]
    [HttpPost("{tenantId:int}/invoices/{invoiceId:int}/credit-notes")]
    public async Task<IActionResult> IssueCreditNote(int tenantId, int invoiceId, [FromBody] CreditNoteBody body)
        => Ok(await Mediator.Send(new IssueSubscriptionCreditNoteCommand(tenantId, invoiceId, body.Amount, body.Reason ?? string.Empty)));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpPost("{tenantId:int}/invoices/{invoiceId:int}/send")]
    public async Task<IActionResult> SendInvoice(int tenantId, int invoiceId)
        => Ok(await Mediator.Send(new SendSubscriptionInvoiceCommand(tenantId, invoiceId, Reminder: false)));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpPost("{tenantId:int}/reminder")]
    public async Task<IActionResult> SendReminder(int tenantId)
        => Ok(await Mediator.Send(new SendSubscriptionInvoiceCommand(tenantId, null, Reminder: true)));

    /// <summary>The proof file of a payment. Private: served through the API, never by a public link.</summary>
    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("{tenantId:int}/payments/{paymentId:int}/proof")]
    public async Task<IActionResult> GetProof(
        int tenantId, int paymentId,
        [FromServices] ISubscriptionRepository repository, [FromServices] IFileStorageService files, CancellationToken ct)
    {
        var (path, fileName) = await repository.GetPaymentProofAsync(tenantId, paymentId, ct);
        if (string.IsNullOrWhiteSpace(path)) return NotFound();
        return Ok(ApiResponse<object>.SuccessResponse(new { url = files.ResolveReadUrl(path), fileName }));
    }

    // ── Device licences ─────────────────────────────────────────────────────────────────────

    [RequirePermission(SubscriptionPermissions.DeviceLicence)]
    [HttpPost("{tenantId:int}/devices/{licenceId:int}/{action}")]
    public async Task<IActionResult> ChangeLicence(int tenantId, int licenceId, string action, [FromBody] DeviceLicenceBody body)
    {
        var name = action.ToLowerInvariant() switch
        {
            "activate" => "Activate",
            "suspend" => "Suspend",
            "deactivate" => "Deactivate",
            _ => null
        };
        if (name is null) return NotFound();
        return Ok(await Mediator.Send(new ChangeDeviceLicenceCommand(
            tenantId, licenceId, name, body.Reason ?? string.Empty, body.Note, body.StopBilling ?? true, body.ResumeOn)));
    }
}

/// <summary>Plans are templates with versions. A published version never changes.</summary>
[Authorize]
[ApiController]
[Route("api/platform/plans")]
public class PlatformPlansController : BaseApiController
{
    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet]
    public async Task<IActionResult> GetCatalog()
        => Ok(await Mediator.Send(new GetPlanCatalogQuery()));

    /// <summary>The five business verticals (Fleet Tracking, Rental, Travel & Visa, Cargo, Enterprise).</summary>
    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("verticals")]
    public async Task<IActionResult> GetVerticals()
        => Ok(await Mediator.Send(new GetVerticalCatalogQuery()));

    [RequirePermission(SubscriptionPermissions.View)]
    [HttpGet("versions/{planVersionId:int}")]
    public async Task<IActionResult> GetVersion(int planVersionId)
        => Ok(await Mediator.Send(new GetPlanVersionQuery(planVersionId)));

    [RequirePermission(SubscriptionPermissions.PlansManage)]
    [HttpPost]
    public async Task<IActionResult> CreatePlan([FromBody] CreatePlanBody body)
        => Ok(await Mediator.Send(new SavePlanVersionCommand(null, body.PlanCode, body.PlanName, body.PlanDescription, body.Draft)));

    [RequirePermission(SubscriptionPermissions.PlansManage)]
    [HttpPost("{planCode}/versions")]
    public async Task<IActionResult> CreateDraft(string planCode)
        => Ok(await Mediator.Send(new SavePlanVersionCommand(null, planCode, null, null, null)));

    [RequirePermission(SubscriptionPermissions.PlansManage)]
    [HttpPut("versions/{planVersionId:int}")]
    public async Task<IActionResult> SaveDraft(int planVersionId, [FromBody] PlanVersionDraft draft)
        => Ok(await Mediator.Send(new SavePlanVersionCommand(planVersionId, null, null, null, draft)));

    [RequirePermission(SubscriptionPermissions.PlansManage)]
    [HttpDelete("versions/{planVersionId:int}")]
    public async Task<IActionResult> DeleteDraft(int planVersionId)
        => Ok(await Mediator.Send(new ArchivePlanCommand(null, planVersionId, null)));

    [RequirePermission(SubscriptionPermissions.PlansManage)]
    [HttpPost("versions/{planVersionId:int}/publish")]
    public async Task<IActionResult> Publish(int planVersionId, [FromBody] PublishPlanBody body)
        => Ok(await Mediator.Send(new PublishPlanVersionCommand(planVersionId, body.ApplyMode, body.Reason ?? string.Empty)));

    [RequirePermission(SubscriptionPermissions.PlansManage)]
    [HttpPost("{planCode}/archive")]
    public async Task<IActionResult> Archive(string planCode, [FromBody] ReasonBody? body)
        => Ok(await Mediator.Send(new ArchivePlanCommand(planCode, null, body?.Reason)));

    /// <summary>Brings an archived plan back and publishes its last published version again.</summary>
    [RequirePermission(SubscriptionPermissions.PlansManage)]
    [HttpPost("{planCode}/restore")]
    public async Task<IActionResult> Restore(string planCode, [FromBody] ReasonBody? body)
        => Ok(await Mediator.Send(new RestorePlanCommand(planCode, body?.Reason)));
}

/// <summary>
/// The signed-in user's own company. There is no tenant id on these routes: it comes from the
/// token. The billing routes stay reachable while the company is suspended.
/// </summary>
[Authorize]
[ApiController]
[Route("api/me")]
public class MySubscriptionController : BaseApiController
{
    [HttpGet("entitlements")]
    public async Task<IActionResult> GetEntitlements()
        => Ok(await Mediator.Send(new GetMyEntitlementsQuery()));

    [RequirePermission(SubscriptionPermissions.TenantBillingView)]
    [HttpGet("subscription")]
    public async Task<IActionResult> GetSubscription()
        => Ok(await Mediator.Send(new GetMySubscriptionQuery()));

    [RequirePermission(SubscriptionPermissions.TenantBillingView)]
    [HttpGet("invoices/{invoiceId:int}")]
    public async Task<IActionResult> GetInvoice(int invoiceId)
        => Ok(await Mediator.Send(new GetInvoiceDocumentQuery(null, invoiceId)));

    [RequirePermission(SubscriptionPermissions.TenantBillingManage)]
    [HttpPost("subscription/change-request")]
    public async Task<IActionResult> RequestChange([FromBody] ChangeRequestBody body)
        => Ok(await Mediator.Send(new TenantBillingRequestCommand(
            TenantBillingAction.RequestChange, body.PlanCode, body.Units, body.BillingCycle, body.Note)));

    [RequirePermission(SubscriptionPermissions.TenantBillingManage)]
    [HttpPost("subscription/cancel")]
    public async Task<IActionResult> Cancel([FromBody] ChangeRequestBody? body)
        => Ok(await Mediator.Send(new TenantBillingRequestCommand(TenantBillingAction.CancelAtPeriodEnd, null, null, null, body?.Note)));

    [RequirePermission(SubscriptionPermissions.TenantBillingManage)]
    [HttpPost("subscription/undo-cancel")]
    public async Task<IActionResult> UndoCancel([FromBody] ChangeRequestBody? body)
        => Ok(await Mediator.Send(new TenantBillingRequestCommand(TenantBillingAction.UndoCancel, null, null, null, body?.Note)));
}

// Request bodies. Every write carries a reason and the row version it was made against.

public sealed record SubscriptionActionBody(
    string? Reason = null,
    string? RowVersion = null,
    int? TrialDays = null,
    DateOnly? EffectiveOn = null,
    int? KeepIngestDays = null,
    string? ConfirmCode = null,
    ExtensionType? ExtensionType = null,
    DateOnly? Until = null,
    int? PlanVersionId = null,
    BillingCycle? BillingCycle = null,
    int? Units = null,
    bool? Immediately = null,
    bool? AutoRenew = null,
    string? ModuleCode = null);

public sealed record ReasonBody(string? Reason);
public sealed record AddOverrideBody(string? Kind, string? Key, int? Value, DateOnly? ExpiresOn, string? Reason);
public sealed record UpdateOverrideBody(string? Reason, DateOnly? ExpiresOn);
public sealed record ManualInvoiceBody(string? Description, decimal Amount, DateOnly? DueOn, DateOnly? PeriodStart, DateOnly? PeriodEnd, string? Reason);
public sealed record CreditNoteBody(decimal Amount, string? Reason);
public sealed record PaymentPreviewBody(decimal Amount, string? CurrencyCode);
public sealed record DeviceLicenceBody(string? Reason, string? Note, bool? StopBilling, DateOnly? ResumeOn);
public sealed record CloseChangeRequestBody(bool Done, string? Note);
public sealed record CreatePlanBody(string? PlanCode, string? PlanName, string? PlanDescription, PlanVersionDraft? Draft);
public sealed record PublishPlanBody(PublishApplyMode ApplyMode, string? Reason);
public sealed record ChangeRequestBody(string? PlanCode, int? Units, string? BillingCycle, string? Note);

public sealed class RecordPaymentForm
{
    public decimal Amount { get; set; }
    public string? CurrencyCode { get; set; }
    public DateOnly? ReceivedOn { get; set; }
    public string? Method { get; set; }
    public string? Reference { get; set; }
    public string? Reason { get; set; }
    public bool EmailReceipt { get; set; }
    public Guid? IdempotencyKey { get; set; }
    public IFormFile? Proof { get; set; }
}
