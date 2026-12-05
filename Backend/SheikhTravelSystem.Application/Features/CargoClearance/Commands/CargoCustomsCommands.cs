using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance.Commands;

public sealed record CreateCustomsDeclarationCommand(
    int ShipmentId,
    string DeclarationType,
    string GdNumber,
    DateTime GdDate,
    string CustomsStation,
    string? Collectorate,
    CustomsChannel CustomsChannel = CustomsChannel.Yellow,
    string? PswReference = null,
    int? ClearingAgentUserId = null,
    string? Remarks = null,
    IReadOnlyList<CreateDeclarationItemInput>? Items = null) : IRequest<int>;

public sealed class CreateCustomsDeclarationCommandValidator : AbstractValidator<CreateCustomsDeclarationCommand>
{
    public CreateCustomsDeclarationCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.DeclarationType).Must(t => t is "GD" or "SD");
        RuleFor(x => x.GdNumber).NotEmpty().MaximumLength(60);
        RuleFor(x => x.CustomsStation).NotEmpty().MaximumLength(150);
        RuleFor(x => x.CustomsChannel).IsInEnum();

        When(x => x.Items is { Count: > 0 }, () =>
        {
            RuleForEach(x => x.Items!).ChildRules(item =>
            {
                item.RuleFor(i => i.HsCode).NotEmpty().MaximumLength(30);
                item.RuleFor(i => i.Description).NotEmpty().MaximumLength(500);
                item.RuleFor(i => i.Quantity).GreaterThan(0);
                item.RuleFor(i => i.CustomsValue).GreaterThanOrEqualTo(0);
            });
        });
    }
}

public sealed class CreateCustomsDeclarationCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<CreateCustomsDeclarationCommand, int>
{
    public async Task<int> Handle(CreateCustomsDeclarationCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.CreateDeclarationAsync(
            tenantId,
            currentUser.UserId,
            new CreateCustomsDeclarationRequest(
                request.ShipmentId,
                request.DeclarationType.Trim().ToUpperInvariant(),
                request.GdNumber.Trim(),
                request.GdDate.Date,
                request.CustomsStation.Trim(),
                request.Collectorate?.Trim(),
                request.CustomsChannel,
                request.PswReference?.Trim(),
                request.ClearingAgentUserId,
                request.Remarks?.Trim(),
                request.Items ?? []),
            ct);

        await auditService.LogAsync("Created", "CustomsDeclaration", id, ct);
        return id;
    }
}

public sealed record AddCustomsAssessmentCommand(
    int DeclarationId,
    string? AssessmentReference,
    DateTime AssessmentDate,
    string CurrencyCode,
    bool IsEstimated,
    string? Notes,
    IReadOnlyList<CreateAssessmentLineInput> Lines) : IRequest<int>;

public sealed class AddCustomsAssessmentCommandValidator : AbstractValidator<AddCustomsAssessmentCommand>
{
    public AddCustomsAssessmentCommandValidator()
    {
        RuleFor(x => x.DeclarationId).GreaterThan(0);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("At least one assessment line is required.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.TaxType).NotEmpty().MaximumLength(50);
            line.RuleFor(l => l.RatePercent).GreaterThanOrEqualTo(0);
            line.RuleFor(l => l.TaxableBase).GreaterThanOrEqualTo(0);
            line.RuleFor(l => l.Amount).GreaterThanOrEqualTo(0);
        });
    }
}

public sealed class AddCustomsAssessmentCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<AddCustomsAssessmentCommand, int>
{
    public async Task<int> Handle(AddCustomsAssessmentCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.AddAssessmentAsync(
            tenantId,
            currentUser.UserId,
            new CreateCustomsAssessmentRequest(
                request.DeclarationId,
                request.AssessmentReference?.Trim(),
                request.AssessmentDate.Date,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.IsEstimated,
                request.Notes?.Trim(),
                request.Lines),
            ct);

        await auditService.LogAsync("Created", "CustomsAssessment", id, ct);
        return id;
    }
}

public sealed record RecordCustomsPaymentCommand(
    int AssessmentId,
    decimal Amount,
    string CurrencyCode,
    decimal ExchangeRate,
    DateTime PaymentDate,
    string PaymentMethod,
    string? PaymentReference,
    string? ReceiptStorageKey,
    CustomsPaymentStatus Status = CustomsPaymentStatus.Completed) : IRequest<int>;

public sealed class RecordCustomsPaymentCommandValidator : AbstractValidator<RecordCustomsPaymentCommand>
{
    public RecordCustomsPaymentCommandValidator()
    {
        RuleFor(x => x.AssessmentId).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.CurrencyCode).NotEmpty().Length(3, 10);
        RuleFor(x => x.ExchangeRate).GreaterThan(0);
        RuleFor(x => x.PaymentMethod).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Status).IsInEnum();
    }
}

