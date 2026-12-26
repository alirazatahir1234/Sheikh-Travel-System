using System.Text.Json.Serialization;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Application.Features.CargoTransport.DTOs;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BiltyStatus { Waiting, OnTheWay, Delivered, Cancelled }

/// <summary>Who pays the freight: the receiver on delivery, the sender now, or the sender's monthly account.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FreightTerm { ToPay, Paid, OnAccount }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BiltyEventType { Created, Edited, Loaded, Left, Reached, Unloaded, Delivered, Cancelled }

/// <summary>A sender or a receiver.</summary>
public sealed record CargoPartyDto
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string? Phone { get; init; }
    public string City { get; init; } = "";
    public string? Address { get; init; }
    public string? Ntn { get; init; }
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
}

/// <summary>A place where this company took goods off a vehicle before.</summary>
public sealed record CargoPlaceDto
{
    public string Place { get; init; } = "";
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
}

/// <summary>Where a vehicle was when it last told us. The age is the age of the coordinates, not of the last contact.</summary>
public sealed record CargoPositionDto
{
    private readonly DateTime _fixAt;
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public double SpeedKmh { get; init; }
    public double? Heading { get; init; }
    public bool? Ignition { get; init; }
    public string? Address { get; init; }
    public DateTime FixAt { get => _fixAt; init => _fixAt = GpsUtcDateTime.AsUtc(value); }
    /// <summary>Since when it stands still; null while it moves or when that is not known.</summary>
    public DateTime? StoppedSince { get; init; }
}

public sealed record BiltyListItemDto
{
    private readonly DateTime _createdAt;
    private readonly DateTime? _deliveredAt;
    public int Id { get; init; }
    public string BiltyNo { get; init; } = "";
    public BiltyStatus Status { get; init; }
    public DateTime CreatedAt { get => _createdAt; init => _createdAt = GpsUtcDateTime.AsUtc(value); }
    public string OriginCity { get; init; } = "";
    public string DestinationCity { get; init; } = "";
    public string CurrentPlace { get; init; } = "";
    public string SenderName { get; init; } = "";
    public string ReceiverName { get; init; } = "";
    public string Goods { get; init; } = "";
    public string Packing { get; init; } = "";
    public int PackageCount { get; init; }
    public decimal WeightKg { get; init; }
    public decimal Freight { get; init; }
    public string CurrencyCode { get; init; } = "";
    public FreightTerm PaymentTerm { get; init; }
    public DateTime? DeliveredAt { get => _deliveredAt; init => _deliveredAt = GpsUtcDateTime.AsUtc(value); }
    public int? LoadId { get; init; }
    public string? VehiclePlate { get; init; }
    public bool HasLeft { get; init; }
    public DateTime? ExpectedAt { get; init; }
    /// <summary>Destination coordinates, for the arrival estimate.</summary>
    [JsonIgnore] public double? DestinationLatitude { get; init; }
    [JsonIgnore] public double? DestinationLongitude { get; init; }
}

/// <summary>Counters of one window: everything from the last <see cref="Days"/> days, and older bilties not delivered yet.</summary>
public sealed record BiltySummaryDto
{
    public int Days { get; init; }
    public int All { get; init; }
    public int Waiting { get; init; }
    public int OnTheWay { get; init; }
    public int Delivered { get; init; }
    public int Cancelled { get; init; }
}

public sealed record BiltyEventDto
{
    private readonly DateTime _occurredAt;
    public int Id { get; init; }
    public BiltyEventType EventType { get; init; }
    public string? Place { get; init; }
    public string? VehiclePlate { get; init; }
    public int? PackageCount { get; init; }
    public string? Note { get; init; }
    public DateTime OccurredAt { get => _occurredAt; init => _occurredAt = GpsUtcDateTime.AsUtc(value); }
}

