using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Pure statistical driving and parking behavior baseline engine.
/// Learns each vehicle's 24-hour driving histogram, speed mean/stddev, daily distance,
/// and primary parking cluster centroid/radius, then scores live positions against the baseline.
/// </summary>
public static class GuardianBehaviorBaselineEngine
{
    public const int MinimumSamplesForMaturity = 30;
    private const double MovingSpeedThresholdKmh = 5.0;
    private const double ParkedSpeedThresholdKmh = 3.0;
    private const double ParkingGridDegrees = 0.002; // ~220 m spatial grid bucket

    public static VehicleBehaviorBaselineDto Train(
        int tenantId,
        int vehicleId,
        string vehicleName,
        string plateNumber,
        IReadOnlyList<VehiclePositionSample> samples,
        DateTime trainedAtUtc)
    {
        var hourlyCounts = new int[24];
        var movingSpeeds = new List<double>();
        var parkedPoints = new List<(double Lat, double Lng)>();
        var dailyDistances = new Dictionary<DateOnly, double>();

        var ordered = samples
            .Where(s => s.Latitude != 0 || s.Longitude != 0)
            .OrderBy(s => s.LocalTimestamp)
            .ToList();

        VehiclePositionSample? prev = null;
        foreach (var s in ordered)
        {
            var spd = (double)s.SpeedKmh;
            if (spd >= MovingSpeedThresholdKmh)
            {
                hourlyCounts[Math.Clamp(s.LocalTimestamp.Hour, 0, 23)]++;
                movingSpeeds.Add(spd);
            }
            else if (spd <= ParkedSpeedThresholdKmh)
            {
                parkedPoints.Add((s.Latitude, s.Longitude));
            }

            if (prev is not null && prev.LocalTimestamp.Date == s.LocalTimestamp.Date)
            {
                var dtSec = (s.LocalTimestamp - prev.LocalTimestamp).TotalSeconds;
                if (dtSec is > 0 and <= 3600)
                {
                    var distKm = GuardianAlertingPolicy.DistanceMeters(prev.Latitude, prev.Longitude, s.Latitude, s.Longitude) / 1000.0;
                    if (distKm <= 150.0)
                    {
                        var day = DateOnly.FromDateTime(s.LocalTimestamp);
                        dailyDistances[day] = dailyDistances.GetValueOrDefault(day) + distKm;
                    }
                }
            }
            prev = s;
        }

        var totalMoving = Math.Max(1, movingSpeeds.Count);
        var hourlyShares = hourlyCounts.Select(c => Math.Round((double)c / totalMoving, 4)).ToArray();

        var (avgSpeed, stdSpeed) = MeanAndStdDev(movingSpeeds);
        var maxSpeed = movingSpeeds.Count > 0 ? Math.Round(movingSpeeds.Max(), 1) : 0;

        var (avgDailyDist, stdDailyDist) = MeanAndStdDev(dailyDistances.Values.ToList());

        double? parkLat = null;
        double? parkLng = null;
        var parkRadius = 350;
        if (parkedPoints.Count >= 5)
        {
            var topCluster = parkedPoints
                .GroupBy(p => (
                    LatBucket: (int)Math.Floor(p.Lat / ParkingGridDegrees),
                    LngBucket: (int)Math.Floor(p.Lng / ParkingGridDegrees)))
                .OrderByDescending(g => g.Count())
                .First()
                .ToList();

            parkLat = Math.Round(topCluster.Average(p => p.Lat), 6);
            parkLng = Math.Round(topCluster.Average(p => p.Lng), 6);

            var distances = topCluster
                .Select(p => GuardianAlertingPolicy.DistanceMeters(parkLat.Value, parkLng.Value, p.Lat, p.Lng))
                .OrderBy(d => d)
                .ToList();
            var p90 = distances[(int)Math.Min(distances.Count - 1, Math.Floor(distances.Count * 0.9))];
            parkRadius = Math.Clamp((int)Math.Ceiling(p90 + 100), 150, 1000);
        }

        return new VehicleBehaviorBaselineDto(
            Id: 0,
            TenantId: tenantId,
            VehicleId: vehicleId,
            VehicleName: vehicleName,
            PlateNumber: plateNumber,
            SampleCount: ordered.Count,
            IsMature: ordered.Count >= MinimumSamplesForMaturity,
            HourlyActivityShare: hourlyShares,
            UsualParkLatitude: parkLat,
            UsualParkLongitude: parkLng,
            UsualParkRadiusMeters: parkRadius,
            AvgSpeedKmh: Math.Round(avgSpeed, 1),
            StdDevSpeedKmh: Math.Round(stdSpeed, 1),
            MaxObservedSpeedKmh: maxSpeed,
            AvgDailyDistanceKm: Math.Round(avgDailyDist, 1),
            StdDevDailyDistanceKm: Math.Round(stdDailyDist, 1),
            LastTrainedAt: trainedAtUtc);
    }

