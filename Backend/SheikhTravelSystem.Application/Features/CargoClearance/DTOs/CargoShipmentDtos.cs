using System.Text.Json.Serialization;

namespace SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CargoTransportMode
{
    Air,
    Sea,
    Road
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CargoShipmentStatus
{
    Draft,
    BookingConfirmed,
    DocumentsPending,
    DocumentsVerified,
    InTransit,
    Arrived,
    UnderAssessment,
    DutyPending,
    Examination,
    CustomsApproved,
    CargoReleased,
    DeliveryPending,
    OutForDelivery,
    Delivered,
    OnHold,
    Cancelled
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CargoDocumentVerificationStatus
{
    Uploaded,
    UnderReview,
    Verified,
    Rejected,
    Superseded
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CargoTaskPriority
{
    Low,
    Medium,
    High,
    Urgent
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CargoTaskStatus
{
    Open,
    InProgress,
    Completed,
    Cancelled
}

public sealed record CargoDashboardSummaryDto
{
    public int TotalShipments { get; init; }
    public int PendingClearance { get; init; }
    public int ReleasedCargo { get; init; }
    public int InTransitCount { get; init; }
    public int OpenFollowUpTasks { get; init; }
    public int ActiveImporters { get; init; }
    public string WindowLabel { get; init; } = "All time";
}

public sealed record CargoImporterDto
{
    public int Id { get; init; }
    public string ImporterCode { get; init; } = string.Empty;
    public string CompanyName { get; init; } = string.Empty;
    public string? ContactPerson { get; init; }
    public string? Ntn { get; init; }
    public string? Strn { get; init; }
    public string? MaskedCnic { get; init; }
    public string? Email { get; init; }
    public string? Mobile { get; init; }
    public string? WhatsApp { get; init; }
    public string? Address { get; init; }
    public string? City { get; init; }
    public string Country { get; init; } = "Pakistan";
    public string CustomerType { get; init; } = "Company";
    public decimal? CreditLimit { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public int PaymentTermsDays { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed record CargoPswAuthorizationDto
{
    public int Id { get; init; }
    public int ImporterId { get; init; }
    public string ImporterName { get; init; } = string.Empty;
    public string PswTraderId { get; init; } = string.Empty;
    public string? ClearingAgentNtn { get; init; }
    public string AuthorizationRef { get; init; } = string.Empty;
    public DateTime ValidFrom { get; init; }
    public DateTime? ValidTo { get; init; }
    public string Status { get; init; } = "Active";
    public string? Notes { get; init; }
}

public sealed record CargoShipmentListDto
{
    public int Id { get; init; }
    public string ShipmentNo { get; init; } = string.Empty;
    public int ImporterId { get; init; }
    public string ImporterName { get; init; } = string.Empty;
    public string TransportMode { get; init; } = string.Empty;
    public string? OriginCity { get; init; }
    public string? OriginCountry { get; init; }
    public string DestinationCity { get; init; } = string.Empty;
    public string? AwbNumber { get; init; }
    public string? BlNumber { get; init; }
    public string? RoadConsignmentNo { get; init; }
    public int PackageCount { get; init; }
    public decimal? GrossWeight { get; init; }
    public DateTime BookingDate { get; init; }
    public DateTime? EstimatedArrival { get; init; }
    public string Status { get; init; } = string.Empty;
    public string CurrencyCode { get; init; } = "PKR";
    public DateTime CreatedAt { get; init; }
}

public sealed record CargoPackageDto
{
    public int Id { get; init; }
    public string PackageType { get; init; } = string.Empty;
    public int Quantity { get; init; }
    public decimal? WeightKg { get; init; }
    public decimal? VolumeCbm { get; init; }
    public string? MarksAndNumbers { get; init; }
    public string? Description { get; init; }
}

public sealed record CargoTrackingEventDto
{
    public int Id { get; init; }
    public string? PreviousStatus { get; init; }
    public string NewStatus { get; init; } = string.Empty;
    public string? Remarks { get; init; }
    public string? Location { get; init; }
    public string Source { get; init; } = "Web";
    public DateTime EventDate { get; init; }
    public int? UpdatedBy { get; init; }
}

public sealed record CargoDocumentDto
{
    public int Id { get; init; }
    public string DocumentType { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string? MimeType { get; init; }
    public long SizeBytes { get; init; }
    public string VerificationStatus { get; init; } = "Uploaded";
    public string? RejectionRemarks { get; init; }
    public DateTime? ExpiryDate { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed record CargoFollowUpTaskDto
{
    public int Id { get; init; }
    public int ShipmentId { get; init; }
    public string? ShipmentNo { get; init; }
    public string TaskTitle { get; init; } = string.Empty;
    public string TargetParty { get; init; } = "Importer";
    public int? AssignedToUserId { get; init; }
    public string Priority { get; init; } = "Medium";
    public DateTime? DueDate { get; init; }
    public string Status { get; init; } = "Open";
    public string? Remarks { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed record CargoShipmentDetailDto
{
    public CargoShipmentListDto Summary { get; init; } = new();
    public string? CargoDescription { get; init; }
    public string? FreightPartnerName { get; init; }
    public decimal? NetWeight { get; init; }
    public decimal? VolumeCbm { get; init; }
    public DateTime? ActualArrival { get; init; }
    public int? BranchId { get; init; }
    public int? AssignedAgentUserId { get; init; }
    public string? Notes { get; init; }
    public IReadOnlyList<CargoPackageDto> Packages { get; init; } = [];
    public IReadOnlyList<CargoTrackingEventDto> TrackingHistory { get; init; } = [];
    public IReadOnlyList<CargoDocumentDto> Documents { get; init; } = [];
    public IReadOnlyList<CargoFollowUpTaskDto> FollowUpTasks { get; init; } = [];
}

public sealed record CargoPortalTrackingDto
{
    public string ShipmentNo { get; init; } = string.Empty;
    public string ImporterName { get; init; } = string.Empty;
    public string TransportMode { get; init; } = string.Empty;
    public string? OriginCity { get; init; }
    public string DestinationCity { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime? EstimatedArrival { get; init; }
    public int PackageCount { get; init; }
    public decimal? GrossWeight { get; init; }
    public IReadOnlyList<CargoTrackingEventDto> Timeline { get; init; } = [];
}

public sealed record CargoDemurrageRecordDto
{
    public int Id { get; init; }
    public int ShipmentId { get; init; }
    public string ShipmentNo { get; init; } = string.Empty;
    public string PortOrAirport { get; init; } = string.Empty;
    public int FreeDays { get; init; }
    public DateTime ArrivedAt { get; init; }
    public DateTime FreeDaysExpiry { get; init; }
    public decimal DailyRate { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal AccruedAmount { get; init; }
    public string Status { get; init; } = "Active";
    public string? Remarks { get; init; }
}
