using System.Text.Json.Serialization;

namespace SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CargoInvoiceStatus
{
    Unpaid,
    PartiallyPaid,
    Paid,
    Overdue,
    Void
}

public sealed record CargoInvoiceLineDto
{
    public int Id { get; init; }
    public string LineType { get; init; } = "ServiceRevenue";
    public string Description { get; init; } = string.Empty;
    public decimal Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal Amount { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public bool IsPassThrough { get; init; }
}

public sealed record CargoCustomerPaymentDto
{
    public int Id { get; init; }
    public int InvoiceId { get; init; }
    public decimal Amount { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal ExchangeRate { get; init; }
    public DateTime PaymentDate { get; init; }
    public string PaymentMethod { get; init; } = string.Empty;
    public string? ReferenceNo { get; init; }
    public string Status { get; init; } = "Completed";
}

public sealed record CargoInvoiceDto
{
    public int Id { get; init; }
    public string InvoiceNo { get; init; } = string.Empty;
    public int ShipmentId { get; init; }
    public int ImporterId { get; init; }
    public string InvoiceType { get; init; } = "ServiceInvoice";
    public DateTime InvoiceDate { get; init; }
    public DateTime? DueDate { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal ExchangeRate { get; init; }
    public decimal SubTotal { get; init; }
    public decimal TaxAmount { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal PaidAmount { get; init; }
    public decimal BalanceAmount { get; init; }
    public string Status { get; init; } = "Unpaid";
    public string? Notes { get; init; }
    public IReadOnlyList<CargoInvoiceLineDto> Lines { get; init; } = [];
    public IReadOnlyList<CargoCustomerPaymentDto> Payments { get; init; } = [];
}

public sealed record CargoPartnerDto
{
    public int Id { get; init; }
    public string PartnerCode { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string PartnerType { get; init; } = string.Empty;
    public string? ContactPerson { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? City { get; init; }
    public string Country { get; init; } = "Pakistan";
    public string CurrencyCode { get; init; } = "PKR";
    public bool IsActive { get; init; }
}

public sealed record CargoShipmentChargeDto
{
    public int Id { get; init; }
    public int ShipmentId { get; init; }
    public int? PartnerId { get; init; }
    public string ChargeCategory { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public decimal CostAmount { get; init; }
    public decimal BillableAmount { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal ExchangeRate { get; init; }
    public bool IsPassThrough { get; init; }
}

public sealed record CargoShipmentProfitabilityDto
{
    public int ShipmentId { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal TotalPassThroughCost { get; init; }
    public decimal TotalOperatingCost { get; init; }
    public decimal TotalServiceRevenue { get; init; }
    public decimal GrossProfit { get; init; }
    public IReadOnlyList<CargoShipmentChargeDto> Charges { get; init; } = [];
}

public sealed record CargoVendorBillDto
{
    public int Id { get; init; }
    public int PartnerId { get; init; }
    public string PartnerName { get; init; } = string.Empty;
    public int? ShipmentId { get; init; }
    public string? ShipmentNo { get; init; }
    public string BillNumber { get; init; } = string.Empty;
    public DateTime BillDate { get; init; }
    public DateTime? DueDate { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal ExchangeRate { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal PaidAmount { get; init; }
    public decimal BalanceAmount { get; init; }
    public string Status { get; init; } = "Unpaid";
    public string? Notes { get; init; }
}

public sealed record CargoVendorPaymentDto
{
    public int Id { get; init; }
    public int VendorBillId { get; init; }
    public int PartnerId { get; init; }
    public decimal Amount { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal ExchangeRate { get; init; }
    public DateTime PaymentDate { get; init; }
    public string PaymentMethod { get; init; } = string.Empty;
    public string? ReferenceNo { get; init; }
    public string Status { get; init; } = "Completed";
}
