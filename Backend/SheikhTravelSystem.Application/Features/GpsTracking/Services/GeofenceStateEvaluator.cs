namespace SheikhTravelSystem.Application.Features.GpsTracking.Services;

/// <summary>Persisted per-vehicle per-zone state (<c>VehicleGeofenceState</c>).</summary>
public sealed record GeofenceZoneState(
    bool IsInside,
    DateTime SinceUtc,
    bool? PendingInside = null,
    int PendingCount = 0,
    DateTime? PendingSinceUtc = null,
    DateTime? LastEvaluatedUtc = null);

public enum GeofenceTransition
{
    None,
    Enter,
    Exit
}

/// <param name="IsStale">The fix is not newer than the last one evaluated for this zone; nothing should be recorded.</param>
public sealed record GeofenceEvaluation(
    GeofenceZoneState State, GeofenceTransition Transition, bool StateChanged, bool IsStale = false);

/// <summary>
/// Inside/outside state machine for one vehicle + zone, independent of which alert rules are on.
/// Jitter protection: a hysteresis band around the boundary (never wider than a quarter of the zone), plus a
/// second confirming sample only for devices that report faster than <see cref="SparseFixSeconds"/>.
/// Trackers that report once a minute or slower commit on the first fix beyond the band, so a vehicle that
/// passes through a zone with a single fix inside still produces Enter and Exit (as Traccar and other
/// platforms do). Fixes older than the last evaluated one are ignored.
/// </summary>
public static class GeofenceStateEvaluator
{
    /// <summary>Points closer than this to the boundary never flip the committed state.</summary>
    public const double HysteresisMeters = 25;

    /// <summary>Consecutive samples on the other side required before committing a crossing.</summary>
    public const int ConfirmSamples = 2;

    /// <summary>
    /// When the previous fix for this zone is at least this old, one fix beyond the band is enough: waiting for a
    /// second one would lose short visits by trackers that report every minute or less often.
    /// </summary>
    public const int SparseFixSeconds = 30;

    /// <summary>The band is never wider than this share of the zone's radius (or half-width), so small zones work.</summary>
    public const double MaxBufferShareOfZone = 0.25;

    /// <summary>Same vehicle + zone + direction alert is suppressed within this window.</summary>
    public const int AlertDedupMinutes = 2;

    /// <param name="hysteresisMeters">The zone's GPS tolerance buffer; defaults to <see cref="HysteresisMeters"/>.</param>
    public static GeofenceEvaluation Evaluate(
        GeofenceZoneState? previous,
        bool rawInside,
        double boundaryDistanceMeters,
        DateTime nowUtc,
        double hysteresisMeters = HysteresisMeters)
    {
        // First observation seeds state silently — no alert storm when zones/assignments are added.
        if (previous is null)
            return new GeofenceEvaluation(
                new GeofenceZoneState(rawInside, nowUtc, LastEvaluatedUtc: nowUtc), GeofenceTransition.None, true);

        // A late or repeated fix (phone backlog, the same Traccar fix polled again) must not move the state.
        if (previous.LastEvaluatedUtc is { } lastEvaluated && nowUtc <= lastEvaluated)
            return new GeofenceEvaluation(previous, GeofenceTransition.None, false, IsStale: true);

        var sparse = previous.LastEvaluatedUtc is not { } last
                     || (nowUtc - last).TotalSeconds >= SparseFixSeconds;
        previous = previous with { LastEvaluatedUtc = nowUtc };

        var observed = rawInside;
        if (observed != previous.IsInside && boundaryDistanceMeters < Math.Max(0, hysteresisMeters))
            observed = previous.IsInside;

        if (observed == previous.IsInside)
        {
            if (previous.PendingInside is null)
                return new GeofenceEvaluation(previous, GeofenceTransition.None, false);

            return new GeofenceEvaluation(
                previous with { PendingInside = null, PendingCount = 0, PendingSinceUtc = null },
                GeofenceTransition.None,
                true);
        }

        var continuing = previous.PendingInside == observed;
        var count = continuing ? previous.PendingCount + 1 : 1;
        var pendingSince = continuing ? previous.PendingSinceUtc ?? nowUtc : nowUtc;

        if (count < ConfirmSamples && !sparse)
        {
            return new GeofenceEvaluation(
                previous with { PendingInside = observed, PendingCount = count, PendingSinceUtc = pendingSince },
                GeofenceTransition.None,
                true);
        }

        return new GeofenceEvaluation(
            new GeofenceZoneState(observed, pendingSince, LastEvaluatedUtc: nowUtc),
            observed ? GeofenceTransition.Enter : GeofenceTransition.Exit,
            true);
    }

    /// <summary>
    /// The zone's GPS tolerance band, capped at a quarter of a circle's radius or of a corridor's half-width, so a
    /// 20 m circle or a 30 m corridor can still be entered. Polygons keep the configured band.
    /// </summary>
    public static double EffectiveBufferMeters(
        double bufferMeters, string? areaType, double radiusMeters, double corridorWidthMeters)
    {
        var buffer = Math.Max(0, bufferMeters);
        var kind = (areaType ?? string.Empty).Trim().ToLowerInvariant();
        if (kind == "circle" && radiusMeters > 0)
            return Math.Min(buffer, radiusMeters * MaxBufferShareOfZone);
        if (kind == "corridor" && corridorWidthMeters > 0)
            return Math.Min(buffer, corridorWidthMeters / 2 * MaxBufferShareOfZone);
        return buffer;
    }

    /// <summary>Alert only when a rule for that direction exists.</summary>
    public static bool ShouldAlert(GeofenceTransition transition, bool alertOnEnter, bool alertOnExit)
        => transition switch
        {
            GeofenceTransition.Enter => alertOnEnter,
            GeofenceTransition.Exit => alertOnExit,
            _ => false
        };

    public static bool IsWithinDedupWindow(DateTime? lastSameAlertUtc, DateTime nowUtc)
        => lastSameAlertUtc.HasValue
           && nowUtc - lastSameAlertUtc.Value < TimeSpan.FromMinutes(AlertDedupMinutes);

    public static string EventType(GeofenceTransition transition)
        => transition == GeofenceTransition.Enter ? "geofence_enter" : "geofence_exit";
}
