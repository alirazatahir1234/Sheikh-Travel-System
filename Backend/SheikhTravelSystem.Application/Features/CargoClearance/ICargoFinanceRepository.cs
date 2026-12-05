using SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoClearance;

public interface ICargoFinanceRepository
{
    Task<IReadOnlyList<CargoInvoiceDto>> GetInvoicesByShipmentAsync(int tenantId, int shipmentId, CancellationToken ct = default);
    Task<int> CreateInvoiceAsync(int tenantId, int? userId, CreateCargoInvoiceRequest request, CancellationToken ct = default);
    Task<int> RecordCustomerPaymentAsync(int tenantId, int? userId, RecordCargoCustomerPaymentRequest request, CancellationToken ct = default);

    Task<CargoShipmentProfitabilityDto> GetShipmentProfitabilityAsync(int tenantId, int shipmentId, CancellationToken ct = default);
    Task<int> AddShipmentChargeAsync(int tenantId, int? userId, AddCargoShipmentChargeRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<CargoPartnerDto>> GetPartnersAsync(int tenantId, string? partnerType, CancellationToken ct = default);
    Task<int> CreatePartnerAsync(int tenantId, int? userId, CreateCargoPartnerRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<CargoVendorBillDto>> GetVendorBillsAsync(int tenantId, int? partnerId, string? status, CancellationToken ct = default);
    Task<int> CreateVendorBillAsync(int tenantId, int? userId, CreateCargoVendorBillRequest request, CancellationToken ct = default);
    Task<int> RecordVendorPaymentAsync(int tenantId, int? userId, RecordCargoVendorPaymentRequest request, CancellationToken ct = default);
}

public sealed record CreateCargoInvoiceLineInput(
    string LineType,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    string CurrencyCode,
    bool IsPassThrough);

public sealed record CreateCargoInvoiceRequest(
    int ShipmentId,
    string InvoiceType,
    DateTime InvoiceDate,
    DateTime? DueDate,
    string CurrencyCode,
    decimal ExchangeRate,
    decimal TaxAmount,
    decimal DiscountAmount,
    string? Notes,
    IReadOnlyList<CreateCargoInvoiceLineInput> Lines);

public sealed record RecordCargoCustomerPaymentRequest(
    int InvoiceId,
    decimal Amount,
    string CurrencyCode,
    decimal ExchangeRate,
    DateTime PaymentDate,
    string PaymentMethod,
    string? ReferenceNo,
    string? Notes);

public sealed record CreateCargoPartnerRequest(
    string PartnerCode,
    string Name,
    string PartnerType,
    string? ContactPerson,
    string? Phone,
    string? Email,
    string? City,
    string Country,
    string CurrencyCode);

public sealed record AddCargoShipmentChargeRequest(
    int ShipmentId,
    int? PartnerId,
    string ChargeCategory,
    string Description,
    decimal CostAmount,
    decimal BillableAmount,
    string CurrencyCode,
    decimal ExchangeRate,
    bool IsPassThrough);

public sealed record CreateCargoVendorBillRequest(
    int PartnerId,
    int? ShipmentId,
    string BillNumber,
    DateTime BillDate,
    DateTime? DueDate,
    string CurrencyCode,
    decimal ExchangeRate,
    decimal TotalAmount,
    string? Notes);

public sealed record RecordCargoVendorPaymentRequest(
    int VendorBillId,
    decimal Amount,
    string CurrencyCode,
    decimal ExchangeRate,
    DateTime PaymentDate,
    string PaymentMethod,
    string? ReferenceNo,
    string? Notes);
