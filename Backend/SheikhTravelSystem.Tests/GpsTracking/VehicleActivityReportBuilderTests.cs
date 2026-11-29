using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// The Vehicle Activity Report is worked out from the fixes of a period and the History timeline
/// cut from the same fixes. These tests pin its own rules (stops, data gaps, overspeed, the
/// position log) and that its figures stay the timeline's.
/// </summary>
public class VehicleActivityReportBuilderTests
{
    private static readonly TimeZoneInfo Karachi = TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi");

    /// <summary>Fri 20 Nov 2026, 00:00 in Karachi (UTC+5).</summary>
    private static readonly DateTime T0 = new(2026, 11, 19, 19, 0, 0, DateTimeKind.Utc);

    /// <summary>One minute at 54 km/h further north: about 0.9 km.</summary>
    private const double Step = 0.0081;

    private const double Lng = 74.30;
    private const double Home = 31.50;

    private static readonly ReportVehicleDto Vehicle = new(7, "Hilux", "BWY 217", "Ali", "GT06", "0000", "North");

    private static TripReplayPositionDto P(
        DateTime t,
        double lat,
        decimal speed,
        bool? ignition = false,
        decimal? odometer = null) =>
        new(t, lat, Lng, speed, speed > 0m ? 0d : null, ignition, null, null, null, null, odometer);

    /// <summary>One fix a minute heading north, one per given speed.</summary>
    private static List<TripReplayPositionDto> DriveAt(
        DateTime start,
        double fromLat,
        bool? ignition,
        params decimal[] speeds)
    {
        var fixes = new List<TripReplayPositionDto>();
        for (var i = 0; i < speeds.Length; i++)
            fixes.Add(P(start.AddMinutes(i), fromLat + i * Step, speeds[i], ignition));
        return fixes;
    }

    /// <summary>Fixes one minute apart heading north at 54 km/h: <paramref name="minutes"/> + 1 fixes.</summary>
    private static List<TripReplayPositionDto> Drive(DateTime start, int minutes, double fromLat, bool? ignition = true) =>
        DriveAt(start, fromLat, ignition, Enumerable.Repeat(54m, minutes + 1).ToArray());

    /// <summary>Standing fixes every <paramref name="every"/> minutes from start to start + minutes.</summary>
    private static List<TripReplayPositionDto> Stand(
        DateTime start,
        int minutes,
        double lat,
        int every = 10,
        bool? ignition = false)
    {
        var fixes = new List<TripReplayPositionDto>();
        for (var m = 0; m < minutes; m += every)
            fixes.Add(P(start.AddMinutes(m), lat, 0m, ignition));
        fixes.Add(P(start.AddMinutes(minutes), lat, 0m, ignition));
        return fixes;
    }

    private static VehicleActivityReportDto Report(
        List<TripReplayPositionDto> fixes,
        DateTime from,
        DateTime to,
        DateTime? now = null,
        decimal? limit = null,
        IReadOnlyList<ReportGeofence>? geofences = null,
        IReadOnlyList<TripEventDto>? events = null,
        bool positionLog = false)
    {
        var timeline = HistoryTimelineBuilder.Build(fixes, from, to, Karachi);
        return VehicleActivityReportBuilder.Build(new VehicleActivityReportBuilder.Input(
            fixes,
            timeline,
            events ?? [],
            geofences ?? [],
            Vehicle,
            limit,
            from,
            to,
            now ?? to,
            Karachi,
            "Asia/Karachi",
            positionLog));
    }

    /// <summary>Parked overnight, out at 08:01, stopped three hours, on again at 12:00, parked to midnight.</summary>
    private static List<TripReplayPositionDto> OneDay()
    {
        var fixes = Stand(T0, 8 * 60, Home);
        var outbound = Drive(T0.AddHours(8).AddMinutes(1), 30, Home);
        fixes.AddRange(outbound);
        var away = outbound[^1].Latitude;
        fixes.AddRange(Stand(outbound[^1].Timestamp.AddMinutes(1), 3 * 60, away));
        var onward = Drive(T0.AddHours(12), 20, away);
        fixes.AddRange(onward);
        fixes.AddRange(Stand(onward[^1].Timestamp.AddMinutes(1), 11 * 60 + 39, onward[^1].Latitude));
        return fixes;
    }

