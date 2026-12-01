using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

/// <summary>
/// Builds the vehicle cards for one AI turn from the vehicles its tools looked up
/// (<see cref="AiTurnVehicleTracker"/>). Data comes from the caller's scoped live roster, so a
/// card never shows a vehicle the user could not open on the live map. Make/model/year come from
/// the vehicle record; the driver (name, phone) from the same roster the live map shows.
/// </summary>
public sealed class AiAnswerCardBuilder(
    AiTurnVehicleTracker tracker,
    AiFleetSnapshot fleet,
    AiToolClock clock,
    ITenantContext tenantContext,
    IOptions<GpsSettings> gpsSettings,
    ILogger<AiAnswerCardBuilder> logger) : IAiAnswerCards
{
    public const int MaxCards = 3;
    public const string LiveMapRoute = "/gps-tracking/live";
    public const string PlaybackRoute = "/gps-tracking/history";
    public const string AlertsRoute = "/gps-tracking/alerts";
    public const string AssignTripRoute = "/trips/new";

    /// <summary>Null when the turn looked up no vehicle (or for another tenant's turn).</summary>
    public async Task<IReadOnlyList<AiAnswerCardDto>?> BuildAsync(int tenantId, CancellationToken cancellationToken)
    {
        if (tracker.VehicleIds.Count == 0 || tenantContext.TenantId != tenantId)
            return null;

        try
        {
            var zone = await clock.ZoneAsync(cancellationToken);
            var now = DateTime.UtcNow;
            var (fromUtc, toUtc) = tracker.RangeFromUtc is { } f && tracker.RangeToUtc is { } t
                ? (f, t)
                : AiToolClock.ResolveRange(null, null, zone, now);
            var stale = AiVehicleStatus.StaleMinutes(gpsSettings);

            var cards = new List<AiAnswerCardDto>();
            foreach (var id in tracker.VehicleIds.Take(MaxCards))
            {
                var v = await fleet.FindAsync(id, cancellationToken);
                if (v is not null)
                    cards.Add(Build(v, now, stale, fromUtc, toUtc, await fleet.ModelLabelAsync(id, cancellationToken)));
            }
            return cards.Count == 0 ? null : cards;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A card is decoration; the answer must still go out.
            logger.LogWarning(ex, "AI answer cards could not be built for tenant {TenantId}", tenantId);
            return null;
        }
    }

    internal static AiAnswerCardDto Build(
        GpsLiveFleetVehicleDto v, DateTime utcNow, int staleMinutes, DateTime fromUtc, DateTime toUtc,
        string? model = null)
    {
        var id = v.VehicleId.ToString(CultureInfo.InvariantCulture);
        var assignTrip = new Dictionary<string, string> { ["vehicleId"] = id };
        if (v.DriverId is { } driverId)
            assignTrip["driverId"] = driverId.ToString(CultureInfo.InvariantCulture);
        var hasFix = v.Latitude is not null && v.Longitude is not null && !(v.Latitude == 0 && v.Longitude == 0);
        return new AiAnswerCardDto(
            "vehicle",
            v.VehicleId,
            string.IsNullOrWhiteSpace(v.RegistrationNumber) ? null : v.RegistrationNumber,
            string.IsNullOrWhiteSpace(v.VehicleName) ? null : v.VehicleName,
            AiVehicleStatus.Of(v, utcNow, staleMinutes),
            hasFix ? v.Latitude : null,
            hasFix ? v.Longitude : null,
            v.Address,
            v.Speed,
            v.Ignition,
            v.LastUpdated is { } lu ? DateTime.SpecifyKind(lu, DateTimeKind.Utc) : null,
            [
                new AiAnswerActionDto("live_map", "Track live", LiveMapRoute,
                    new Dictionary<string, string> { ["vehicleId"] = id }),
                new AiAnswerActionDto("playback", "History", PlaybackRoute,
                    new Dictionary<string, string>
                    {
                        ["vehicleId"] = id,
                        ["preset"] = "custom",
                        ["from"] = Iso(fromUtc),
                        ["to"] = Iso(toUtc)
                    }),
                new AiAnswerActionDto("alerts", "Alerts", AlertsRoute,
                    new Dictionary<string, string> { ["vehicleId"] = id, ["tab"] = "events" }),
                new AiAnswerActionDto("assign_trip", "Assign trip", AssignTripRoute, assignTrip)
            ],
            Model: model,
            DriverId: v.DriverId,
            DriverName: string.IsNullOrWhiteSpace(v.DriverName) ? null : v.DriverName.Trim(),
            DriverPhone: string.IsNullOrWhiteSpace(v.DriverPhone) ? null : v.DriverPhone.Trim());
    }

    private static string Iso(DateTime utc)
        => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
