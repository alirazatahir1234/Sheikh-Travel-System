using System.Text.Json.Serialization;

namespace SheikhTravelSystem.Application.Features.CargoClearance.DTOs;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CargoDeliveryStatus
{
    Pending,
    Scheduled,
    Dispatched,
    Delivered,
    Failed
}

public sealed record CargoDeliveryDto
{
    public int Id { get; init; }
    public int ShipmentId { get; init; }
    public string DeliveryAddress { get; init; } = string.Empty;
    public string? City { get; init; }
    public string? VehicleNo { get; init; }
    public string? DriverName { get; init; }
    public string? DriverPhone { get; init; }
    public DateTime? ScheduledDate { get; init; }
    public DateTime? DispatchedAt { get; init; }
    public DateTime? DeliveredAt { get; init; }
    public string? ReceivedBy { get; init; }
    public string Status { get; init; } = "Scheduled";
    public string? Remarks { get; init; }
}

public sealed record CargoWarehouseReceiptDto
{
    public int Id { get; init; }
    public int ShipmentId { get; init; }
    public string ShipmentNo { get; init; } = string.Empty;
    public string WarehouseName { get; init; } = string.Empty;
    public string? StorageLocation { get; init; }
    public int ReceivedPackages { get; init; }
    public int DamagedPackages { get; init; }
    public int ShortPackages { get; init; }
    public string? ConditionNotes { get; init; }
    public string? HandedOverTo { get; init; }
    public DateTime? HandedOverAt { get; init; }
    public string Status { get; init; } = "Received";
    public DateTime ReceivedAt { get; init; }
}

public sealed record CargoNotificationRuleDto
{
    public int Id { get; init; }
    public string EventCode { get; init; } = string.Empty;
    public string Channel { get; init; } = "WhatsApp";
    public string RecipientRole { get; init; } = "Importer";
    public bool IsEnabled { get; init; }
    public string? TemplateText { get; init; }
}

public sealed record CargoExchangeRateDto
{
    public int Id { get; init; }
    public string FromCurrency { get; init; } = "USD";
    public string ToCurrency { get; init; } = "PKR";
    public decimal Rate { get; init; }
    public DateTime EffectiveDate { get; init; }
    public bool IsActive { get; init; }
}

public sealed record CargoChargeCategoryDto
{
    public int Id { get; init; }
    public string CategoryCode { get; init; } = string.Empty;
    public string CategoryName { get; init; } = string.Empty;
    public bool IsPassThrough { get; init; }
    public string DefaultCurrencyCode { get; init; } = "PKR";
    public bool IsActive { get; init; }
}

public sealed record CargoShipmentReportRowDto
{
    public int ShipmentId { get; init; }
    public string ShipmentNo { get; init; } = string.Empty;
    public string ImporterName { get; init; } = string.Empty;
    public string TransportMode { get; init; } = string.Empty;
    public string DestinationCity { get; init; } = string.Empty;
    public DateTime BookingDate { get; init; }
    public string Status { get; init; } = string.Empty;
    public string CurrencyCode { get; init; } = "PKR";
    public decimal TotalInvoiced { get; init; }
    public decimal TotalPaid { get; init; }
    public decimal BalanceAmount { get; init; }
}

public sealed record CargoOutstandingImporterDto
{
    public int ImporterId { get; init; }
    public string ImporterCode { get; init; } = string.Empty;
    public string CompanyName { get; init; } = string.Empty;
    public int OpenInvoices { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal TotalBilled { get; init; }
    public decimal TotalPaid { get; init; }
    public decimal OutstandingBalance { get; init; }
}

public sealed record CargoRevenueSummaryDto
{
    public string WindowLabel { get; init; } = "All time";
    public string CurrencyCode { get; init; } = "PKR";
    public int TotalShipments { get; init; }
    public decimal TotalServiceRevenue { get; init; }
    public decimal TotalOperatingCost { get; init; }
    public decimal TotalPassThroughDuty { get; init; }
    public decimal GrossProfit { get; init; }
}

public sealed record CargoBranchPerformanceDto
{
    public string DestinationCity { get; init; } = string.Empty;
    public int TotalShipments { get; init; }
    public int ReleasedOrDelivered { get; init; }
    public string CurrencyCode { get; init; } = "PKR";
    public decimal TotalInvoiced { get; init; }
}

/// <summary>Country and currency from the company's own settings. Null means the company has not set it: ask, never assume.</summary>
public sealed record CargoCompanyDefaultsDto
{
    public string? Country { get; init; }
    public string? CurrencyCode { get; init; }
}