    // ---- driving time: ignition ON + moving ---------------------------------------------------

    [Fact]
    public void DrivingTime_CountsOnlyMovingWithTheIgnitionOn()
    {
        var fixes = Stand(T0, 60, Home);
        var on = Drive(T0.AddMinutes(61), 20, Home, ignition: true);
        fixes.AddRange(on);
        fixes.AddRange(Stand(on[^1].Timestamp.AddMinutes(1), 60, on[^1].Latitude));
        var off = Drive(T0.AddMinutes(143), 20, on[^1].Latitude, ignition: false);
        fixes.AddRange(off);
        fixes.AddRange(Stand(off[^1].Timestamp.AddMinutes(1), 60, off[^1].Latitude, ignition: null));
        var unknown = Drive(T0.AddMinutes(225), 20, off[^1].Latitude, ignition: null);
        fixes.AddRange(unknown);
        fixes.AddRange(Stand(unknown[^1].Timestamp.AddMinutes(1), 60, unknown[^1].Latitude, ignition: null));
        var from = T0;
        var to = T0.AddHours(6);

        var timeline = HistoryTimelineBuilder.Build(fixes, from, to, Karachi);
        var report = Report(fixes, from, to);

        timeline.Totals.TripCount.Should().Be(3);
        report.Summary.TripCount.Should().Be(3, "every drive is still a trip");
        report.Summary.DrivingMinutes.Should().Be(21,
            "only the drive with the ignition ON counts: its 20 minutes and the minute into the stop");
        timeline.Totals.DrivingMinutes.Should().BeGreaterThan(report.Summary.DrivingMinutes);
    }

    [Fact]
    public void DrivingTime_CountsASilenceInsideATripForAtMostFiveMinutes()
    {
        var fixes = Stand(T0, 60, Home);
        var first = Drive(T0.AddMinutes(61), 10, Home);
        fixes.AddRange(first);
        // 20 minutes without a fix while still moving, then the drive goes on from further north.
        var second = Drive(first[^1].Timestamp.AddMinutes(20), 10, first[^1].Latitude + 20 * Step);
        fixes.AddRange(second);
        fixes.AddRange(Stand(second[^1].Timestamp.AddMinutes(1), 60, second[^1].Latitude));
        var from = T0;
        var to = T0.AddHours(4);

        var report = Report(fixes, from, to);

        // 10 + 10 minutes of fixes, the silence capped at 5, and the minute into the stop.
        report.Summary.DrivingMinutes.Should().Be(10 + VehicleActivityReportBuilder.MaxDrivingStepMinutes + 10 + 1);
    }

    // ---- the figures stay the timeline's ----------------------------------------------------

    [Fact]
    public void Summary_IsTheTimelinesTotals_AndTheDaysAddUpToIt()
    {
        var fixes = OneDay();
        var from = T0;
        var to = T0.AddHours(24);
        var timeline = HistoryTimelineBuilder.Build(fixes, from, to, Karachi);

        var report = Report(fixes, from, to);

        report.Summary.DistanceKm.Should().Be(timeline.Totals.DistanceKm);
        report.Summary.DrivingMinutes.Should().Be(30 + 1 + 20 + 1,
            "both drives run with the ignition ON: each drive and its minute into the stop");
        report.Summary.TripCount.Should().Be(timeline.Totals.TripCount);
        report.Summary.MaxSpeedKmh.Should().Be(timeline.Totals.MaxSpeedKmh);

        report.Days.Sum(d => d.DistanceKm).Should().Be(report.Summary.DistanceKm, "the bars add up to Total distance");
        report.TripDays.Sum(d => d.DistanceKm).Should().Be(report.Summary.DistanceKm, "the day total rows add up to Total distance");
        report.TripDays.Sum(d => d.TripCount).Should().Be(report.Summary.TripCount, "the day total rows add up to Trips");
        (report.Trips.Count + report.TripDays.Sum(d => d.NotListedTripCount))
            .Should().Be(report.Summary.TripCount, "listed and not listed trips are all the trips");

        report.Summary.TripCount.Should().Be(2);
        report.Summary.DataDays.Should().Be(1);
        report.Summary.AvgKmPerDay.Should().Be(report.Summary.DistanceKm);
        report.Summary.BusiestDate.Should().Be("2026-11-20");
        report.Summary.MaxSpeedAt.Should().NotBeNull();
        report.Summary.PointCount.Should().Be(fixes.Count);
    }

