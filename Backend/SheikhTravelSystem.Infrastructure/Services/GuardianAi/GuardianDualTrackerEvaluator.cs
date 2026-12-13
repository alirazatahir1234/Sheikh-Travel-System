namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

/// <summary>
/// Pure anti-jamming and dual-tracker failover correlation engine.
/// Detects suspected GPS/GSM jamming when the primary tracker drops silent while a concealed
/// backup tracker remains active (especially while moving), and detects silent backup batteries.
/// </summary>
public static class GuardianDualTrackerEvaluator
{
    public const string StateStandby = "Standby";
    public const string StateFailoverActive = "FailoverActive";
    public const string StateJammingSuspected = "JammingSuspected";
    public const string StateBackupOffline = "BackupOffline";

    public sealed record DualTrackerEvaluation(
        string NextState,
        bool StateChanged,
        bool JammingSuspected,
        bool FailoverTriggered,
        string EventType,
        string Summary);

    public static DualTrackerEvaluation Evaluate(
        string currentState,
        DateTime? primaryLastSeenUtc,
        DateTime? backupLastHeartbeatUtc,
        decimal backupSpeedKmh,
        double? previousBackupLat,
        double? previousBackupLng,
        double? currentBackupLat,
        double? currentBackupLng,
        int failoverThresholdMinutes,
        DateTime nowUtc)
    {
        var threshold = TimeSpan.FromMinutes(Math.Clamp(failoverThresholdMinutes, 1, 60));
        var primaryFresh = primaryLastSeenUtc.HasValue && (nowUtc - primaryLastSeenUtc.Value) <= threshold;
        var backupFresh = backupLastHeartbeatUtc.HasValue && (nowUtc - backupLastHeartbeatUtc.Value) <= threshold;
        var backupStaleLong = backupLastHeartbeatUtc.HasValue && (nowUtc - backupLastHeartbeatUtc.Value) >= TimeSpan.FromHours(24);

        if (primaryFresh)
        {
            if (string.Equals(currentState, StateFailoverActive, StringComparison.OrdinalIgnoreCase)
                || string.Equals(currentState, StateJammingSuspected, StringComparison.OrdinalIgnoreCase))
            {
                return new DualTrackerEvaluation(
                    StateStandby, true, false, false, "PrimaryRestored",
                    "Primary tracker communication restored; backup tracker returned to standby.");
            }

            if (backupStaleLong)
            {
                var changed = !string.Equals(currentState, StateBackupOffline, StringComparison.OrdinalIgnoreCase);
                return new DualTrackerEvaluation(
                    StateBackupOffline, changed, false, false, "BackupOffline",
                    "Concealed backup tracker has not checked in for over 24 hours (check battery/SIM).");
            }

            var toStandby = !string.Equals(currentState, StateStandby, StringComparison.OrdinalIgnoreCase);
            return new DualTrackerEvaluation(
                StateStandby, toStandby, false, false, "Standby",
                "Primary and backup trackers healthy.");
        }

        // Primary is silent beyond threshold while backup is actively reporting
        if (backupFresh)
        {
            var movedMeters = previousBackupLat.HasValue && previousBackupLng.HasValue
                              && currentBackupLat.HasValue && currentBackupLng.HasValue
                ? GuardianAlertingPolicy.DistanceMeters(
                    previousBackupLat.Value, previousBackupLng.Value,
                    currentBackupLat.Value, currentBackupLng.Value)
                : 0.0;

            var backupMoving = backupSpeedKmh >= 5m || movedMeters >= 100.0;
            if (backupMoving)
            {
                var changed = !string.Equals(currentState, StateJammingSuspected, StringComparison.OrdinalIgnoreCase);
                return new DualTrackerEvaluation(
                    StateJammingSuspected, changed, true, true, "JammingSuspected",
                    $"Primary tracker silent >{threshold.TotalMinutes:F0}m while concealed backup tracker is moving ({backupSpeedKmh:F0} km/h). Suspected GPS/GSM jammer or primary tamper.");
            }

            var failoverChanged = !string.Equals(currentState, StateFailoverActive, StringComparison.OrdinalIgnoreCase);
            return new DualTrackerEvaluation(
                StateFailoverActive, failoverChanged, false, true, "FailoverActivated",
                $"Primary tracker silent >{threshold.TotalMinutes:F0}m; concealed backup tracker active on failover.");
        }

        return new DualTrackerEvaluation(
            currentState, false, false, false, "Unchanged",
            "Both primary and backup trackers are currently silent.");
    }
}
