using System.Globalization;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;

namespace SheikhTravelSystem.Application.Features.GpsTracking.Services;

/// <summary>A company geofence, as the report needs it to name a place.</summary>
public sealed record ReportGeofence(
    string Name,
    string AreaType,
    double CenterLat,
    double CenterLng,
    double RadiusMeters,
    string? GeoJson);

/// <summary>
/// Works out the Vehicle Activity Report from the fixes of a period and the History timeline cut
/// from the same fixes. Distance, trip count, max speed and the per-day figures are the timeline's
/// own, so the report and the History workspace agree for the same period.
///
/// Rules:
/// <list type="bullet">
/// <item>Driving time is the time inside trips with the ignition ON and the vehicle moving, from one
/// fix to the next, each step counted for at most <see cref="MaxDrivingStepMinutes"/>. It can be lower
/// than the History trip time where the ignition reads OFF or is not reported.</item>
/// <item>A standstill of <see cref="MinStopMinutes"/> or more is listed as a stop and counted as parked.</item>
/// <item>A silence of <see cref="DataGapHours"/> or more is a data gap. Before the first fix and after
/// the last one, the vehicle's whereabouts are unknown, so that time is neither a stop nor parked.
/// A silence between two fixes stays with the standstill it falls in: the vehicle is found where it
/// was left.</item>
/// <item>A trip shorter than <see cref="MinListedTripKm"/> is not listed, but the day totals count it.</item>
/// <item>Overspeed is looked for inside trips. Consecutive fixes above the limit, no more than
/// <see cref="OverspeedRunBreakMinutes"/> apart, are one event, reported at its fastest fix.</item>
/// <item>Per-day averages divide by the local days from the first to the last day with data.</item>
/// <item>A place is named by its geofence first, then its street address, then its coordinates.</item>
/// </list>
/// No SQL and no clock: the caller passes the company's geofences, the speed limit and "now".
/// </summary>
public static class VehicleActivityReportBuilder
{
    public const int MinStopMinutes = 10;
    public const decimal MinListedTripKm = 0.5m;
    public const int DataGapHours = 12;

    /// <summary>A step between two fixes inside a trip counts as driving for at most this long.</summary>
    public const int MaxDrivingStepMinutes = 5;

    /// <summary>Used when neither the vehicle nor its company has a speed rule.</summary>
    public const decimal DefaultSpeedLimitKmh = 80m;

    /// <summary>This far over the limit, or further, is a high overspeed.</summary>
    public const decimal HighOverspeedKmh = 10m;
    public const int OverspeedRunBreakMinutes = 5;

    /// <summary>A shorter stretch with the engine on at a stop is not worth a note.</summary>
    public const int MinIdlingMinutes = 5;
    public const int MaxOtherEvents = 10;
    public const int MaxPositionLogRows = 2000;
    public const int RouteOverviewPoints = 1500;

    /// <summary>The period ends "now" when it ends within this many minutes of the clock.</summary>
    private const int OngoingToleranceMinutes = 5;
    private const int MaxConsecutiveJumps = 3;
    private const string DateFormat = "yyyy-MM-dd";

    public sealed record Input(
        /// <summary>Every fix of the period, before the route is thinned for drawing.</summary>
        IReadOnlyList<TripReplayPositionDto> Fixes,
        /// <summary>The History timeline built from the same fixes and the same period.</summary>
        HistoryTimelineDto Timeline,
        IReadOnlyList<TripEventDto> Events,
        IReadOnlyList<ReportGeofence> Geofences,
        ReportVehicleDto Vehicle,
        /// <summary>The speed rule that applies to the vehicle; null when there is none.</summary>
        decimal? SpeedLimitKmh,
        DateTime FromUtc,
        /// <summary>End of the period, already clamped to now.</summary>
        DateTime ToUtc,
        DateTime NowUtc,
        TimeZoneInfo TimeZone,
        string TimeZoneId,
        bool IncludePositionLog);