    [Fact]
    public void Trip_CarriesItsAverageSpeed_NeverAboveItsMaxSpeed()
    {
        var report = Report(OneDay(), T0, T0.AddHours(24));

        foreach (var trip in report.Trips)
        {
            trip.AvgSpeedKmh.Should().BeGreaterThan(0m);
            trip.AvgSpeedKmh.Should().BeLessThanOrEqualTo(trip.MaxSpeedKmh);
        }

        report.Trips.Select(t => t.Number).Should().Equal(1, 2);
    }

    // ---- short trips ------------------------------------------------------------------------

    [Fact]
    public void TripUnderHalfAKilometre_IsNotListed_ButTheDayTotalStillCountsIt()
    {
        const double nextDoor = Home + 0.003; // about 330 m: outside the stop radius, so a real trip
        var fixes = Stand(T0, 60, Home);
        fixes.Add(P(T0.AddMinutes(61), nextDoor, 20m, true));
        fixes.AddRange(Stand(T0.AddMinutes(62), 60, nextDoor));
        var drive = Drive(T0.AddMinutes(123), 20, nextDoor);
        fixes.AddRange(drive);
        fixes.AddRange(Stand(drive[^1].Timestamp.AddMinutes(1), 30, drive[^1].Latitude));
        var from = T0;
        var to = fixes[^1].Timestamp;
        var timeline = HistoryTimelineBuilder.Build(fixes, from, to, Karachi);
        timeline.Totals.TripCount.Should().Be(2, "the hop next door is a trip in the timeline");

        var report = Report(fixes, from, to);

        report.Trips.Should().ContainSingle();
        report.Trips[0].Number.Should().Be(1);
        report.Trips[0].DistanceKm.Should().BeGreaterThanOrEqualTo(VehicleActivityReportBuilder.MinListedTripKm);

        var day = report.TripDays.Should().ContainSingle().Subject;
        day.TripCount.Should().Be(2);
        day.NotListedTripCount.Should().Be(1);
        day.DistanceKm.Should().Be(timeline.Totals.DistanceKm, "the day total keeps the short trip's distance");
        report.Summary.TripCount.Should().Be(2);
    }

    // ---- overspeed --------------------------------------------------------------------------

    [Fact]
    public void ConsecutiveFixesOverTheLimit_AreOneEvent_AtTheFastestFix()
    {
        var fixes = Stand(T0, 30, Home);
        var start = T0.AddMinutes(31);
        fixes.AddRange(DriveAt(start, Home, true, 54m, 60m, 85m, 92m, 84m, 60m, 54m, 83m, 54m));
        fixes.AddRange(Stand(fixes[^1].Timestamp.AddMinutes(1), 30, fixes[^1].Latitude));

        var report = Report(fixes, T0, fixes[^1].Timestamp);

        report.Overspeeds.Should().HaveCount(2);
        report.Summary.OverspeedCount.Should().Be(2);
        report.Summary.SpeedLimitKmh.Should().Be(80m);
        report.Summary.SpeedLimitIsDefault.Should().BeTrue();

        var first = report.Overspeeds[0];
        first.Time.Should().Be(start.AddMinutes(3));
        first.SpeedKmh.Should().Be(92m);
        first.OverKmh.Should().Be(12m);
        first.Level.Should().Be(ReportOverspeedLevels.High);

        var second = report.Overspeeds[1];
        second.SpeedKmh.Should().Be(83m);
        second.OverKmh.Should().Be(3m);
        second.Level.Should().Be(ReportOverspeedLevels.Low);
    }

