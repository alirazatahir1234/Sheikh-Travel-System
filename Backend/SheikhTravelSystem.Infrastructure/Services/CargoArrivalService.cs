using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.CargoTransport;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Infrastructure.Services;

/// <summary>
/// Kilometres left and arrival times for loads. The route service costs money per question, so a load asks at most
/// once every <see cref="CargoArrival.RouteLifetime"/>, for its furthest stop; other stops reuse that road's detour
/// and speed. Without an answer the straight line is used.
/// </summary>
public sealed class CargoArrivalService(
    ICargoTransportRepository repository,
    IGoogleRoutesService routes,
    ILogger<CargoArrivalService> logger) : ICargoArrivalService
{
    private const int AtOnce = 4;

    public async Task<IReadOnlyList<CargoLoadDto>> WithArrivalsAsync(
        int tenantId, IReadOnlyList<CargoLoadDto> loads, bool askRouteService, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        if (!askRouteService) return loads.Select(l => Estimate(l, now)).ToList();

        using var gate = new SemaphoreSlim(AtOnce);
        return await Task.WhenAll(loads.Select(async load =>
        {
            await gate.WaitAsync(ct);
            try { return Estimate(await WithFreshRouteAsync(tenantId, load, now, ct), now); }
            finally { gate.Release(); }
        }));
    }

    private static CargoLoadDto Estimate(CargoLoadDto load, DateTime now) => load with
    {
        Bilties = load.Bilties.Select(b =>
        {
            var (km, at) = CargoArrival.Estimate(load.Position, b.DestinationLatitude, b.DestinationLongitude, load.Route, load.LeftAt.HasValue, now);
            return b with { KmLeft = km, ExpectedAt = at };
        }).ToList()
    };

    private async Task<CargoLoadDto> WithFreshRouteAsync(int tenantId, CargoLoadDto load, DateTime now, CancellationToken ct)
    {
        // Nothing to ask for a vehicle that has not left, or whose position is too old to give an arrival time.
        if (load.Position is not { } position || load.LeftAt is null || now - position.FixAt > CargoArrival.MaxFixAge) return load;
        if (load.Route is { } known && now - known.CheckedAt < CargoArrival.RouteLifetime) return load;

        var furthest = load.Bilties
            .Select(b => (b.DestinationLatitude, b.DestinationLongitude,
                Km: GeoDistance.HaversineKm(position.Latitude, position.Longitude, b.DestinationLatitude, b.DestinationLongitude)))
            .Where(s => s.Km is > 1)
            .OrderByDescending(s => s.Km)
            .FirstOrDefault();
        if (furthest.Km is not double straight || !await repository.TryClaimRouteAsync(tenantId, load.LoadId, now, ct)) return load;

        try
        {
            var answer = await routes.ComputeRouteAsync(
                position.Latitude, position.Longitude, furthest.DestinationLatitude!.Value, furthest.DestinationLongitude!.Value, cancellationToken: ct);
            if (answer is not { DistanceMeters: > 0, DurationSeconds: > 0 }) return load;

            var route = new CargoRoute(now, answer.DistanceMeters / 1000d, (int)Math.Ceiling(answer.DurationSeconds / 60d), straight);
            await repository.SaveRouteAsync(tenantId, load.LoadId, route, answer.EncodedPolyline, ct);
            return load with { Route = route };
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // No route is not a failure of the page: the estimate falls back to the last answer or the straight line.
            logger.LogWarning(ex, "Route for cargo load {LoadId} could not be read.", load.LoadId);
            return load;
        }
    }
}
