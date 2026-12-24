using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoTransport;

/// <summary>When a loaded truck reaches a place. Always an estimate: the road is known, the stops on the way are not.</summary>
public static class CargoArrival
{
    /// <summary>Route services time the road for a car. A loaded truck averages no more than this over a day.</summary>
    public const double TruckKmh = 50;

    /// <summary>Road length against the straight line when no route is known.</summary>
    public const double DefaultDetour = 1.3;

    /// <summary>Older than this, the position says nothing about now, so no arrival time is given.</summary>
    public static readonly TimeSpan MaxFixAge = TimeSpan.FromMinutes(30);

    /// <summary>How long one answer of the route service is used for a load.</summary>
    public static readonly TimeSpan RouteLifetime = TimeSpan.FromMinutes(10);

    public const double LeftAfterKm = 1;
    public const double ReachedWithinKm = 5;

    public static (double? KmLeft, DateTime? ExpectedAt) Estimate(
        CargoPositionDto? position, double? destinationLatitude, double? destinationLongitude, CargoRoute? route, bool hasLeft, DateTime utcNow)
    {
        var straight = GeoDistance.HaversineKm(position?.Latitude, position?.Longitude, destinationLatitude, destinationLongitude);
        if (position is null || straight is null) return (null, null);

        var detour = route is { StraightKm: > 1 } ? Math.Max(1, route.Km / route.StraightKm) : DefaultDetour;
        var km = straight.Value * detour;
        var routeKmh = route is { Minutes: > 0 } ? route.Km / route.Minutes * 60 : TruckKmh;
        var kmh = Math.Clamp(routeKmh, 10, TruckKmh);

        if (!hasLeft || utcNow - position.FixAt > MaxFixAge) return (Math.Round(km), null);
        return (Math.Round(km), RoundUpToFiveMinutes(utcNow.AddHours(km / kmh)));
    }

    private static DateTime RoundUpToFiveMinutes(DateTime value)
    {
        var step = TimeSpan.FromMinutes(5).Ticks;
        return new DateTime((value.Ticks + step - 1) / step * step, DateTimeKind.Utc);
    }
}