    [Fact]
    public void VehiclesOwnSpeedRule_ReplacesTheDefaultLimit()
    {
        var fixes = Stand(T0, 30, Home);
        fixes.AddRange(DriveAt(T0.AddMinutes(31), Home, true, 54m, 85m, 92m, 84m, 54m));
        fixes.AddRange(Stand(fixes[^1].Timestamp.AddMinutes(1), 30, fixes[^1].Latitude));

        var report = Report(fixes, T0, fixes[^1].Timestamp, limit: 90m);

        var only = report.Overspeeds.Should().ContainSingle().Subject;
        only.SpeedKmh.Should().Be(92m);
        only.OverKmh.Should().Be(2m);
        only.Level.Should().Be(ReportOverspeedLevels.Low);
        report.Summary.SpeedLimitKmh.Should().Be(90m);
        report.Summary.SpeedLimitIsDefault.Should().BeFalse();
    }

    [Theory]
    [InlineData(80.0, 0, null)]
    [InlineData(80.4, 0, null)]   // prints as 80: not over
    [InlineData(80.6, 1, "low")]  // prints as 81
    [InlineData(89.0, 1, "low")]
    [InlineData(90.0, 1, "high")] // 10 over is high
    public void OverspeedLevel_TurnsHighAtTenOver(double speed, int expectedEvents, string? expectedLevel)
    {
        var fixes = Stand(T0, 30, Home);
        fixes.AddRange(DriveAt(T0.AddMinutes(31), Home, true, 54m, (decimal)speed, 54m));
        fixes.AddRange(Stand(fixes[^1].Timestamp.AddMinutes(1), 30, fixes[^1].Latitude));

        var report = Report(fixes, T0, fixes[^1].Timestamp);

        report.Overspeeds.Should().HaveCount(expectedEvents);
        if (expectedLevel is not null)
            report.Overspeeds[0].Level.Should().Be(expectedLevel);
    }

    [Fact]
    public void OverLimitFixesMoreThanFiveMinutesApart_AreSeparateEvents()
    {
        var start = T0.AddMinutes(31);
        var fixes = Stand(T0, 30, Home);
        fixes.Add(P(start, Home, 54m, true));
        fixes.Add(P(start.AddMinutes(1), Home + Step, 85m, true));
        fixes.Add(P(start.AddMinutes(8), Home + 8 * Step, 86m, true));
        fixes.Add(P(start.AddMinutes(9), Home + 9 * Step, 54m, true));
        fixes.AddRange(Stand(start.AddMinutes(10), 30, Home + 9 * Step));

        var report = Report(fixes, T0, fixes[^1].Timestamp);

        report.Overspeeds.Select(o => o.SpeedKmh).Should().Equal(85m, 86m);
    }

    // ---- data gaps, stops and parked time -----------------------------------------------------

    [Fact]
    public void SilenceBeforeTheFirstFix_IsADataGap_NotAStopAndNotParkedTime()
    {
        var from = T0;
        var to = T0.AddHours(72);
        var firstFix = T0.AddHours(41); // Sat 21 Nov, 17:00
        var fixes = Stand(firstFix, 60, Home);
        var drive = Drive(firstFix.AddMinutes(61), 20, Home);
        fixes.AddRange(drive);
        fixes.AddRange(Stand(drive[^1].Timestamp.AddMinutes(1), (int)(to - drive[^1].Timestamp).TotalMinutes - 1, drive[^1].Latitude));

        var report = Report(fixes, from, to);

        var gap = report.OtherEvents.Should().ContainSingle().Subject;
        gap.Kind.Should().Be(ReportOtherEventKinds.DataGap);
        gap.From.Should().Be(from);
        gap.To.Should().Be(firstFix);
        gap.DurationMinutes.Should().Be(41 * 60);

        report.Stops[0].Arrived.Should().Be(firstFix, "where the vehicle was before its first fix is not known");
        report.Summary.ParkedMinutes.Should().Be(report.Stops.Sum(s => s.DurationMinutes));
        (report.Summary.ParkedMinutes + report.Summary.DrivingMinutes)
            .Should().BeLessThanOrEqualTo(31 * 60, "the 41 hours without data are not parked time");

        report.DataQuality.NoDataDays.Should().ContainSingle()
            .Which.Should().Be(new ReportDateRangeDto("2026-11-20", "2026-11-20"));
        report.Days.Select(d => d.Date).Should().Equal("2026-11-21", "2026-11-22");
        report.Summary.DataDays.Should().Be(2);
    }