/// <summary>One stretch of the packages' way: on which vehicle, from where to where, and when.</summary>
public sealed record BiltyMovementDto
{
    private readonly DateTime _loadedAt;
    private readonly DateTime? _unloadedAt;
    public int LoadId { get; init; }
    public string VehiclePlate { get; init; } = "";
    public string? DriverName { get; init; }
    public string FromPlace { get; init; } = "";
    public string? ToPlace { get; init; }
    public DateTime LoadedAt { get => _loadedAt; init => _loadedAt = GpsUtcDateTime.AsUtc(value); }
    public DateTime? UnloadedAt { get => _unloadedAt; init => _unloadedAt = GpsUtcDateTime.AsUtc(value); }
    public bool IsDelivery { get; init; }
    public int Packages { get; init; }
}

/// <summary>What the company prints at the top of its papers. Empty lines are left out, never invented.</summary>
public sealed record CargoCompanyDto
{
    public string Name { get; init; } = "";
    public string? Phone { get; init; }
    public string? Address { get; init; }
    public string? TaxNumber { get; init; }
}

public sealed record BiltyDetailDto
{
    private readonly DateTime _createdAt;
    private readonly DateTime? _deliveredAt;
    private readonly DateTime? _cancelledAt;
    public int Id { get; init; }
    public string BiltyNo { get; init; } = "";
    public string PublicCode { get; init; } = "";
    public BiltyStatus Status { get; init; }
    public DateTime CreatedAt { get => _createdAt; init => _createdAt = GpsUtcDateTime.AsUtc(value); }

    public int? SenderPartyId { get; init; }
    public string SenderName { get; init; } = "";
    public string? SenderPhone { get; init; }
    public string? SenderNtn { get; init; }
    public string OriginCity { get; init; } = "";
    public string? OriginAddress { get; init; }
    public double? OriginLatitude { get; init; }
    public double? OriginLongitude { get; init; }

    public int? ReceiverPartyId { get; init; }
    public string ReceiverName { get; init; } = "";
    public string? ReceiverPhone { get; init; }
    public string? ReceiverNtn { get; init; }
    public string DestinationCity { get; init; } = "";
    public string? DestinationAddress { get; init; }
    public double? DestinationLatitude { get; init; }
    public double? DestinationLongitude { get; init; }

    public string CurrentPlace { get; init; } = "";
    public string Goods { get; init; } = "";
    public string Packing { get; init; } = "";
    public int PackageCount { get; init; }
    public decimal WeightKg { get; init; }
    public decimal? GoodsValue { get; init; }
    public string? Reason { get; init; }
    public decimal Freight { get; init; }
    public string CurrencyCode { get; init; } = "";
    public FreightTerm PaymentTerm { get; init; }

    public DateTime? DeliveredAt { get => _deliveredAt; init => _deliveredAt = GpsUtcDateTime.AsUtc(value); }
    public string? ReceivedBy { get; init; }
    public string? ReceivedByPhone { get; init; }
    public string? DeliveryNote { get; init; }
    public DateTime? CancelledAt { get => _cancelledAt; init => _cancelledAt = GpsUtcDateTime.AsUtc(value); }
    public string? CancelReason { get; init; }

    /// <summary>True until the goods first go on a vehicle; after that the bilty is a record and is not rewritten.</summary>
    public bool CanEdit { get; init; }
    public CargoCompanyDto Company { get; init; } = new();
    public IReadOnlyList<BiltyEventDto> Events { get; init; } = [];
    public IReadOnlyList<BiltyMovementDto> Movements { get; init; } = [];

    /// <summary>The vehicle carrying the goods now, or null.</summary>
    public BiltyVehicleDto? Vehicle { get; init; }
}

public sealed record BiltyVehicleDto
{
    public int LoadId { get; init; }
    public int VehicleId { get; init; }
    public string VehiclePlate { get; init; } = "";
    public string? VehicleType { get; init; }
    public string? DriverName { get; init; }
    public string? DriverPhone { get; init; }
    public bool HasLeft { get; init; }
    public CargoPositionDto? Position { get; init; }
    public double? KmLeft { get; init; }
    public DateTime? ExpectedAt { get; init; }
}

