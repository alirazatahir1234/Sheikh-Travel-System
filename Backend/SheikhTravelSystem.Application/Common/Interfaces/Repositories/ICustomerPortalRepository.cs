using SheikhTravelSystem.Application.Features.CustomerPortal.DTOs;
using SheikhTravelSystem.Application.Features.CustomerPortal.Queries;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

/// <summary>
/// Persistence for customer portal. SQL lives in Infrastructure.
/// TenantId must come from ITenantContext at the handler — never from the request body.
/// </summary>
public interface ICustomerPortalRepository
{
    // ── Booking access / customer identity ──────────────────────────────────
    Task<IReadOnlyList<int>> ResolvePortalCustomerIdsAsync(
        int tenantId, string phone, int? jwtCustomerId, CancellationToken cancellationToken = default);

    Task<bool> CustomerOwnsBookingAsync(
        int tenantId, int bookingId, string phone, int? customerId, CancellationToken cancellationToken = default);

    Task NormalizeCustomerPhonesAsync(CancellationToken cancellationToken = default);

    Task<int?> ResolveCustomerIdByPhoneAsync(int tenantId, string phone, CancellationToken cancellationToken = default);

    Task<int> EnsureCustomerAsync(string phone, string fullName, int tenantId, CancellationToken cancellationToken = default);

    Task WriteCustomerNotificationAsync(
        int customerId, string title, string message, string type, int? bookingId,
        CancellationToken cancellationToken = default);

    Task EnsureLoyaltyRowAsync(int customerId, CancellationToken cancellationToken = default);

    Task AddLoyaltyPointsAsync(int customerId, int points, CancellationToken cancellationToken = default);