    [Fact]
    public void SilenceBetweenTwoFixesAtOnePlace_IsListedAsAGap_ButStaysParkedTime()
    {
        var fixes = Stand(T0, 60, Home);
        fixes.AddRange(Stand(T0.AddHours(15), 60, Home));
        var to = T0.AddHours(16);

        var report = Report(fixes, T0, to);

        var gap = report.OtherEvents.Should().ContainSingle().Subject;
        gap.From.Should().Be(T0.AddHours(1));
        gap.To.Should().Be(T0.AddHours(15));

        var stop = report.Stops.Should().ContainSingle().Subject;
        stop.DurationMinutes.Should().Be(16 * 60, "the vehicle is found where it was left");
        report.Summary.ParkedMinutes.Should().Be(16 * 60);
    }

    [Fact]
    public void StandstillUnderTenMinutes_IsNotAStop()
    {
        var fixes = Stand(T0, 30, Home);
        var out1 = Drive(T0.AddMinutes(31), 10, Home);
        fixes.AddRange(out1);
        fixes.AddRange(Stand(out1[^1].Timestamp.AddMinutes(1), 7, out1[^1].Latitude, every: 1)); // 7-minute stop
        var out2 = Drive(out1[^1].Timestamp.AddMinutes(9), 10, out1[^1].Latitude);
        fixes.AddRange(out2);
        fixes.AddRange(Stand(out2[^1].Timestamp.AddMinutes(1), 30, out2[^1].Latitude));

        var report = Report(fixes, T0, fixes[^1].Timestamp);

        report.Stops.Should().OnlyContain(s => s.DurationMinutes >= VehicleActivityReportBuilder.MinStopMinutes);
        report.Stops.Should().HaveCount(2, "the standstills before and after, not the 7-minute one between");
    }

    [Fact]
    public void StopAcrossMidnight_IsOvernight_AndStillParkedWhenThePeriodEndsNow()
    {
        var from = T0.AddHours(-6); // Thu 19 Nov, 18:00
        var to = T0.AddHours(8);    // Fri 20 Nov, 08:00
        var fixes = Stand(from, 14 * 60, Home);

        var endsNow = Report(fixes, from, to, now: to);
        var stop = endsNow.Stops.Should().ContainSingle().Subject;
        stop.Overnight.Should().BeTrue();
        stop.Ongoing.Should().BeTrue();

        var endedEarlier = Report(fixes, from, to, now: to.AddHours(2));
        endedEarlier.Stops.Should().ContainSingle().Which.Ongoing.Should().BeFalse("the period ended two hours ago");
    }

    [Fact]
    public void EngineOnWhileStanding_IsReportedAsIdling_WithItsTimes()
    {
        var fixes = Stand(T0, 60, Home, every: 5);
        fixes.AddRange(Stand(T0.AddMinutes(65), 30, Home, every: 5, ignition: true));
        fixes.AddRange(Stand(T0.AddMinutes(100), 60, Home, every: 5));

        var report = Report(fixes, T0, T0.AddMinutes(160));

        var idling = report.Stops.Should().ContainSingle().Subject.Idling;
        idling.Should().NotBeNull();
        idling!.Minutes.Should().Be(30);
        idling.From.Should().Be(T0.AddMinutes(65));
        idling.To.Should().Be(T0.AddMinutes(95));
    }

    // ---- places -----------------------------------------------------------------------------