public sealed class RecordCustomsPaymentCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<RecordCustomsPaymentCommand, int>
{
    public async Task<int> Handle(RecordCustomsPaymentCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.RecordPaymentAsync(
            tenantId,
            currentUser.UserId,
            new RecordCustomsPaymentRequest(
                request.AssessmentId,
                request.Amount,
                request.CurrencyCode.Trim().ToUpperInvariant(),
                request.ExchangeRate,
                request.PaymentDate,
                request.PaymentMethod.Trim(),
                request.PaymentReference?.Trim(),
                request.ReceiptStorageKey?.Trim(),
                request.Status),
            ct);

        await auditService.LogAsync("Recorded", "CustomsPayment", id, ct);
        return id;
    }
}

public sealed record RecordCustomsExaminationCommand(
    int DeclarationId,
    DateTime ExaminationDate,
    string? OfficerName,
    string? Findings,
    CustomsExaminationStatus Status) : IRequest<int>;

public sealed class RecordCustomsExaminationCommandValidator : AbstractValidator<RecordCustomsExaminationCommand>
{
    public RecordCustomsExaminationCommandValidator()
    {
        RuleFor(x => x.DeclarationId).GreaterThan(0);
        RuleFor(x => x.OfficerName).MaximumLength(150);
        RuleFor(x => x.Findings).MaximumLength(1500);
        RuleFor(x => x.Status).IsInEnum();
    }
}

public sealed class RecordCustomsExaminationCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<RecordCustomsExaminationCommand, int>
{
    public async Task<int> Handle(RecordCustomsExaminationCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.RecordExaminationAsync(
            tenantId,
            currentUser.UserId,
            new RecordCustomsExaminationRequest(
                request.DeclarationId,
                request.ExaminationDate,
                request.OfficerName?.Trim(),
                request.Findings?.Trim(),
                request.Status),
            ct);

        await auditService.LogAsync("Recorded", "CustomsExamination", id, ct);
        return id;
    }
}

public sealed record RaiseCustomsQueryCommand(int DeclarationId, string QueryText) : IRequest<int>;

public sealed class RaiseCustomsQueryCommandValidator : AbstractValidator<RaiseCustomsQueryCommand>
{
    public RaiseCustomsQueryCommandValidator()
    {
        RuleFor(x => x.DeclarationId).GreaterThan(0);
        RuleFor(x => x.QueryText).NotEmpty().MaximumLength(1500);
    }
}

public sealed class RaiseCustomsQueryCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<RaiseCustomsQueryCommand, int>
{
    public async Task<int> Handle(RaiseCustomsQueryCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.RaiseQueryAsync(
            tenantId, currentUser.UserId, new RaiseCustomsQueryRequest(request.DeclarationId, request.QueryText.Trim()), ct);
        await auditService.LogAsync("Raised", "CustomsQuery", id, ct);
        return id;
    }
}

public sealed record ResolveCustomsQueryCommand(
    int QueryId,
    string ResponseText,
    CustomsQueryStatus Status = CustomsQueryStatus.Resolved) : IRequest<bool>;

public sealed class ResolveCustomsQueryCommandValidator : AbstractValidator<ResolveCustomsQueryCommand>
{
    public ResolveCustomsQueryCommandValidator()
    {
        RuleFor(x => x.QueryId).GreaterThan(0);
        RuleFor(x => x.ResponseText).NotEmpty().MaximumLength(1500);
        RuleFor(x => x.Status).IsInEnum();
    }
}

public sealed class ResolveCustomsQueryCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    IAuditService auditService) : IRequestHandler<ResolveCustomsQueryCommand, bool>
{
    public async Task<bool> Handle(ResolveCustomsQueryCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.ResolveQueryAsync(tenantId, request.QueryId, request.ResponseText.Trim(), request.Status, ct);
        if (ok)
            await auditService.LogAsync($"Query:{request.Status}", "CustomsQuery", request.QueryId, ct);
        return ok;
    }
}

public sealed record RecordCustomsReleaseCommand(
    int DeclarationId,
    string ReleaseReference,
    string? GatePassNo,
    DateTime ReleaseDate,
    string? Remarks) : IRequest<int>;

public sealed class RecordCustomsReleaseCommandValidator : AbstractValidator<RecordCustomsReleaseCommand>
{
    public RecordCustomsReleaseCommandValidator()
    {
        RuleFor(x => x.DeclarationId).GreaterThan(0);
        RuleFor(x => x.ReleaseReference).NotEmpty().MaximumLength(100);
        RuleFor(x => x.GatePassNo).MaximumLength(100);
    }
}

public sealed class RecordCustomsReleaseCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<RecordCustomsReleaseCommand, int>
{
    public async Task<int> Handle(RecordCustomsReleaseCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.RecordReleaseAsync(
            tenantId,
            currentUser.UserId,
            new RecordCustomsReleaseRequest(
                request.DeclarationId,
                request.ReleaseReference.Trim(),
                request.GatePassNo?.Trim(),
                request.ReleaseDate,
                request.Remarks?.Trim()),
            ct);

        await auditService.LogAsync("Released", "CustomsRelease", id, ct);
        return id;
    }
}

public sealed record AddCargoDocumentCommand(
    int ShipmentId,
    string DocumentType,
    string FileName,
    string StorageKey,
    string? MimeType,
    long SizeBytes,
    DateTime? ExpiryDate = null) : IRequest<int>;

