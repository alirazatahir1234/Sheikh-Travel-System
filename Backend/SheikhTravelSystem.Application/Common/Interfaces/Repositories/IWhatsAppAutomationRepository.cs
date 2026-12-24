using System.Data;
using SheikhTravelSystem.Application.Features.WhatsApp.Automation;
using SheikhTravelSystem.Application.Features.WhatsApp.DTOs;

namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

public interface IWhatsAppAutomationRepository
{
    Task<IReadOnlyList<WhatsAppAutomationRuleDto>> GetRulesAsync(int tenantId, CancellationToken ct = default);

    Task<WhatsAppAutomationRuleDto?> GetRuleAsync(int tenantId, string eventType, CancellationToken ct = default);

    Task<WhatsAppAutomationRuleDto> UpsertRuleAsync(WhatsAppAutomationRuleDto rule, CancellationToken ct = default);

    Task<long> InsertEventAsync(
        AutomationEventInsert request,
        IDbTransaction? tx = null,
        CancellationToken ct = default);

    Task<WhatsAppAutomationEventRow?> GetEventAsync(long id, CancellationToken ct = default);

    Task<bool> ClaimEventAsync(long id, TimeSpan lockDuration, CancellationToken ct = default);

    Task MarkEventSentAsync(long id, int? messageId, string? recipientPhone, CancellationToken ct = default);

    Task MarkEventSkippedAsync(long id, string skipReason, CancellationToken ct = default);

    Task MarkEventFailedAsync(long id, string error, CancellationToken ct = default);

    Task RescheduleEventAsync(long id, DateTime newDueAtUtc, CancellationToken ct = default);

    Task CancelPendingForBookingAsync(
        int tenantId, int bookingId, IReadOnlyList<string>? eventTypes = null, CancellationToken ct = default);

    Task CancelPendingForTripAsync(int tenantId, int tripId, CancellationToken ct = default);

    Task<IReadOnlyList<long>> ListDueEventIdsAsync(DateTime utcNow, int take, CancellationToken ct = default);

    Task<IReadOnlyList<WhatsAppAutomationTimelineItemDto>> GetBookingTimelineAsync(
        int tenantId, int bookingId, CancellationToken ct = default);

    // Consents
    Task<WhatsAppConsentDto?> GetConsentAsync(int tenantId, string waId, CancellationToken ct = default);

    Task UpsertConsentOptInAsync(
        int tenantId, string waId, string source, string? note, int? userId, CancellationToken ct = default);

    Task OptOutAsync(int tenantId, string waId, CancellationToken ct = default);

    Task<bool> HasActiveOptInAsync(int tenantId, string waId, CancellationToken ct = default);

    // Tracking
    Task<TripTrackingLinkRow?> GetActiveTrackingLinkAsync(int tripId, CancellationToken ct = default);

    Task<TripTrackingLinkRow?> GetTrackingLinkByHashAsync(byte[] tokenHash, CancellationToken ct = default);

    Task<long> InsertTrackingLinkAsync(
        int tenantId, int tripId, int? bookingId, byte[] tokenHash, string tokenProtected,
        DateTime expiresAt, CancellationToken ct = default);

    Task RevokeTrackingLinksForTripAsync(int tripId, CancellationToken ct = default);

    Task ExpireTrackingLinksForTripAsync(int tripId, DateTime expiresAtUtc, CancellationToken ct = default);

    Task IncrementTrackingViewAsync(long linkId, CancellationToken ct = default);

    /// <summary>
    /// The vehicle's stored last position with the time of the GPS fix behind it. Null when the vehicle
    /// is not this company's, or the company has no recorded fix for it.
    /// </summary>
    Task<TrackingPositionDto?> GetLastVehiclePositionAsync(int tenantId, int vehicleId, CancellationToken ct = default);

    /// <summary>The company's name and its own phone (Settings → General); the phone is null when none is saved.</summary>
    Task<TrackingBrandDto?> GetTrackingBrandAsync(int tenantId, CancellationToken ct = default);

    Task<IReadOnlyList<TripTrackingLinkListRow>> ListTrackingLinksAsync(
        int tenantId, int take, int? tripId, bool activeOnly, CancellationToken ct = default);

    Task RevokeTrackingLinkAsync(int tenantId, long linkId, CancellationToken ct = default);

    Task<TripTrackingLinkRow?> GetTrackingLinkByIdAsync(int tenantId, long linkId, CancellationToken ct = default);

    // Ratings
    Task<bool> TryInsertTripRatingAsync(
        int tenantId, int tripId, int? driverId, int score, int? messageId, CancellationToken ct = default);

    // Booking snapshot for composer
    Task<AutomationBookingSnapshot?> GetBookingSnapshotAsync(int tenantId, int bookingId, CancellationToken ct = default);

    Task<AutomationTripSnapshot?> GetTripSnapshotAsync(int tenantId, int tripId, CancellationToken ct = default);

    Task<IReadOnlyList<int>> ListActiveEnRouteTripVehicleIdsAsync(CancellationToken ct = default);

    Task LinkMessageToAutomationAsync(int messageId, long automationEventId, CancellationToken ct = default);
}

public sealed record AutomationEventInsert(
    int TenantId,
    string EventType,
    int? BookingId,
    int? TripId,
    string DedupeKey,
    DateTime DueAt,
    string? PayloadJson = null);

public sealed record WhatsAppAutomationEventRow(
    long Id,
    int TenantId,
    string EventType,
    int? BookingId,
    int? TripId,
    string DedupeKey,
    byte Status,
    string? SkipReason,
    DateTime DueAt,
    int Attempts,
    string? Error,
    int? MessageId,
    string? RecipientPhone,
    string? PayloadJson);

public sealed record TripTrackingLinkRow(
    long Id,
    int TenantId,
    int TripId,
    int? BookingId,
    byte[] TokenHash,
    string TokenProtected,
    DateTime ExpiresAt,
    DateTime? RevokedAt,
    int ViewCount);

/// <summary>List projection — mutable properties so Dapper maps TokenProtected reliably.</summary>
public sealed class TripTrackingLinkListRow
{
    public long Id { get; init; }
    public int TripId { get; init; }
    public string? TripNumber { get; init; }
    public int? BookingId { get; init; }
    public DateTime ExpiresAt { get; init; }
    public DateTime? RevokedAt { get; init; }
    public int ViewCount { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>Data-Protection ciphertext; list/reveal handlers Unprotect for tenant admins only.</summary>
    public string? TokenProtected { get; init; }
    public string? CustomerName { get; init; }
    public int? VehicleId { get; init; }
    public string? PlateNumber { get; init; }
    public string? VehicleDescription { get; init; }
}

public sealed record AutomationBookingSnapshot(
    int Id,
    string BookingNumber,
    int Status,
    DateTime PickupTime,
    string? PickupAddress,
    int CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    string? PreferredLanguage,
    int? DriverId,
    string? DriverFirstName,
    int? VehicleId,
    string? VehicleDescription,
    string? PlateNumber,
    string? BookerPhone);

public sealed record AutomationTripSnapshot(
    int Id,
    string? TripNumber,
    int Status,
    int? BookingId,
    int? DriverId,
    string? DriverFirstName,
    int? VehicleId,
    string? VehicleDescription,
    string? PlateNumber,
    double? PickupLat,
    double? PickupLng,
    string? PickupAddress,
    double? DropoffLat,
    double? DropoffLng,
    string? DropoffAddress,
    DateTime? PickupAt,
    double? DistanceKm,
    decimal? TotalAmount,
    string? Currency,
    int TripType);