    [Fact]
    public void PlaceInsideAGeofence_TakesTheGeofenceName()
    {
        var geofences = new List<ReportGeofence> { new("Home base", "circle", Home, Lng, 300, null) };

        var report = Report(OneDay(), T0, T0.AddHours(24), geofences: geofences);

        report.Stops[0].Place.GeofenceName.Should().Be("Home base");
        report.Trips[0].From.GeofenceName.Should().Be("Home base");
        report.Trips[0].To.GeofenceName.Should().BeNull("27 km away is outside the geofence");
    }

    // ---- data quality -----------------------------------------------------------------------

    [Fact]
    public void DataQuality_CountsFixesWithoutIgnition_AndFixesMovingWithIgnitionOff()
    {
        var fixes = Stand(T0, 20, Home, ignition: null);                        // 3 fixes, no ignition status
        var drive = Drive(T0.AddMinutes(21), 20, Home, ignition: false);        // 21 fixes moving, ignition OFF
        fixes.AddRange(drive);
        fixes.AddRange(Stand(drive[^1].Timestamp.AddMinutes(1), 30, drive[^1].Latitude));

        var report = Report(fixes, T0, fixes[^1].Timestamp);

        report.DataQuality.PointCount.Should().Be(fixes.Count);
        report.DataQuality.NoIgnitionPoints.Should().Be(3);
        report.DataQuality.NoIgnitionPercent.Should().Be(Math.Round(300m / fixes.Count, 1, MidpointRounding.AwayFromZero));
        report.DataQuality.MovingWithIgnitionOffPoints.Should().Be(21);
    }

    // ---- other events -------------------------------------------------------------------------

    [Fact]
    public void OtherEvents_KeepAlarms_AndLeaveOutGeofenceCrossingsAndOverspeed()
    {
        var at = T0.AddHours(9);
        var events = new List<TripEventDto>
        {
            new(at, "alarm", Home, Lng, null, null, Label: "SOS"),
            new(at.AddMinutes(1), "geofenceEnter", Home, Lng, null, null, Label: "Entered Home base"),
            new(at.AddMinutes(2), "deviceOverspeed", Home, Lng, null, 95m, Label: "Overspeed"),
            new(at.AddMinutes(3), "alarm", Home, Lng, null, null, Label: "Overspeed"),
            new(T0.AddDays(5), "alarm", Home, Lng, null, null, Label: "Power cut") // outside the period
        };

        var report = Report(OneDay(), T0, T0.AddHours(24), events: events);

        var alarm = report.OtherEvents.Should().ContainSingle().Subject;
        alarm.Kind.Should().Be(ReportOtherEventKinds.Alarm);
        alarm.Label.Should().Be("SOS");
        alarm.From.Should().Be(at);
        report.OtherEventsNotShown.Should().Be(0);
    }

    [Fact]
    public void OtherEvents_AreCapped_AndTheRestIsCounted()
    {
        var events = Enumerable.Range(0, 15)
            .Select(i => new TripEventDto(T0.AddHours(9).AddMinutes(i), "alarm", Home, Lng, null, null, Label: "Power cut"))
            .ToList();

        var report = Report(OneDay(), T0, T0.AddHours(24), events: events);

        report.OtherEvents.Should().HaveCount(VehicleActivityReportBuilder.MaxOtherEvents);
        report.OtherEventsNotShown.Should().Be(5);
    }

    // ---- position log -----------------------------------------------------------------------

    [Fact]
    public void PositionLog_IsLeftOut_UnlessAskedFor()
    {
        Report(OneDay(), T0, T0.AddHours(24)).PositionLog.Should().BeNull();
        Report(OneDay(), T0, T0.AddHours(24), positionLog: true).PositionLog.Should().NotBeNull();
    }

