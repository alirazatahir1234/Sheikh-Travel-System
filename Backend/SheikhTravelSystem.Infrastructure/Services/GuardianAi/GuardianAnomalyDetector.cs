using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianAnomalyDetector : IGuardianAnomalyDetector
{
    private const double EarthRadiusKm = 6371.0;

    public GpsAnomalyAssessmentResult EvaluateTelemetry(GpsAnomalyCheckRequest request)
    {
        var elapsedSeconds = (request.CurrentTimestampUtc - request.PreviousTimestampUtc).TotalSeconds;
        var distanceKm = HaversineKm(
            request.PreviousLatitude, request.PreviousLongitude,
            request.CurrentLatitude, request.CurrentLongitude);

        if (!request.IsGpsValid && elapsedSeconds >= 600)
        {
            return new GpsAnomalyAssessmentResult(
                request.VehicleId,
                IsAnomaly: true,
                AnomalyType: "ProlongedSignalLoss",
                DistanceKm: Math.Round(distanceKm, 2),
                ImpliedSpeedKmh: 0,
                RiskScore: 55,
                Summary: $"GPS signal remained invalid for {Math.Round(elapsedSeconds / 60.0, 1)} minutes.");
        }

        if (elapsedSeconds <= 0)
        {
            return new GpsAnomalyAssessmentResult(
                request.VehicleId, false, "Normal", Math.Round(distanceKm, 2), 0, 0, "No anomaly.");
        }

        var impliedSpeedKmh = distanceKm / (elapsedSeconds / 3600.0);

        if (distanceKm >= 50.0 && elapsedSeconds <= 300.0)
        {
            return new GpsAnomalyAssessmentResult(
                request.VehicleId,
                IsAnomaly: true,
                AnomalyType: "TeleportJump",
                DistanceKm: Math.Round(distanceKm, 2),
                ImpliedSpeedKmh: Math.Round(impliedSpeedKmh, 1),
                RiskScore: 85,
                Summary: $"Suspicious location jump of {distanceKm:F1} km in {elapsedSeconds:F0}s (possible spoofing).");
        }

        if (impliedSpeedKmh > 220.0 && distanceKm > 2.0)
        {
            return new GpsAnomalyAssessmentResult(
                request.VehicleId,
                IsAnomaly: true,
                AnomalyType: "ImpossibleSpeed",
                DistanceKm: Math.Round(distanceKm, 2),
                ImpliedSpeedKmh: Math.Round(impliedSpeedKmh, 1),
                RiskScore: 75,
                Summary: $"Impossible implied travel speed of {impliedSpeedKmh:F1} km/h over {distanceKm:F1} km.");
        }

        return new GpsAnomalyAssessmentResult(
            request.VehicleId,
            IsAnomaly: false,
            AnomalyType: "Normal",
            DistanceKm: Math.Round(distanceKm, 2),
            ImpliedSpeedKmh: Math.Round(impliedSpeedKmh, 1),
            RiskScore: 0,
            Summary: "Telemetry within normal physical bounds.");
    }

    /// <summary>
    /// Distinguishes external power loss (tamper/disconnect) from cellular coverage loss
    /// when a tracker drops offline or reports degraded telemetry.
    /// </summary>
    public string ClassifyDisconnect(
        bool? externalPowerConnected,
        int? backupBatteryPercent,
        int? gsmSignal,
        bool hadRecentPowerCut)
    {
        if (hadRecentPowerCut || externalPowerConnected == false)
            return "PowerLoss";

        if (backupBatteryPercent is <= 15 && externalPowerConnected is null)
            return "PowerLoss";

        if (gsmSignal is <= 2)
            return "CellularLoss";

        return "Normal";
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2))
                * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusKm * c;
    }

    private static double ToRadians(double deg) => deg * (Math.PI / 180.0);
}
