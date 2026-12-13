using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;

namespace SheikhTravelSystem.Application.Features.GpsTracking.TripShare;

public record CreateTripShareRequest(int VehicleId, DateTime From, DateTime To, int? ExpiresInHours);

public record TripShareLinkDto(string Token, string Url, DateTime ExpiresAt);

/// <summary>
/// What an anonymous viewer of a shared trip gets: the vehicle's name and plate, the
/// route and its stops and events. No driver phone, device identifiers or tenant data.
/// </summary>
public record SharedTripDto(
    string? VehicleName,
    string? PlateNumber,
    DateTime From,
    DateTime To,
    DateTime ExpiresAt,
    IReadOnlyList<TripReplayPositionDto> Route,
    IReadOnlyList<TripReplayPositionDto> Playback,
    IReadOnlyList<TripStopDto> Stops,
    IReadOnlyList<TripEventDto> Events,
    TripReplaySummaryDto? Summary,
    string? TimeZoneId);

public interface ITripShareService
{
    Task<TripShareLinkDto> CreateAsync(CreateTripShareRequest request, CancellationToken cancellationToken);

    /// <returns>Null when the token is invalid, tampered with or expired.</returns>
    Task<SharedTripDto?> LoadAsync(string token, CancellationToken cancellationToken);
}
