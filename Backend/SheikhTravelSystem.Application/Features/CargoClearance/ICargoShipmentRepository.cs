using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance;

public interface ICargoShipmentRepository
{
    Task<CargoDashboardSummaryDto> GetDashboardSummaryAsync(int tenantId, CancellationToken ct = default);

    // Importers & PSW Authorizations
    Task<IReadOnlyList<CargoImporterDto>> GetImportersAsync(int tenantId, string? search, bool? isActive, CancellationToken ct = default);
    Task<CargoImporterDto?> GetImporterByIdAsync(int tenantId, int id, bool includeUnmaskedPii, CancellationToken ct = default);
    Task<int> CreateImporterAsync(int tenantId, int? userId, CreateCargoImporterRequest request, CancellationToken ct = default);
    Task<bool> UpdateImporterAsync(
        int tenantId,
        int id,
        int? userId,
        bool canManageFinance,
        UpdateCargoImporterRequest request,
        CancellationToken ct = default);
    Task<bool> SoftDeleteImporterAsync(int tenantId, int id, int? userId, CancellationToken ct = default);

    Task<IReadOnlyList<CargoPswAuthorizationDto>> GetPswAuthorizationsAsync(int tenantId, int? importerId, CancellationToken ct = default);
    Task<int> CreatePswAuthorizationAsync(int tenantId, int? userId, CreateCargoPswAuthRequest request, CancellationToken ct = default);

    // Shipments & Tracking
    Task<IReadOnlyList<CargoShipmentListDto>> GetShipmentsAsync(
        int tenantId,
        string? status,
        string? transportMode,
        int? importerId,
        DateTime? fromDate,
        DateTime? toDate,
        string? search,
        CancellationToken ct = default);

    Task<CargoShipmentDetailDto?> GetShipmentByIdAsync(int tenantId, int id, CancellationToken ct = default);
    Task<bool> ShipmentExistsAsync(int tenantId, int shipmentId, CancellationToken ct = default);
    Task<int> CreateShipmentAsync(int tenantId, int? userId, CreateCargoShipmentRequest request, CancellationToken ct = default);
    Task<bool> AddTrackingEventAsync(int tenantId, int shipmentId, int? userId, AddCargoTrackingEventRequest request, CancellationToken ct = default);
    Task<CargoPortalTrackingDto?> TrackShipmentByNumberAsync(int tenantId, string shipmentNo, CancellationToken ct = default);

    // Follow-ups & Demurrage
    Task<IReadOnlyList<CargoFollowUpTaskDto>> GetFollowUpTasksAsync(int tenantId, int? shipmentId, string? status, CancellationToken ct = default);
    Task<int> CreateFollowUpTaskAsync(int tenantId, int? userId, CreateCargoFollowUpTaskRequest request, CancellationToken ct = default);
    Task<bool> UpdateFollowUpTaskStatusAsync(int tenantId, int taskId, string status, string? remarks, CancellationToken ct = default);

    Task<IReadOnlyList<CargoDemurrageRecordDto>> GetDemurrageRecordsAsync(int tenantId, string? status, CancellationToken ct = default);
    Task<int> CreateDemurrageRecordAsync(int tenantId, int? userId, CreateCargoDemurrageRequest request, CancellationToken ct = default);
}

public sealed record CreateCargoImporterRequest(
    string ImporterCode,
    string CompanyName,
    string? ContactPerson,
    string? Ntn,
    string? Strn,
    string? Cnic,
    string? Email,
    string? Mobile,
    string? WhatsApp,
    string? Address,
    string? City,
    string Country,
    string CustomerType,
    decimal CreditLimit,
    string CurrencyCode,
    int PaymentTermsDays);

public sealed record UpdateCargoImporterRequest(
    string CompanyName,
    string? ContactPerson,
    string? Ntn,
    string? Strn,
    string? Cnic,
    string? Email,
    string? Mobile,
    string? WhatsApp,
    string? Address,
    string? City,
    string Country,
    string CustomerType,
    decimal CreditLimit,
    string CurrencyCode,
    int PaymentTermsDays,
    bool IsActive);

public sealed record CreateCargoPswAuthRequest(
    int ImporterId,
    string PswTraderId,
    string? ClearingAgentNtn,
    string AuthorizationRef,
    DateTime ValidFrom,
    DateTime? ValidTo,
    string? Notes);

public sealed record CreateCargoPackageItem(
    string PackageType,
    int Quantity,
    decimal? WeightKg,
    decimal? VolumeCbm,
    string? MarksAndNumbers,
    string? Description);

public sealed record CreateCargoShipmentRequest(
    int ImporterId,
    int? BranchId,
    CargoTransportMode TransportMode,
    string? CargoDescription,
    string? OriginCountry,
    string? OriginCity,
    string DestinationCity,
    string? AwbNumber,
    string? BlNumber,
    string? RoadConsignmentNo,
    string? FreightPartnerName,
    decimal? GrossWeight,
    decimal? NetWeight,
    decimal? VolumeCbm,
    int PackageCount,
    DateTime BookingDate,
    DateTime? EstimatedArrival,
    string CurrencyCode,
    string? Notes,
    IReadOnlyList<CreateCargoPackageItem> Packages);

public sealed record AddCargoTrackingEventRequest(
    CargoShipmentStatus NewStatus,
    string? Remarks,
    string? Location,
    string Source);

public sealed record CreateCargoFollowUpTaskRequest(
    int ShipmentId,
    string TaskTitle,
    string TargetParty,
    int? AssignedToUserId,
    CargoTaskPriority Priority,
    DateTime? DueDate,
    string? Remarks);

public sealed record CreateCargoDemurrageRequest(
    int ShipmentId,
    string PortOrAirport,
    int FreeDays,
    DateTime ArrivedAt,
    decimal DailyRate,
    string CurrencyCode,
    string? Remarks);
