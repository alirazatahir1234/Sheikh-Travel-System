using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;

namespace SheikhTravelSystem.Application.Features.GpsTracking.Services;

/// <summary>
/// Finds harsh braking, acceleration and cornering in a replay route when the
/// tracker did not report them itself. Only consecutive fixes at most
/// <see cref="MaxGapSeconds"/> apart are compared: on a 10–30 s report interval a
/// speed change says nothing about how sharply it happened, so nothing is flagged.
/// </summary>
public static class HarshDrivingDetector
{
    public const string HarshBraking = TraccarHarshEventMapper.HarshBraking;
    public const string HarshAcceleration = TraccarHarshEventMapper.HarshAcceleration;
    public const string HarshCornering = "harsh_cornering";

    /// <summary>≈ 3.0 m/s² — the usual telematics threshold for harsh braking.</summary>
    public const double BrakingKmhPerSecond = 11.0;

    /// <summary>≈ 2.8 m/s².</summary>
    public const double AccelerationKmhPerSecond = 10.0;

    /// <summary>Heading change per second that counts as a sharp turn at speed.</summary>
    public const double CorneringDegreesPerSecond = 30.0;
    public const double CorneringMinSpeedKmh = 30.0;
    public const double MinSpeedKmh = 15.0;
    public const double MaxGapSeconds = 4.0;

    /// <summary>One event per kind within this window (a brake spans several fixes).</summary>
    private static readonly TimeSpan Dedup = TimeSpan.FromSeconds(20);

    public static IReadOnlyList<TripEventDto> Detect(
        IReadOnlyList<TripReplayPositionDto> route,
        IReadOnlyList<TripEventDto>? existing = null)
    {
        var found = new List<TripEventDto>();
        if (route.Count < 2) return found;

        for (var i = 1; i < route.Count; i++)
        {
            var a = route[i - 1];
            var b = route[i];
            var dt = (b.Timestamp - a.Timestamp).TotalSeconds;
            if (dt <= 0 || dt > MaxGapSeconds) continue;

            var v0 = (double)a.SpeedKmh;
            var v1 = (double)b.SpeedKmh;
            var rate = (v1 - v0) / dt;

            if (rate <= -BrakingKmhPerSecond && v0 >= MinSpeedKmh)
            {
                Add(found, existing, b, HarshBraking,
                    $"Harsh braking · {v0:F0}→{v1:F0} km/h in {dt:F0} s");
                continue;
            }

            if (rate >= AccelerationKmhPerSecond && v1 >= MinSpeedKmh)
            {
                Add(found, existing, b, HarshAcceleration,
                    $"Harsh acceleration · {v0:F0}→{v1:F0} km/h in {dt:F0} s");
                continue;
            }

            if (a.Heading is { } h0 && b.Heading is { } h1
                && Math.Min(v0, v1) >= CorneringMinSpeedKmh)
            {
                var turn = Math.Abs(((h1 - h0 + 540) % 360) - 180);
                if (turn / dt >= CorneringDegreesPerSecond)
                {
                    Add(found, existing, b, HarshCornering,
                        $"Harsh cornering · {turn:F0}° at {v1:F0} km/h");
                }
            }
        }

        return found;
    }

    private static void Add(
        List<TripEventDto> found,
        IReadOnlyList<TripEventDto>? existing,
        TripReplayPositionDto at,
        string type,
        string label)
    {
        bool Near(TripEventDto e) =>
            (e.Time - at.Timestamp).Duration() <= Dedup && SameKind(e, type);

        if (found.Any(Near)) return;
        if (existing is not null && existing.Any(Near)) return;

        found.Add(new TripEventDto(
            at.Timestamp, type, at.Latitude, at.Longitude, at.Address, at.SpeedKmh, Label: label));
    }

    /// <summary>A tracker's own harsh alarm (type "alarm", label "Harsh braking") counts as the same kind.</summary>
    private static bool SameKind(TripEventDto e, string type)
    {
        if (string.Equals(e.Type, type, StringComparison.OrdinalIgnoreCase)) return true;
        var label = e.Label ?? string.Empty;
        return type switch
        {
            HarshBraking => label.Contains("braking", StringComparison.OrdinalIgnoreCase)
                || e.Type.Contains("hardBraking", StringComparison.OrdinalIgnoreCase),
            HarshAcceleration => label.Contains("acceleration", StringComparison.OrdinalIgnoreCase)
                || e.Type.Contains("hardAcceleration", StringComparison.OrdinalIgnoreCase),
            HarshCornering => label.Contains("cornering", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }
}