    [Fact]
    public void PositionLog_MergesStandingFixes_FlagsMovingWithIgnitionOff_AndReadsDistanceFromTheOdometer()
    {
        var fixes = new List<TripReplayPositionDto>();
        for (var m = 0; m <= 30; m += 10)                                  // 4 parked fixes
            fixes.Add(P(T0.AddMinutes(m), Home, 0m, false, 100.0m));
        for (var i = 0; i <= 5; i++)                                       // 6 moving fixes, ignition OFF
            fixes.Add(P(T0.AddMinutes(31 + i), Home + i * Step, 54m, false, 100.0m + i * 0.9m));
        var away = Home + 5 * Step;
        for (var m = 0; m <= 20; m += 10)                                  // 3 fixes standing, engine ON
            fixes.Add(P(T0.AddMinutes(37 + m), away, 0m, true, 104.5m));

        var log = Report(fixes, T0, T0.AddMinutes(60), positionLog: true).PositionLog!;

        log.TotalRows.Should().Be(8);
        log.Truncated.Should().BeFalse();
        log.Rows.Should().HaveCount(8);

        var parked = log.Rows[0];
        parked.Status.Should().Be(ReportPositionStatuses.Parked);
        parked.MergedPoints.Should().Be(4);
        parked.Time.Should().Be(T0);
        parked.EndTime.Should().Be(T0.AddMinutes(30));
        parked.Ignition.Should().Be(ReportIgnitionStates.Off);
        parked.Heading.Should().BeNull();
        parked.DistanceSoFarKm.Should().Be(0m);

        var moving = log.Rows.Skip(1).Take(6).ToList();
        moving.Should().OnlyContain(r => r.Status == ReportPositionStatuses.Moving
            && r.Ignition == ReportIgnitionStates.OffMoving
            && r.MergedPoints == 1
            && r.EndTime == null
            && r.Heading != null);
        moving[^1].DistanceSoFarKm.Should().Be(4.5m);

        var idling = log.Rows[7];
        idling.Status.Should().Be(ReportPositionStatuses.Idling);
        idling.Ignition.Should().Be(ReportIgnitionStates.On);
        idling.MergedPoints.Should().Be(3);
        idling.DistanceSoFarKm.Should().Be(4.5m);
    }

    [Fact]
    public void PositionLog_FixWithoutIgnition_IsNotMergedWithOnesThatHaveIt()
    {
        var fixes = new List<TripReplayPositionDto>
        {
            P(T0, Home, 0m, false),
            P(T0.AddMinutes(10), Home, 0m, null),
            P(T0.AddMinutes(20), Home, 0m, null),
            P(T0.AddMinutes(30), Home, 0m, false)
        };

        var log = Report(fixes, T0, T0.AddMinutes(30), positionLog: true).PositionLog!;

        log.Rows.Select(r => r.Ignition).Should().Equal(
            ReportIgnitionStates.Off, ReportIgnitionStates.Unknown, ReportIgnitionStates.Off);
        log.Rows[1].MergedPoints.Should().Be(2);
    }

    [Fact]
    public void PositionLog_IsCapped_AndSaysHowManyRowsThereAre()
    {
        var fixes = Drive(T0, 2499, 20.0); // 2,500 moving fixes: one row each
        var to = fixes[^1].Timestamp;

        var log = Report(fixes, T0, to, positionLog: true).PositionLog!;

        log.Rows.Should().HaveCount(VehicleActivityReportBuilder.MaxPositionLogRows);
        log.TotalRows.Should().Be(2500);
        log.Truncated.Should().BeTrue();
    }

    // ---- route overview -----------------------------------------------------------------------

    [Fact]
    public void RouteOverview_StartsAndEndsWhereTheFixesDo_AndStaysWithinTheCap()
    {
        var fixes = Drive(T0, 2499, 20.0);

        var route = Report(fixes, T0, fixes[^1].Timestamp).Route;

        route.Points.Count.Should().BeLessThanOrEqualTo(VehicleActivityReportBuilder.RouteOverviewPoints + 1);
        route.Start.Should().Be(new ReportRoutePointDto(fixes[0].Latitude, fixes[0].Longitude));
        route.End.Should().Be(new ReportRoutePointDto(fixes[^1].Latitude, fixes[^1].Longitude));
    }
}