/// <summary>A vehicle someone may load, or why not.</summary>
public sealed record CargoVehicleDto
{
    private readonly DateTime? _lastAt;
    public int VehicleId { get; init; }
    public string Plate { get; init; } = "";
    public string? Name { get; init; }
    public string? VehicleType { get; init; }
    public decimal? PayloadKg { get; init; }
    /// <summary>Who usually drives it.</summary>
    public string? DriverName { get; init; }
    public string? DriverPhone { get; init; }
    public CargoPositionDto? Position { get; init; }
    public int? BusyLoadId { get; init; }
    public string? BusyTo { get; init; }
    public DateTime? BusyExpectedAt { get; init; }
    public DateTime? BusySince { get; init; }
    public int BusyBilties { get; init; }
    /// <summary>Where its last finished trip ended, and when.</summary>
    public string? LastTo { get; init; }
    public DateTime? LastAt { get => _lastAt; init => _lastAt = GpsUtcDateTime.AsUtc(value); }
    /// <summary>In the workshop: shown, but not offered.</summary>
    public bool InMaintenance { get; init; }
}

public sealed record LoadBiltyDto
{
    public int Id { get; init; }
    public string BiltyNo { get; init; } = "";
    public string Packing { get; init; } = "";
    public int PackageCount { get; init; }
    public decimal WeightKg { get; init; }
    public string DestinationCity { get; init; } = "";
    public string? DestinationAddress { get; init; }
    public double? DestinationLatitude { get; init; }
    public double? DestinationLongitude { get; init; }
    public string ReceiverName { get; init; } = "";
    public string? ReceiverPhone { get; init; }
    public decimal Freight { get; init; }
    public string CurrencyCode { get; init; } = "";
    public FreightTerm PaymentTerm { get; init; }
    public bool OnBoard { get; init; }
    public double? KmLeft { get; init; }
    public DateTime? ExpectedAt { get; init; }
}

/// <summary>A vehicle with goods on it: the live map card, and the driver's load sheet.</summary>
public sealed record CargoLoadDto
{
    private readonly DateTime _loadedAt;
    private readonly DateTime? _leftAt;
    private readonly DateTime? _closedAt;
    public int LoadId { get; init; }
    public int VehicleId { get; init; }
    public string VehiclePlate { get; init; } = "";
    public string? VehicleType { get; init; }
    public string? DriverName { get; init; }
    public string? DriverPhone { get; init; }
    public bool IsOpen { get; init; }
    public string FromPlace { get; init; } = "";
    public DateTime LoadedAt { get => _loadedAt; init => _loadedAt = GpsUtcDateTime.AsUtc(value); }
    public DateTime? LeftAt { get => _leftAt; init => _leftAt = GpsUtcDateTime.AsUtc(value); }
    public DateTime? ClosedAt { get => _closedAt; init => _closedAt = GpsUtcDateTime.AsUtc(value); }
    public CargoPositionDto? Position { get; init; }
    public IReadOnlyList<LoadBiltyDto> Bilties { get; init; } = [];
    public int Packages => Bilties.Sum(b => b.PackageCount);
    public decimal WeightKg => Bilties.Sum(b => b.WeightKg);
    public CargoCompanyDto? Company { get; init; }

    [JsonIgnore] public CargoRoute? Route { get; init; }
}

/// <summary>The last road route asked for a load. It gives the detour and speed for every stop, not only the last one.</summary>
public sealed record CargoRoute(DateTime CheckedAt, double Km, int Minutes, double StraightKm);

public sealed record CargoTrackPointDto(double Latitude, double Longitude, DateTime At);

/// <summary>The way travelled, and the road still ahead when the route service gave one.</summary>
public sealed record CargoTrackDto(IReadOnlyList<CargoTrackPointDto> Travelled, string? AheadPolyline);