    public static VehicleActivityReportDto Build(Input input)
    {
        var from = GpsUtcDateTime.AsUtc(input.FromUtc);
        var to = GpsUtcDateTime.AsUtc(input.ToUtc);
        var now = GpsUtcDateTime.AsUtc(input.NowUtc);
        var zone = input.TimeZone;

        var fixes = Normalize(input.Fixes, from, to);
        var segments = input.Timeline.Segments;
        var totals = input.Timeline.Totals;
        var trips = segments.Where(s => s.Kind == HistorySegmentKinds.Trip).ToList();

        var hasRule = input.SpeedLimitKmh is > 0m;
        var limit = hasRule ? input.SpeedLimitKmh!.Value : DefaultSpeedLimitKmh;

        var places = new PlaceNamer(input.Geofences, segments);
        var gaps = FindGaps(fixes, from, to);

        // Where the vehicle's whereabouts are known: between the first and the last fix, and out to
        // the edges of the period unless the edge is a data gap.
        var knownFrom = fixes.Count > 0 && gaps.Count > 0 && gaps[0].Start == from ? gaps[0].End : from;
        var knownTo = fixes.Count > 0 && gaps.Count > 0 && gaps[^1].End == to ? gaps[^1].Start : to;

        var stops = BuildStops(segments, fixes, places, knownFrom, knownTo, to, now, zone);
        var (listedTrips, notListedByDate) = BuildTrips(trips, places);
        var inTrip = MarkInTrip(fixes, trips);
        var overspeeds = BuildOverspeeds(fixes, inTrip, limit, places);
        var days = BuildDays(input.Timeline.Days, fixes, zone);
        var dataDays = Math.Max(1, days.Count);

        var busiest = days.Count > 0 && days.Max(d => d.DistanceKm) > 0m
            ? days.OrderByDescending(d => d.DistanceKm).First()
            : null;
        var quietest = busiest is null ? null : days.OrderBy(d => d.DistanceKm).First();

        var odometerFixes = fixes.Where(f => f.TotalDistanceKm.HasValue).ToList();
        var (otherEvents, otherNotShown) = BuildOtherEvents(gaps, input.Events, from, to);

        var summary = new ReportSummaryDto(
            totals.DistanceKm,
            Math.Round(totals.DistanceKm / dataDays, 1, MidpointRounding.AwayFromZero),
            IgnitionOnDrivingMinutes(fixes, trips),
            stops.Sum(s => s.DurationMinutes),
            totals.TripCount,
            Math.Round((decimal)totals.TripCount / dataDays, 1, MidpointRounding.AwayFromZero),
            totals.MaxSpeedKmh,
            FastestFixInTrips(fixes, inTrip)?.Timestamp,
            overspeeds.Count,
            limit,
            !hasRule,
            odometerFixes.Count > 0 ? RoundKm(odometerFixes[0].TotalDistanceKm!.Value) : null,
            odometerFixes.Count > 0 ? RoundKm(odometerFixes[^1].TotalDistanceKm!.Value) : null,
            fixes.Count > 0 ? fixes[0].Timestamp : null,
            fixes.Count > 0 ? fixes[^1].Timestamp : null,
            fixes.Count,
            dataDays,
            busiest?.Date,
            quietest?.Date,
            MinStopMinutes,
            MinListedTripKm,
            DataGapHours,
            HistoryReplayMapper.MovingSpeedThresholdKmh);

        var tripDays = input.Timeline.Days
            .Where(d => d.TripCount > 0)
            .Select(d => new ReportTripDayDto(
                d.Date,
                d.TripCount,
                notListedByDate.GetValueOrDefault(d.Date),
                d.DrivingMinutes,
                d.DistanceKm))
            .ToList();

        return new VehicleActivityReportDto(
            from,
            to,
            input.TimeZoneId,
            now,
            input.Vehicle,
            summary,
            days,
            BuildDataQuality(fixes, from, to, zone),
            BuildRoute(fixes),
            listedTrips,
            tripDays,
            stops,
            overspeeds,
            otherEvents,
            otherNotShown,
            input.IncludePositionLog ? BuildPositionLog(fixes, places, zone) : null);
    }

    // ---- fixes ----------------------------------------------------------------------------

    /// <summary>Fixes inside the period, in time order, one per instant, without null-island rows.</summary>
    private static List<TripReplayPositionDto> Normalize(
        IReadOnlyList<TripReplayPositionDto> points,
        DateTime from,
        DateTime to)
    {
        var ordered = points
            .Select(p => p.Timestamp.Kind == DateTimeKind.Utc ? p : p with { Timestamp = GpsUtcDateTime.AsUtc(p.Timestamp) })
            .Where(p => p.Timestamp >= from && p.Timestamp <= to)
            .Where(p => Math.Abs(p.Latitude) > 1e-6 || Math.Abs(p.Longitude) > 1e-6)
            .OrderBy(p => p.Timestamp);

        var result = new List<TripReplayPositionDto>(points.Count);
        foreach (var p in ordered)
        {
            if (result.Count == 0 || p.Timestamp > result[^1].Timestamp)
                result.Add(p);
        }

        return result;
    }