    // ── Catalog ─────────────────────────────────────────────────────────────
    Task<IReadOnlyList<PortalRouteDto>> GetRoutesAsync(int tenantId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PortalVehicleDto>> GetVehiclesAsync(int tenantId, CancellationToken cancellationToken = default);

    Task<decimal?> GetRouteBasePriceAsync(int tenantId, int routeId, CancellationToken cancellationToken = default);

    Task<bool> VehicleExistsAndNotRetiredAsync(int tenantId, int vehicleId, CancellationToken cancellationToken = default);

    Task<decimal?> GetPerKmBasePriceAsync(int tenantId, CancellationToken cancellationToken = default);

    Task<int> GetFirstActiveRouteIdAsync(int tenantId, CancellationToken cancellationToken = default);

    Task<string?> GetRouteLabelAsync(int tenantId, int routeId, CancellationToken cancellationToken = default);

    Task<int?> GetVehicleSeatingCapacityAsync(int tenantId, int vehicleId, CancellationToken cancellationToken = default);

    Task<string?> GetVehicleLabelAsync(int tenantId, int vehicleId, CancellationToken cancellationToken = default);

    Task<string?> GetBookingNumberAsync(int tenantId, int bookingId, CancellationToken cancellationToken = default);

    Task<int?> GetPromoCodeIdAsync(string code, CancellationToken cancellationToken = default);

    Task<(int Id, decimal? Pct, decimal? Fixed)?> GetActivePromoAsync(string code, CancellationToken cancellationToken = default);

    // ── Bookings ────────────────────────────────────────────────────────────
    Task<IReadOnlyList<PortalBookingCardRow>> GetBookingCardsAsync(
        int tenantId, IReadOnlyList<int> customerIds, CancellationToken cancellationToken = default);

    Task<PortalBookingDetailHeadRow?> GetBookingDetailHeadAsync(
        int tenantId, int bookingId, IReadOnlyList<int> customerIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PortalPaymentLineDto>> GetBookingPaymentsAsync(
        int tenantId, int bookingId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetBookingSeatsAsync(
        int tenantId, int bookingId, CancellationToken cancellationToken = default);

    Task ApplyPortalBookingExtrasAsync(
        int tenantId, PortalBookingExtrasUpdate update, CancellationToken cancellationToken = default);

    Task<bool> IsSeatTakenAsync(
        int tenantId, int vehicleId, string seatLabel, DateTime windowStart, DateTime windowEnd,
        CancellationToken cancellationToken = default);

    Task InsertBookingSeatAsync(int bookingId, string seatLabel, CancellationToken cancellationToken = default);

    Task<(int Status, int? VehicleId, DateTime PickupTime)?> GetBookingStatusVehicleAsync(
        int tenantId, int bookingId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The vehicle's last speed with the time of the GPS fix behind it. Null when the vehicle is not this
    /// company's, or the company has no recorded fix for it.
    /// </summary>
    Task<PortalVehicleLiveLocation?> GetVehicleLiveLocationAsync(
        int tenantId, int vehicleId, CancellationToken cancellationToken = default);

    Task<string?> GetStartedBookingDriverPhoneAsync(
        int tenantId, int bookingId, CancellationToken cancellationToken = default);

    Task<PortalInvoiceRow?> GetInvoiceRowAsync(
        int tenantId, int bookingId, CancellationToken cancellationToken = default);

    Task<(int Status, DateTime PickupTime)?> GetBookingStatusPickupAsync(
        int tenantId, int bookingId, CancellationToken cancellationToken = default);

    Task CancelBookingAsync(int tenantId, int bookingId, CancellationToken cancellationToken = default);

    Task<PortalCheckoutBookingRow?> GetCheckoutBookingAsync(
        int tenantId, int bookingId, CancellationToken cancellationToken = default);

    // ── Addresses / notifications / loyalty / wallet / favorites ────────────
    Task<int> SaveAddressAsync(
        int customerId, string label, string addressLine, double? lat, double? lng,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PortalSavedAddressDto>> GetSavedAddressesAsync(
        int tenantId, int customerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PortalCustomerNotificationDto>> GetCustomerNotificationsAsync(
        int tenantId, int customerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<(string SeatLabel, int RowIndex, int ColIndex)>> GetVehicleSeatLayoutsAsync(
        int tenantId, int vehicleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetBookedSeatsNearPickupAsync(
        int tenantId, int vehicleId, DateTime pickupTime, CancellationToken cancellationToken = default);

    Task<(int Points, string Tier)> GetLoyaltyAsync(
        int tenantId, int customerId, CancellationToken cancellationToken = default);

    Task EnsureWalletRowAsync(int customerId, CancellationToken cancellationToken = default);

    Task<decimal> GetWalletBalanceAsync(
        int tenantId, int customerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PortalFavoriteRouteDto>> GetFavoriteRoutesAsync(
        int tenantId, int customerId, CancellationToken cancellationToken = default);

    Task<int> AddFavoriteRouteAsync(
        int customerId, int routeId, string? label, CancellationToken cancellationToken = default);
}

public sealed class PortalBookingCardRow
{
    public int Id { get; init; }
    public string BookingNumber { get; init; } = "";
    public string RouteLabel { get; init; } = "";
    public DateTime PickupTime { get; init; }
    public int Status { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal PaidAmount { get; init; }
}

public sealed class PortalBookingDetailHeadRow
{
    public int Id { get; init; }
    public string BookingNumber { get; init; } = "";
    public string RouteLabel { get; init; } = "";
    public DateTime PickupTime { get; init; }
    public int PassengerCount { get; init; }
    public string? VehicleName { get; init; }
    public int Status { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal PaidAmount { get; init; }
    public string? PickupAddress { get; init; }
    public string? DropoffAddress { get; init; }
    public int? DriverId { get; init; }
    public string? DriverName { get; init; }
    public decimal? DriverRating { get; init; }
    public int? DriverYears { get; init; }
}

/// <param name="UpdatedAt">When the position was recorded (UTC), not when the tracker was last in contact.</param>
public sealed record PortalVehicleLiveLocation(decimal? Speed, DateTime UpdatedAt);

public sealed class PortalInvoiceRow
{
    public string BookingNumber { get; init; } = "";
    public string RouteLabel { get; init; } = "";
    public DateTime PickupTime { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal PaidAmount { get; init; }
    public string CustomerName { get; init; } = "";
    public string CustomerPhone { get; init; } = "";
}

public sealed class PortalCheckoutBookingRow
{
    public decimal TotalAmount { get; init; }
    public decimal PaidAmount { get; init; }
    public string? Email { get; init; }
}

public sealed class PortalBookingExtrasUpdate
{
    public int BookingId { get; init; }
    public string? PreferredPaymentMethod { get; init; }
    public string? PickupAddress { get; init; }
    public string? DropoffAddress { get; init; }
    public double? PickupLat { get; init; }
    public double? PickupLng { get; init; }
    public double? DropLat { get; init; }
    public double? DropLng { get; init; }
    public decimal? QuotedDistanceKm { get; init; }
    public int? QuotedDurationMinutes { get; init; }
    public int? AdultCount { get; init; }
    public int? ChildCount { get; init; }
    public int? LuggageCount { get; init; }
    public int? PromoCodeId { get; init; }
    public decimal DiscountAmount { get; init; }
}
