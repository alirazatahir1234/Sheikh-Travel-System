using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance;

public interface ICargoCustomsRepository
{
    Task<IReadOnlyList<CustomsDeclarationDetailDto>> GetDeclarationsByShipmentAsync(
        int tenantId, int shipmentId, CancellationToken ct = default);

    Task<int> CreateDeclarationAsync(
        int tenantId, int? userId, CreateCustomsDeclarationRequest request, CancellationToken ct = default);

    Task<int> AddAssessmentAsync(
        int tenantId, int? userId, CreateCustomsAssessmentRequest request, CancellationToken ct = default);

    Task<int> RecordPaymentAsync(
        int tenantId, int? userId, RecordCustomsPaymentRequest request, CancellationToken ct = default);

    Task<int> RecordExaminationAsync(
        int tenantId, int? userId, RecordCustomsExaminationRequest request, CancellationToken ct = default);

    Task<int> RaiseQueryAsync(
        int tenantId, int? userId, RaiseCustomsQueryRequest request, CancellationToken ct = default);

    Task<bool> ResolveQueryAsync(
        int tenantId, int queryId, string responseText, CustomsQueryStatus status, CancellationToken ct = default);

    Task<int> RecordReleaseAsync(
        int tenantId, int? userId, RecordCustomsReleaseRequest request, CancellationToken ct = default);

    // Import Documents & OCR
    Task<int> AddShipmentDocumentAsync(
        int tenantId, int? userId, AddCargoDocumentRequest request, CancellationToken ct = default);

    Task<bool> VerifyShipmentDocumentAsync(
        int tenantId, int documentId, int? userId, CargoDocumentVerificationStatus status, string? rejectionRemarks, CancellationToken ct = default);

    Task<CargoDocumentOcrResultDto?> GetDocumentOcrAsync(
        int tenantId, int documentId, CancellationToken ct = default);

    Task<int> SaveDocumentOcrAsync(
        int tenantId, SaveCargoDocumentOcrRequest request, CancellationToken ct = default);

    Task<bool> VerifyDocumentOcrAsync(
        int tenantId, int ocrId, int? userId, CancellationToken ct = default);
}

public sealed record CreateDeclarationItemInput(
    string HsCode,
    string Description,
    decimal Quantity,
    string UnitOfMeasure,
    decimal CustomsValue,
    string CurrencyCode);

public sealed record CreateCustomsDeclarationRequest(
    int ShipmentId,
    string DeclarationType,
    string GdNumber,
    DateTime GdDate,
    string CustomsStation,
    string? Collectorate,
    CustomsChannel CustomsChannel,
    string? PswReference,
    int? ClearingAgentUserId,
    string? Remarks,
    IReadOnlyList<CreateDeclarationItemInput> Items);

public sealed record CreateAssessmentLineInput(
    string TaxType,
    decimal RatePercent,
    decimal TaxableBase,
    decimal Amount,
    string CurrencyCode);

public sealed record CreateCustomsAssessmentRequest(
    int DeclarationId,
    string? AssessmentReference,
    DateTime AssessmentDate,
    string CurrencyCode,
    bool IsEstimated,
    string? Notes,
    IReadOnlyList<CreateAssessmentLineInput> Lines);

public sealed record RecordCustomsPaymentRequest(
    int AssessmentId,
    decimal Amount,
    string CurrencyCode,
    decimal ExchangeRate,
    DateTime PaymentDate,
    string PaymentMethod,
    string? PaymentReference,
    string? ReceiptStorageKey,
    CustomsPaymentStatus Status);

public sealed record RecordCustomsExaminationRequest(
    int DeclarationId,
    DateTime ExaminationDate,
    string? OfficerName,
    string? Findings,
    CustomsExaminationStatus Status);

public sealed record RaiseCustomsQueryRequest(
    int DeclarationId,
    string QueryText);

public sealed record RecordCustomsReleaseRequest(
    int DeclarationId,
    string ReleaseReference,
    string? GatePassNo,
    DateTime ReleaseDate,
    string? Remarks);

public sealed record AddCargoDocumentRequest(
    int ShipmentId,
    string DocumentType,
    string FileName,
    string StorageKey,
    string? MimeType,
    long SizeBytes,
    DateTime? ExpiryDate);

public sealed record SaveCargoDocumentOcrRequest(
    int DocumentId,
    string? InvoiceNumber,
    string? SupplierName,
    string? ItemDescription,
    decimal? Quantity,
    decimal? TotalValue,
    string? CurrencyCode,
    string? SuggestedHsCode);