    private static bool IsMoving(TripReplayPositionDto fix) =>
        fix.SpeedKmh >= HistoryReplayMapper.MovingSpeedThresholdKmh;

    private static double Meters(double lat1, double lng1, double lat2, double lng2) =>
        TripAnalyticsMapper.HaversineKm(lat1, lng1, lat2, lng2) * 1000;

    // ---- data gaps ------------------------------------------------------------------------

    private sealed record Gap(DateTime Start, DateTime End);

    private static List<Gap> FindGaps(List<TripReplayPositionDto> fixes, DateTime from, DateTime to)
    {
        var gaps = new List<Gap>();
        var limit = TimeSpan.FromHours(DataGapHours);

        if (fixes.Count == 0)
        {
            if (to - from >= limit) gaps.Add(new Gap(from, to));
            return gaps;
        }

        if (fixes[0].Timestamp - from >= limit)
            gaps.Add(new Gap(from, fixes[0].Timestamp));

        for (var i = 1; i < fixes.Count; i++)
        {
            if (fixes[i].Timestamp - fixes[i - 1].Timestamp >= limit)
                gaps.Add(new Gap(fixes[i - 1].Timestamp, fixes[i].Timestamp));
        }

        if (to - fixes[^1].Timestamp >= limit)
            gaps.Add(new Gap(fixes[^1].Timestamp, to));

        return gaps;
    }

    // ---- places ---------------------------------------------------------------------------

    /// <summary>Names a point: the geofence it is in, and the address the timeline has for it or for a place beside it.</summary>
    private sealed class PlaceNamer
    {
        private readonly IReadOnlyList<ReportGeofence> _geofences;
        private readonly List<(double Latitude, double Longitude, string Address)> _named = [];

        public PlaceNamer(IReadOnlyList<ReportGeofence> geofences, IReadOnlyList<HistoryTimelineSegmentDto> segments)
        {
            _geofences = geofences;
            foreach (var s in segments)
            {
                Remember(s.StartLatitude, s.StartLongitude, s.StartAddress);
                Remember(s.EndLatitude, s.EndLongitude, s.EndAddress);
            }
        }

        private void Remember(double latitude, double longitude, string? address)
        {
            if (!string.IsNullOrWhiteSpace(address))
                _named.Add((latitude, longitude, address.Trim()));
        }

        public string? AddressAt(double latitude, double longitude, string? own)
        {
            if (!string.IsNullOrWhiteSpace(own)) return own.Trim();

            foreach (var place in _named)
            {
                if (Meters(latitude, longitude, place.Latitude, place.Longitude) <= HistoryTimelineBuilder.StopRadiusMeters)
                    return place.Address;
            }

            return null;
        }

        private string? GeofenceAt(double latitude, double longitude)
        {
            foreach (var g in _geofences)
            {
                if (GpsGeoHelper.IsInsideGeofence(
                        latitude, longitude, g.AreaType, g.CenterLat, g.CenterLng, g.RadiusMeters, g.GeoJson))
                    return g.Name;
            }

            return null;
        }

        public ReportPlaceDto At(double latitude, double longitude, string? own) =>
            new(latitude, longitude, GeofenceAt(latitude, longitude), AddressAt(latitude, longitude, own));
    }

    // ---- stops ----------------------------------------------------------------------------

