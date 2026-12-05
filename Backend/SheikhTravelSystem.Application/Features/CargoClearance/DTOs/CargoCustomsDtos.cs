using System.Text.Json.Serialization;

namespace SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CustomsChannel
{
    Green,
    Yellow,
    Red
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CustomsDeclarationStatus
{
    Draft,
    Filed,
    Assessed,
    Examination,
    Approved,
    Released,
    Cancelled
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CustomsPaymentStatus
{
    Pending,
    Completed,
    Failed,
    Refunded
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CustomsExaminationStatus
{
    Pending,
    InProgress,
    Completed,
    Objection
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CustomsQueryStatus
{
    Open,
    Responded,
    Resolved
}

public sealed record CustomsDeclarationItemDto
{
    public int Id { get; init; }
    public string HsCode { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public decimal Quantity { get; init; }
    public string UnitOfMeasure { get; init; } = "PCS";
    public decimal CustomsValue { get; init; }
    public string CurrencyCode { get; init; } = "USD";
}

public sealed record CustomsAssessmentLineDto
{
    public int Id { get; init; }
    public string TaxType { get; init; } = string.Empty;
    public decimal RatePercent { get; init; }
    public decimal TaxableBase { get; init; }
    public decimal Amount { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
}

public sealed record CustomsPaymentDto
{
    public int Id { get; init; }
    public int AssessmentId { get; init; }
    public decimal Amount { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal ExchangeRate { get; init; }
    public DateTime PaymentDate { get; init; }
    public string PaymentMethod { get; init; } = string.Empty;
    public string? PaymentReference { get; init; }
    public string Status { get; init; } = "Completed";
}

public sealed record CustomsAssessmentDto
{
    public int Id { get; init; }
    public int DeclarationId { get; init; }
    public string? AssessmentReference { get; init; }
    public DateTime AssessmentDate { get; init; }
    public decimal TotalAssessedAmount { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public bool IsEstimated { get; init; }
    public string Status { get; init; } = "Assessed";
    public string? Notes { get; init; }
    public IReadOnlyList<CustomsAssessmentLineDto> Lines { get; init; } = [];
    public IReadOnlyList<CustomsPaymentDto> Payments { get; init; } = [];
}

public sealed record CustomsExaminationDto
{
    public int Id { get; init; }
    public DateTime ExaminationDate { get; init; }
    public string? OfficerName { get; init; }
    public string? Findings { get; init; }
    public string Status { get; init; } = "Pending";
}

public sealed record CustomsQueryDto
{
    public int Id { get; init; }
    public string QueryText { get; init; } = string.Empty;
    public string? ResponseText { get; init; }
    public string Status { get; init; } = "Open";
    public DateTime RaisedAt { get; init; }
    public DateTime? ResolvedAt { get; init; }
}

public sealed record CustomsReleaseDto
{
    public int Id { get; init; }
    public int DeclarationId { get; init; }
    public int ShipmentId { get; init; }
    public string ReleaseReference { get; init; } = string.Empty;
    public string? GatePassNo { get; init; }
    public DateTime ReleaseDate { get; init; }
    public string? Remarks { get; init; }
}

public sealed record CustomsDeclarationDetailDto
{
    public int Id { get; init; }
    public int ShipmentId { get; init; }
    public string DeclarationType { get; init; } = "GD";
    public string GdNumber { get; init; } = string.Empty;
    public DateTime GdDate { get; init; }
    public string CustomsStation { get; init; } = string.Empty;
    public string? Collectorate { get; init; }
    public string CustomsChannel { get; init; } = "Yellow";
    public string? PswReference { get; init; }
    public int? ClearingAgentUserId { get; init; }
    public string Status { get; init; } = "Filed";
    public string? Remarks { get; init; }
    public DateTime CreatedAt { get; init; }
    public IReadOnlyList<CustomsDeclarationItemDto> Items { get; init; } = [];
    public IReadOnlyList<CustomsAssessmentDto> Assessments { get; init; } = [];
    public IReadOnlyList<CustomsExaminationDto> Examinations { get; init; } = [];
    public IReadOnlyList<CustomsQueryDto> Queries { get; init; } = [];
    public CustomsReleaseDto? Release { get; init; }
}

public sealed record CargoDocumentOcrResultDto
{
    public int Id { get; init; }
    public int DocumentId { get; init; }
    public string? InvoiceNumber { get; init; }
    public string? SupplierName { get; init; }
    public string? ItemDescription { get; init; }
    public decimal? Quantity { get; init; }
    public decimal? TotalValue { get; init; }
    public string? CurrencyCode { get; init; }
    public string? SuggestedHsCode { get; init; }
    public bool RequiresHumanVerification { get; init; } = true;
    public DateTime ExtractedAt { get; init; }
    public int? VerifiedBy { get; init; }
    public DateTime? VerifiedAt { get; init; }
}