public sealed class AddCargoDocumentCommandValidator : AbstractValidator<AddCargoDocumentCommand>
{
    public AddCargoDocumentCommandValidator()
    {
        RuleFor(x => x.ShipmentId).GreaterThan(0);
        RuleFor(x => x.DocumentType).NotEmpty().MaximumLength(60);
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(260);
        RuleFor(x => x.StorageKey).NotEmpty().MaximumLength(500);
        RuleFor(x => x.SizeBytes).GreaterThanOrEqualTo(0);
    }
}

public sealed class AddCargoDocumentCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<AddCargoDocumentCommand, int>
{
    public async Task<int> Handle(AddCargoDocumentCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.AddShipmentDocumentAsync(
            tenantId,
            currentUser.UserId,
            new AddCargoDocumentRequest(
                request.ShipmentId,
                request.DocumentType.Trim(),
                request.FileName.Trim(),
                request.StorageKey.Trim(),
                request.MimeType?.Trim(),
                request.SizeBytes,
                request.ExpiryDate),
            ct);

        await auditService.LogAsync("Uploaded", "CargoShipmentDocument", id, ct);
        return id;
    }
}

public sealed record VerifyCargoDocumentCommand(
    int DocumentId,
    CargoDocumentVerificationStatus Status,
    string? RejectionRemarks = null) : IRequest<bool>;

public sealed class VerifyCargoDocumentCommandValidator : AbstractValidator<VerifyCargoDocumentCommand>
{
    public VerifyCargoDocumentCommandValidator()
    {
        RuleFor(x => x.DocumentId).GreaterThan(0);
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.RejectionRemarks).MaximumLength(500);
        When(x => x.Status == CargoDocumentVerificationStatus.Rejected, () =>
            RuleFor(x => x.RejectionRemarks).NotEmpty().WithMessage("Rejection remarks are required when rejecting a document."));
    }
}

public sealed class VerifyCargoDocumentCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<VerifyCargoDocumentCommand, bool>
{
    public async Task<bool> Handle(VerifyCargoDocumentCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.VerifyShipmentDocumentAsync(
            tenantId, request.DocumentId, currentUser.UserId, request.Status, request.RejectionRemarks?.Trim(), ct);
        if (ok)
            await auditService.LogAsync($"Doc:{request.Status}", "CargoShipmentDocument", request.DocumentId, ct);
        return ok;
    }
}

public sealed record SaveCargoDocumentOcrCommand(
    int DocumentId,
    string? InvoiceNumber,
    string? SupplierName,
    string? ItemDescription,
    decimal? Quantity,
    decimal? TotalValue,
    string? CurrencyCode,
    string? SuggestedHsCode) : IRequest<int>;

public sealed class SaveCargoDocumentOcrCommandValidator : AbstractValidator<SaveCargoDocumentOcrCommand>
{
    public SaveCargoDocumentOcrCommandValidator()
    {
        RuleFor(x => x.DocumentId).GreaterThan(0);
        RuleFor(x => x.InvoiceNumber).MaximumLength(80);
        RuleFor(x => x.SupplierName).MaximumLength(200);
        RuleFor(x => x.ItemDescription).MaximumLength(1000);
        RuleFor(x => x.SuggestedHsCode).MaximumLength(30);
        RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0).When(x => x.Quantity.HasValue);
        RuleFor(x => x.TotalValue).GreaterThanOrEqualTo(0).When(x => x.TotalValue.HasValue);
    }
}

public sealed class SaveCargoDocumentOcrCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    IAuditService auditService) : IRequestHandler<SaveCargoDocumentOcrCommand, int>
{
    public async Task<int> Handle(SaveCargoDocumentOcrCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await repository.SaveDocumentOcrAsync(
            tenantId,
            new SaveCargoDocumentOcrRequest(
                request.DocumentId,
                request.InvoiceNumber?.Trim(),
                request.SupplierName?.Trim(),
                request.ItemDescription?.Trim(),
                request.Quantity,
                request.TotalValue,
                request.CurrencyCode?.Trim().ToUpperInvariant(),
                request.SuggestedHsCode?.Trim()),
            ct);

        await auditService.LogAsync("ExtractedOcr", "CargoShipmentDocument", request.DocumentId, ct);
        return id;
    }
}

public sealed record VerifyCargoDocumentOcrCommand(int OcrId) : IRequest<bool>;

public sealed class VerifyCargoDocumentOcrCommandValidator : AbstractValidator<VerifyCargoDocumentOcrCommand>
{
    public VerifyCargoDocumentOcrCommandValidator()
    {
        RuleFor(x => x.OcrId).GreaterThan(0);
    }
}

public sealed class VerifyCargoDocumentOcrCommandHandler(
    ICargoCustomsRepository repository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IAuditService auditService) : IRequestHandler<VerifyCargoDocumentOcrCommand, bool>
{
    public async Task<bool> Handle(VerifyCargoDocumentOcrCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.VerifyDocumentOcrAsync(tenantId, request.OcrId, currentUser.UserId, ct);
        if (ok)
            await auditService.LogAsync("VerifiedOcr", "CargoDocumentOcrResult", request.OcrId, ct);
        return ok;
    }
}