    private static List<ReportStopDto> BuildStops(
        IReadOnlyList<HistoryTimelineSegmentDto> segments,
        List<TripReplayPositionDto> fixes,
        PlaceNamer places,
        DateTime knownFrom,
        DateTime knownTo,
        DateTime to,
        DateTime now,
        TimeZoneInfo zone)
    {
        var stops = new List<ReportStopDto>();
        var endsNow = (now - to).TotalMinutes <= OngoingToleranceMinutes;

        for (var i = 0; i < segments.Count; i++)
        {
            var s = segments[i];
            // Trips are not stops, and neither is a period the tracker sent nothing (its own gap logic covers it).
            if (!HistoryTimelineBuilder.IsStandstill(s)) continue;

            var arrived = s.StartTime < knownFrom ? knownFrom : s.StartTime;
            var left = s.EndTime > knownTo ? knownTo : s.EndTime;
            if (left <= arrived) continue;

            var minutes = RoundMinutes(left - arrived);
            if (minutes < MinStopMinutes) continue;

            var ongoing = endsNow && i == segments.Count - 1 && left >= to.AddMinutes(-1);

            stops.Add(new ReportStopDto(
                places.At(s.StartLatitude, s.StartLongitude, s.StartAddress),
                arrived,
                left,
                minutes,
                LocalDate(arrived, zone) != LocalDate(left, zone),
                ongoing,
                LongestIdling(fixes, arrived, left)));
        }

        return stops;
    }

    /// <summary>The longest run of standing fixes with the engine on, from its first to its last fix.</summary>
    private static ReportIdlingDto? LongestIdling(List<TripReplayPositionDto> fixes, DateTime from, DateTime to)
    {
        DateTime? bestStart = null;
        DateTime bestEnd = default;
        DateTime? runStart = null;
        DateTime runEnd = default;

        void Close()
        {
            if (runStart is { } start && (bestStart is null || runEnd - start > bestEnd - bestStart.Value))
            {
                bestStart = start;
                bestEnd = runEnd;
            }

            runStart = null;
        }

        for (var i = FirstIndexAtOrAfter(fixes, from); i < fixes.Count && fixes[i].Timestamp <= to; i++)
        {
            var f = fixes[i];
            if (f.Ignition == true && !IsMoving(f))
            {
                runStart ??= f.Timestamp;
                runEnd = f.Timestamp;
            }
            else
            {
                Close();
            }
        }

        Close();

        if (bestStart is null) return null;
        var minutes = RoundMinutes(bestEnd - bestStart.Value);
        return minutes >= MinIdlingMinutes ? new ReportIdlingDto(minutes, bestStart.Value, bestEnd) : null;
    }

    private static int FirstIndexAtOrAfter(List<TripReplayPositionDto> fixes, DateTime time)
    {
        var low = 0;
        var high = fixes.Count;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (fixes[mid].Timestamp < time) low = mid + 1;
            else high = mid;
        }

