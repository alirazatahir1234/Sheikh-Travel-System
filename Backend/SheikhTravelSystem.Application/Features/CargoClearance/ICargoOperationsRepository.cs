using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance;

public interface ICargoOperationsRepository
{
    // Warehouse & Local Deliveries
    Task<IReadOnlyList<CargoWarehouseReceiptDto>> GetWarehouseReceiptsAsync(int tenantId, int? shipmentId, CancellationToken ct = default);
    Task<int> CreateWarehouseReceiptAsync(int tenantId, int? userId, CreateCargoWarehouseReceiptRequest request, CancellationToken ct = default);
    Task<bool> HandoverWarehouseReceiptAsync(int tenantId, int receiptId, string handedOverTo, CancellationToken ct = default);

    Task<IReadOnlyList<CargoDeliveryDto>> GetDeliveriesByShipmentAsync(int tenantId, int shipmentId, CancellationToken ct = default);
    Task<int> ScheduleDeliveryAsync(int tenantId, int? userId, ScheduleCargoDeliveryRequest request, CancellationToken ct = default);
    Task<bool> CompleteDeliveryAsync(int tenantId, int deliveryId, int? userId, CompleteCargoDeliveryRequest request, CancellationToken ct = default);

    // Notification Rules & Master Configuration
    Task<IReadOnlyList<CargoNotificationRuleDto>> GetNotificationRulesAsync(int tenantId, CancellationToken ct = default);
    Task<int> UpsertNotificationRuleAsync(int tenantId, UpsertCargoNotificationRuleRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<CargoExchangeRateDto>> GetExchangeRatesAsync(int tenantId, CancellationToken ct = default);
    Task<int> CreateExchangeRateAsync(int tenantId, int? userId, CreateCargoExchangeRateRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<CargoChargeCategoryDto>> GetChargeCategoriesAsync(int tenantId, CancellationToken ct = default);
    Task<int> CreateChargeCategoryAsync(int tenantId, CreateCargoChargeCategoryRequest request, CancellationToken ct = default);

    /// <summary>The company's own country and currency, to start a form with. Either is null when not set.</summary>
    Task<CargoCompanyDefaultsDto> GetCompanyDefaultsAsync(int tenantId, CancellationToken ct = default);

    // Analytics & Reports
    Task<IReadOnlyList<CargoShipmentReportRowDto>> GetShipmentRegisterReportAsync(
        int tenantId, DateTime? fromDate, DateTime? toDate, string? status, string? transportMode, bool includeFinancials, CancellationToken ct = default);

    Task<IReadOnlyList<CargoOutstandingImporterDto>> GetOutstandingImportersReportAsync(int tenantId, CancellationToken ct = default);
    Task<CargoRevenueSummaryDto> GetRevenueSummaryReportAsync(int tenantId, DateTime? fromDate, DateTime? toDate, CancellationToken ct = default);
    Task<IReadOnlyList<CargoBranchPerformanceDto>> GetBranchPerformanceAsync(int tenantId, CancellationToken ct = default);
}

public sealed record CreateCargoWarehouseReceiptRequest(
    int ShipmentId,
    string WarehouseName,
    string? StorageLocation,
    int ReceivedPackages,
    int DamagedPackages,
    int ShortPackages,
    string? ConditionNotes);

public sealed record ScheduleCargoDeliveryRequest(
    int ShipmentId,
    string DeliveryAddress,
    string? City,
    string? VehicleNo,
    string? DriverName,
    string? DriverPhone,
    DateTime? ScheduledDate,
    string? Remarks);

public sealed record CompleteCargoDeliveryRequest(
    string ReceivedBy,
    string? SignatureStorageKey,
    string? PhotoStorageKey,
    string? Remarks);

public sealed record UpsertCargoNotificationRuleRequest(
    string EventCode,
    string Channel,
    string RecipientRole,
    bool IsEnabled,
    string? TemplateText);

public sealed record CreateCargoExchangeRateRequest(
    string FromCurrency,
    string ToCurrency,
    decimal Rate,
    DateTime EffectiveDate);

public sealed record CreateCargoChargeCategoryRequest(
    string CategoryCode,
    string CategoryName,
    bool IsPassThrough,
    string DefaultCurrencyCode);
