using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.Rentals;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

public interface IRentalRepository
{
    Task<PagedResult<RentalRateDto>> GetRatesPagedAsync(
        int tenantId, int page, int pageSize, int? vehicleId, string? rateType, bool? isActive,
        CancellationToken cancellationToken = default);

    Task<RentalRateDto?> GetRateByIdAsync(int id, int tenantId, CancellationToken cancellationToken = default);

    Task<int> CreateRateAsync(int tenantId, CreateRentalRateDto dto, int? createdBy, CancellationToken cancellationToken = default);

    Task<bool> UpdateRateAsync(int id, int tenantId, UpdateRentalRateDto dto, CancellationToken cancellationToken = default);

    Task<bool> SoftDeleteRateAsync(int id, int tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The one active rate that prices this vehicle and rate type, or null when the company has none.
    /// Precedence when several match: a rate for this vehicle beats the fleet default (no vehicle); among
    /// equals the newest rate wins. Never throws for duplicates. A rate with no price (amount 0, saved before
    /// rates had to be above zero) is never chosen, so it cannot price a booking at 0.
    /// </summary>
    Task<RentalRateDto?> FindBestRateAsync(
        int tenantId, int vehicleId, string rateType, CancellationToken cancellationToken = default);

    Task<PagedResult<RentalBookingListItemDto>> GetBookingsPagedAsync(
        int tenantId, int page, int pageSize, string? status, int? vehicleId, int? customerId,
        CancellationToken cancellationToken = default);

    Task<RentalBookingDetailDto?> GetBookingByIdAsync(int id, int tenantId, CancellationToken cancellationToken = default);

    Task<bool> CustomerExistsAsync(int customerId, int tenantId, CancellationToken cancellationToken = default);

    Task<bool> VehicleExistsAsync(int vehicleId, int tenantId, CancellationToken cancellationToken = default);

    Task<bool> HasOverlappingBookingAsync(
        int tenantId, int vehicleId, DateTime startAt, DateTime endAt, int? excludeBookingId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores a draft booking and gives it the company's next rental number. Number and insert are one
    /// transaction under a per-company lock, so two bookings created at the same moment never get the same
    /// number. <paramref name="agreementTextFor"/> receives that number and returns the agreement text to
    /// store (the default agreement quotes the number).
    /// </summary>
    Task<int> CreateBookingAsync(
        int tenantId, CreateRentalBookingDto dto, decimal totalAmount,
        decimal depositAmount, decimal rateAmount, string? vehicleCategory,
        Func<string, string?> agreementTextFor,
        int? createdBy, CancellationToken cancellationToken = default);

    Task<(string? Name, string? RegistrationNumber, string? Model)?> GetVehicleSnapshotAsync(
        int vehicleId, int tenantId, CancellationToken cancellationToken = default);

    Task<string?> GetCustomerNameAsync(int customerId, int tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a draft or confirmed booking to a new period unless a confirmed or picked-up booking of the same
    /// vehicle overlaps it. The availability check and the write are one atomic step under a lock on the
    /// vehicle's bookings, so two concurrent writes cannot both pass the check.
    /// </summary>
    Task<RentalWriteOutcome> UpdateBookingScheduleAsync(
        int id, int tenantId, DateTime startAt, DateTime endAt,
        string? pickupLocation, string? returnLocation, string? notes,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Confirms a draft booking unless a confirmed or picked-up booking of the same vehicle overlaps its
    /// period. Atomic in the same way as <see cref="UpdateBookingScheduleAsync"/>: of two concurrent confirms
    /// for overlapping periods exactly one succeeds.
    /// </summary>
    Task<RentalWriteOutcome> ConfirmBookingAsync(int id, int tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels a draft or confirmed booking. False when the booking is missing or has moved on (picked up,
    /// returned, closed, already cancelled) — the status is checked in the same statement that writes it.
    /// </summary>
    Task<bool> CancelBookingAsync(int id, int tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hands a confirmed booking's vehicle over. False when the booking is not confirmed (any more) or the
    /// vehicle is still out on another rental of this company; the check and the write are one atomic step.
    /// </summary>
    Task<bool> MarkPickedUpAsync(
        int id, int tenantId, DateTime pickedUpAt, int? odometer, string? fuelLevel, string? notes,
        string depositStatus, decimal depositHeld, CancellationToken cancellationToken = default);

    /// <summary>
    /// The number of a rental of this company that still has the vehicle (picked up, return not recorded),
    /// other than <paramref name="exceptBookingId"/>; null when the vehicle is not out.
    /// </summary>
    Task<string?> FindUnreturnedRentalNumberAsync(
        int tenantId, int vehicleId, int exceptBookingId, CancellationToken cancellationToken = default);

    Task<bool> MarkReturnedAsync(
        int id, int tenantId, DateTime returnedAt, int? odometer, string? fuelLevel, string? notes,
        decimal damageCharges, string? damageNotes, decimal depositRefunded, string depositStatus,
        CancellationToken cancellationToken = default);

    Task<bool> CloseBookingAsync(int id, int tenantId, CancellationToken cancellationToken = default);

    Task<bool> SignAgreementAsync(
        int id, int tenantId, string signedBy, string agreementText, DateTime signedAt,
        CancellationToken cancellationToken = default);

    Task<int> RecordPaymentAsync(
        int tenantId, int rentalBookingId, RecordRentalPaymentDto dto, int? createdBy,
        CancellationToken cancellationToken = default);

    Task UpdateBookingPaymentTotalsAsync(
        int rentalBookingId, int tenantId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RentalPaymentDto>> GetPaymentsAsync(
        int rentalBookingId, int tenantId, CancellationToken cancellationToken = default);

    Task<RentalAvailabilityDto> CheckAvailabilityAsync(
        int tenantId, int vehicleId, DateTime from, DateTime to,
        CancellationToken cancellationToken = default);
}