        return low;
    }

    // ---- trips ----------------------------------------------------------------------------

    private static (List<ReportTripDto> Listed, Dictionary<string, int> NotListedByDate) BuildTrips(
        List<HistoryTimelineSegmentDto> trips,
        PlaceNamer places)
    {
        var listed = new List<ReportTripDto>(trips.Count);
        var notListed = new Dictionary<string, int>();

        foreach (var t in trips)
        {
            var km = t.DistanceKm ?? 0m;
            if (km < MinListedTripKm)
            {
                notListed[t.Date] = notListed.GetValueOrDefault(t.Date) + 1;
                continue;
            }

            var max = t.MaxSpeedKmh ?? 0m;
            var average = t.DurationMinutes > 0
                ? Math.Round(km / (t.DurationMinutes / 60m), 1, MidpointRounding.AwayFromZero)
                : 0m;
            if (max > 0m && average > max) average = max;

            listed.Add(new ReportTripDto(
                listed.Count + 1,
                t.Date,
                t.StartTime,
                t.EndTime,
                t.DurationMinutes,
                km,
                max,
                average,
                places.At(t.StartLatitude, t.StartLongitude, t.StartAddress),
                places.At(t.EndLatitude, t.EndLongitude, t.EndAddress)));
        }

        return (listed, notListed);
    }

    /// <summary>For each fix, whether it falls inside a trip of the timeline.</summary>
    private static bool[] MarkInTrip(List<TripReplayPositionDto> fixes, List<HistoryTimelineSegmentDto> trips)
    {
        var flags = new bool[fixes.Count];
        var t = 0;
        for (var i = 0; i < fixes.Count; i++)
        {
            while (t < trips.Count && trips[t].EndTime < fixes[i].Timestamp) t++;
            flags[i] = t < trips.Count && fixes[i].Timestamp >= trips[t].StartTime;
        }

        return flags;
    }

    /// <summary>
    /// Time inside trips with the ignition ON and the vehicle moving: from each such fix to the next
    /// fix of the same trip, at most <see cref="MaxDrivingStepMinutes"/> a step.
    /// </summary>
    private static int IgnitionOnDrivingMinutes(List<TripReplayPositionDto> fixes, List<HistoryTimelineSegmentDto> trips)
    {
        var seconds = 0d;
        var i = 0;
        foreach (var trip in trips)
        {
            while (i < fixes.Count && fixes[i].Timestamp < trip.StartTime) i++;
            for (; i + 1 < fixes.Count && fixes[i + 1].Timestamp <= trip.EndTime; i++)
            {
                if (fixes[i].Ignition == true && IsMoving(fixes[i]))
                    seconds += Math.Min((fixes[i + 1].Timestamp - fixes[i].Timestamp).TotalSeconds, MaxDrivingStepMinutes * 60d);
            }
        }

        return (int)Math.Round(seconds / 60d, MidpointRounding.AwayFromZero);
    }

    private static TripReplayPositionDto? FastestFixInTrips(List<TripReplayPositionDto> fixes, bool[] inTrip)
    {
        TripReplayPositionDto? fastest = null;
        for (var i = 0; i < fixes.Count; i++)
        {
            if (inTrip[i] && fixes[i].SpeedKmh > 0m && (fastest is null || fixes[i].SpeedKmh > fastest.SpeedKmh))
                fastest = fixes[i];
        }

        return fastest;
    }

    // ---- overspeed --------------------------------------------------------------------------

    private static List<ReportOverspeedDto> BuildOverspeeds(
        List<TripReplayPositionDto> fixes,
        bool[] inTrip,
        decimal limit,
        PlaceNamer places)
    {
        var events = new List<ReportOverspeedDto>();
        TripReplayPositionDto? peak = null;
        DateTime lastOver = default;

        void Close()
        {
            if (peak is null) return;

            var speed = WholeKmh(peak.SpeedKmh);
            var over = Math.Max(1m, Math.Round(speed - limit, 0, MidpointRounding.AwayFromZero));
            events.Add(new ReportOverspeedDto(
                peak.Timestamp,
                speed,
                over,
                over >= HighOverspeedKmh ? ReportOverspeedLevels.High : ReportOverspeedLevels.Low,
                places.At(peak.Latitude, peak.Longitude, peak.Address)));
            peak = null;
        }

        for (var i = 0; i < fixes.Count; i++)
        {
            var f = fixes[i];

            // Compared as the whole number the report prints, so "80 km/h, limit 80" never shows as over.
            if (!inTrip[i] || WholeKmh(f.SpeedKmh) <= limit)
            {
                Close();
                continue;
            }

            if (peak is not null && (f.Timestamp - lastOver).TotalMinutes > OverspeedRunBreakMinutes)
                Close();

            if (peak is null || f.SpeedKmh > peak.SpeedKmh) peak = f;
            lastOver = f.Timestamp;
        }

        Close();
        return events;
    }

    private static decimal WholeKmh(decimal speed) => Math.Round(speed, 0, MidpointRounding.AwayFromZero);

    // ---- days -----------------------------------------------------------------------------

    /// <summary>The timeline's days from the first to the last local day with a fix.</summary>
    private static List<ReportDayDto> BuildDays(
        IReadOnlyList<HistoryTimelineDayDto> timelineDays,
        List<TripReplayPositionDto> fixes,
        TimeZoneInfo zone)
    {
        IEnumerable<HistoryTimelineDayDto> days = timelineDays;
        if (fixes.Count > 0)
        {
            var first = LocalDate(fixes[0].Timestamp, zone);
            var last = LocalDate(fixes[^1].Timestamp, zone);
            days = days.Where(d =>
                string.CompareOrdinal(d.Date, first) >= 0 && string.CompareOrdinal(d.Date, last) <= 0);
        }

        return days
            .Select(d => new ReportDayDto(d.Date, d.DistanceKm, d.DrivingMinutes, d.TripCount))
            .ToList();
    }

    // ---- data quality -----------------------------------------------------------------------

    private static ReportDataQualityDto BuildDataQuality(
        List<TripReplayPositionDto> fixes,
        DateTime from,
        DateTime to,
        TimeZoneInfo zone)
    {
        var withData = new HashSet<DateOnly>();
        foreach (var f in fixes)
            withData.Add(TenantTimeZoneHelper.UtcToLocalDate(f.Timestamp, zone));

        var ranges = new List<ReportDateRangeDto>();
        if (to > from)
        {
            var firstDay = TenantTimeZoneHelper.UtcToLocalDate(from, zone);
            var lastDay = TenantTimeZoneHelper.UtcToLocalDate(to.AddTicks(-1), zone);
            DateOnly? start = null;
            var previous = firstDay;

            for (var day = firstDay; day <= lastDay; day = day.AddDays(1))
            {
                if (!withData.Contains(day))
                {
                    start ??= day;
                    previous = day;
                    continue;
                }

                if (start is { } s)
                {
                    ranges.Add(new ReportDateRangeDto(Key(s), Key(previous)));
                    start = null;
                }
            }

            if (start is { } open)
                ranges.Add(new ReportDateRangeDto(Key(open), Key(previous)));
        }

        var noIgnition = fixes.Count(f => f.Ignition is null);
        var percent = fixes.Count > 0
            ? Math.Round(100m * noIgnition / fixes.Count, 1, MidpointRounding.AwayFromZero)
            : 0m;

        return new ReportDataQualityDto(
            ranges,
            fixes.Count,
            noIgnition,
            percent,
            fixes.Count(f => f.Ignition == false && IsMoving(f)));
    }

    // ---- route overview ---------------------------------------------------------------------

    /// <summary>
    /// The route for the overview map: without jumps no vehicle can make (one wild fix would
    /// stretch the map over half the country), thinned to <see cref="RouteOverviewPoints"/>.
    /// </summary>
    private static ReportRouteDto BuildRoute(List<TripReplayPositionDto> fixes)
    {
        var kept = new List<TripReplayPositionDto>(fixes.Count);
        var rejected = 0;
        foreach (var p in fixes)
        {
            if (kept.Count > 0)
            {
                var last = kept[^1];
                var hours = (p.Timestamp - last.Timestamp).TotalHours;
                var km = TripAnalyticsMapper.HaversineKm(last.Latitude, last.Longitude, p.Latitude, p.Longitude);
                if (hours > 0
                    && km * 1000 > HistoryTimelineBuilder.StopRadiusMeters
                    && km / hours > HistoryTimelineBuilder.MaxPlausibleSpeedKmh
                    && rejected < MaxConsecutiveJumps)
                {
                    rejected++;
                    continue;
                }
            }

            rejected = 0;
            kept.Add(p);
        }

        var points = TripAnalyticsMapper.DownsampleReplay(kept, RouteOverviewPoints)
            .Select(p => new ReportRoutePointDto(p.Latitude, p.Longitude))
            .ToList();

        return new ReportRouteDto(
            points,
            points.Count > 0 ? points[0] : null,
            points.Count > 0 ? points[^1] : null);
    }

    // ---- other events -----------------------------------------------------------------------

    private static (List<ReportOtherEventDto> Shown, int NotShown) BuildOtherEvents(
        List<Gap> gaps,
        IReadOnlyList<TripEventDto> events,
        DateTime from,
        DateTime to)
    {
        var all = gaps
            .Select(g => new ReportOtherEventDto(
                ReportOtherEventKinds.DataGap,
                g.Start,
                g.End,
                RoundMinutes(g.End - g.Start),
                "GPS data gap"))
            .ToList();

        // Overspeed has its own table; geofence crossings are not alarms.
        all.AddRange(events
            .Where(e => !e.Type.Contains("geofence", StringComparison.OrdinalIgnoreCase)
                        && !e.Type.Contains("overspeed", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(e.Label, "Overspeed", StringComparison.OrdinalIgnoreCase))
            .Select(e => (Event: e, Time: GpsUtcDateTime.AsUtc(e.Time)))
            .Where(x => x.Time >= from && x.Time <= to)
            .OrderBy(x => x.Time)
            .Select(x => new ReportOtherEventDto(
                ReportOtherEventKinds.Alarm,
                x.Time,
                null,
                null,
                string.IsNullOrWhiteSpace(x.Event.Label) ? x.Event.Type : x.Event.Label!.Trim())));

        var shown = all.Take(MaxOtherEvents).ToList();
        return (shown, all.Count - shown.Count);
    }

    // ---- position log -----------------------------------------------------------------------

    private sealed class LogRow
    {
        public required TripReplayPositionDto First { get; init; }
        public required string Status { get; init; }
        public required string Ignition { get; init; }
        public DateTime End { get; set; }
        public int Count { get; set; } = 1;
        public decimal DistanceSoFarKm { get; set; }
        public string? Address { get; set; }
    }

    /// <summary>
    /// One row per fix, except that consecutive standing fixes at one place with the same ignition
    /// reading become one row with a time range. Moving fixes are never merged.
    /// </summary>
    private static ReportPositionLogDto BuildPositionLog(
        List<TripReplayPositionDto> fixes,
        PlaceNamer places,
        TimeZoneInfo zone)
    {
        var rows = new List<ReportPositionRowDto>(Math.Min(fixes.Count, MaxPositionLogRows));
        var total = 0;
        LogRow? open = null;

        void Close()
        {
            if (open is null) return;

            total++;
            if (rows.Count < MaxPositionLogRows)
            {
                var first = open.First;
                var merged = open.Count > 1;
                var moving = open.Status == ReportPositionStatuses.Moving;
                rows.Add(new ReportPositionRowDto(
                    first.Timestamp,
                    merged ? open.End : null,
                    LocalDate(first.Timestamp, zone),
                    open.Status,
                    first.Latitude,
                    first.Longitude,
                    open.Address,
                    WholeKmh(first.SpeedKmh),
                    moving ? first.Heading : null,
                    open.Ignition,
                    open.DistanceSoFarKm,
                    open.Count,
                    merged && LocalDate(first.Timestamp, zone) != LocalDate(open.End, zone)));
            }

            open = null;
        }

        var hasOdometer = fixes.Any(f => f.TotalDistanceKm.HasValue);
        decimal? firstOdometer = null;
        var soFar = 0m;
        var travelledKm = 0.0;

        for (var i = 0; i < fixes.Count; i++)
        {
            var f = fixes[i];
            var moving = IsMoving(f);

            if (hasOdometer)
            {
                // The device's own distance counter; a fix without it keeps the last value.
                if (f.TotalDistanceKm is { } odometer)
                {
                    firstOdometer ??= odometer;
                    soFar = Math.Max(soFar, RoundKm(odometer - firstOdometer.Value));
                }
            }
            else if (i > 0 && (moving || IsMoving(fixes[i - 1])))
            {
                travelledKm += TripAnalyticsMapper.HaversineKm(
                    fixes[i - 1].Latitude, fixes[i - 1].Longitude, f.Latitude, f.Longitude);
                soFar = RoundKm((decimal)travelledKm);
            }

            var status = moving
                ? ReportPositionStatuses.Moving
                : f.Ignition == true ? ReportPositionStatuses.Idling : ReportPositionStatuses.Parked;
            var ignition = f.Ignition switch
            {
                true => ReportIgnitionStates.On,
                false => moving ? ReportIgnitionStates.OffMoving : ReportIgnitionStates.Off,
                null => ReportIgnitionStates.Unknown
            };

            var sameRow = open is not null
                && !moving
                && open.Status == status
                && open.Ignition == ignition
                && Meters(open.First.Latitude, open.First.Longitude, f.Latitude, f.Longitude)
                    <= HistoryTimelineBuilder.StopRadiusMeters;

            if (sameRow)
            {
                open!.End = f.Timestamp;
                open.Count++;
                open.DistanceSoFarKm = soFar;
                if (open.Address is null && total < MaxPositionLogRows)
                    open.Address = places.AddressAt(f.Latitude, f.Longitude, f.Address);
                continue;
            }

            Close();
            open = new LogRow
            {
                First = f,
                Status = status,
                Ignition = ignition,
                End = f.Timestamp,
                DistanceSoFarKm = soFar,
                // Rows past the cap are only counted, so they need no name.
                Address = total < MaxPositionLogRows ? places.AddressAt(f.Latitude, f.Longitude, f.Address) : null
            };
        }

        Close();
        return new ReportPositionLogDto(rows, total, total > rows.Count);
    }

    // ---- helpers ----------------------------------------------------------------------------

    private static int RoundMinutes(TimeSpan span) =>
        (int)Math.Round(span.TotalMinutes, MidpointRounding.AwayFromZero);

    private static decimal RoundKm(decimal km) =>
        Math.Round(km, 1, MidpointRounding.AwayFromZero);

    private static string Key(DateOnly day) => day.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static string LocalDate(DateTime utc, TimeZoneInfo zone) =>
        Key(TenantTimeZoneHelper.UtcToLocalDate(utc, zone));
}