    public static BehaviorAnomalyEvaluation Evaluate(
        VehicleBehaviorBaselineDto baseline,
        double latitude,
        double longitude,
        decimal speedKmh,
        int localHour)
    {
        if (!baseline.IsMature || baseline.SampleCount < MinimumSamplesForMaturity)
        {
            return new BehaviorAnomalyEvaluation(
                baseline.VehicleId, false, "learning", 0,
                $"Learning baseline ({baseline.SampleCount}/{MinimumSamplesForMaturity} samples).");
        }

        var hour = Math.Clamp(localHour, 0, 23);
        var spd = (double)speedKmh;

        // 1. Speed spike z-score anomaly (moving significantly faster than vehicle's normal envelope)
        if (spd >= 95.0 && baseline.AvgSpeedKmh > 0)
        {
            var effectiveStd = Math.Max(baseline.StdDevSpeedKmh, 10.0);
            var zScore = (spd - baseline.AvgSpeedKmh) / effectiveStd;
            if (zScore >= 3.0 || (baseline.MaxObservedSpeedKmh > 40 && spd > baseline.MaxObservedSpeedKmh * 1.25))
            {
                var score = Math.Clamp((int)Math.Round(55 + Math.Min(30, (zScore - 2.5) * 12)), 55, 85);
                return new BehaviorAnomalyEvaluation(
                    baseline.VehicleId,
                    true,
                    "behavior_speed_spike",
                    score,
                    $"Speed {spd:F0} km/h deviates strongly from learned baseline (avg {baseline.AvgSpeedKmh:F0} ± {effectiveStd:F0} km/h, z={zScore:F1}).");
            }
        }

        // 2. Unusual driving hour (moving >= 10 km/h in an hour with < 1% historical activity)
        if (spd >= 10.0 && baseline.HourlyActivityShare.Length == 24)
        {
            var hourShare = baseline.HourlyActivityShare[hour];
            var activeHours = baseline.HourlyActivityShare.Count(h => h >= 0.02);
            if (activeHours >= 3 && hourShare < 0.01)
            {
                return new BehaviorAnomalyEvaluation(
                    baseline.VehicleId,
                    true,
                    "behavior_unusual_hour",
                    50,
                    $"Vehicle moving at {spd:F0} km/h at {hour:00}:00 local time (<1% of historical driving occurs in this hour).");
            }
        }

        // 3. Unusual overnight parking location (23:00–05:00 stationary far from learned usual parking cluster)
        var isLateNight = hour >= 23 || hour < 5;
        if (isLateNight && spd <= ParkedSpeedThresholdKmh
            && baseline.UsualParkLatitude.HasValue && baseline.UsualParkLongitude.HasValue)
        {
            var distMeters = GuardianAlertingPolicy.DistanceMeters(
                baseline.UsualParkLatitude.Value, baseline.UsualParkLongitude.Value, latitude, longitude);
            var thresholdMeters = Math.Max(baseline.UsualParkRadiusMeters * 2, 1000);
            if (distMeters > thresholdMeters)
            {
                return new BehaviorAnomalyEvaluation(
                    baseline.VehicleId,
                    true,
                    "behavior_unusual_parking",
                    45,
                    $"Overnight stop {distMeters / 1000.0:F1} km away from learned usual parking area.");
            }
        }

        return new BehaviorAnomalyEvaluation(
            baseline.VehicleId, false, "normal", 0, "Within learned behavioral baseline.");
    }

    private static (double Mean, double StdDev) MeanAndStdDev(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return (0, 0);
        var mean = values.Average();
        if (values.Count == 1) return (mean, 0);
        var variance = values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1);
        return (mean, Math.Sqrt(Math.Max(0, variance)));
    }
}
