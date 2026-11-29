namespace SheikhTravelSystem.Application.Features.GpsTracking.DTOs;

/// <summary>
/// Overspeed levels sent to clients as strings. Mirrored by the ERP union <c>ReportOverspeedLevel</c>
/// in <c>gps-tracking.model.ts</c> — change one, change the other.
/// </summary>
public static class ReportOverspeedLevels
{
    public const string Low = "low";
    public const string High = "high";
}

/// <summary>Mirrored by the ERP union <c>ReportPositionStatus</c> — change one, change the other.</summary>
public static class ReportPositionStatuses
{
    public const string Moving = "moving";
    public const string Idling = "idling";
    public const string Parked = "parked";
}

/// <summary>Mirrored by the ERP union <c>ReportIgnitionState</c> — change one, change the other.</summary>
public static class ReportIgnitionStates
{
    public const string On = "on";
    public const string Off = "off";
    /// <summary>The device sent no ignition status with the fix.</summary>
    public const string Unknown = "unknown";
    /// <summary>The vehicle moved while ignition read OFF: a loose ignition wire, or a tow.</summary>
    public const string OffMoving = "off_moving";
}

/// <summary>Mirrored by the ERP union <c>ReportOtherEventKind</c> — change one, change the other.</summary>
public static class ReportOtherEventKinds
{
    public const string DataGap = "data_gap";
    public const string Alarm = "alarm";
}

/// <summary>
/// The Vehicle Activity Report for one vehicle and one period: summary, trips, stops, overspeed
/// events and, when asked for, the position log. Every figure is worked out here, from the same
/// timeline the History workspace shows (see <c>VehicleActivityReportBuilder</c>).
/// </summary>
public record VehicleActivityReportDto(
    DateTime From,
    /// <summary>End of the period, never later than the moment the report was built.</summary>
    DateTime To,
    /// <summary>IANA zone the report's days and times are in: vehicle branch → company → platform default.</summary>
    string TimeZoneId,
    DateTime GeneratedAt,
    ReportVehicleDto Vehicle,
    ReportSummaryDto Summary,
    /// <summary>One entry per local day, from the first to the last day with data.</summary>
    IReadOnlyList<ReportDayDto> Days,
    ReportDataQualityDto DataQuality,
    ReportRouteDto Route,
    /// <summary>The listed trips: those of <see cref="ReportSummaryDto.MinListedTripKm"/> or longer.</summary>
    IReadOnlyList<ReportTripDto> Trips,
    /// <summary>Per-day trip totals, counting every trip of the day, listed or not.</summary>
    IReadOnlyList<ReportTripDayDto> TripDays,
    IReadOnlyList<ReportStopDto> Stops,
    IReadOnlyList<ReportOverspeedDto> Overspeeds,
    IReadOnlyList<ReportOtherEventDto> OtherEvents,
    /// <summary>Other events left out of <see cref="OtherEvents"/> to keep the list short.</summary>
    int OtherEventsNotShown,
    /// <summary>Only when the request asked for it.</summary>
    ReportPositionLogDto? PositionLog);

public record ReportVehicleDto(
    int VehicleId,
    string? Name,
    string? PlateNumber,
    /// <summary>The driver assigned to the vehicle now.</summary>
    string? DriverName,
    string? DeviceModel,
    /// <summary>Last four digits only. The report is a document that gets passed around.</summary>
    string? ImeiLast4,
    /// <summary>The vehicle's branch.</summary>
    string? GroupName);

public record ReportSummaryDto(
    /// <summary>The timeline's total: the sum of the trips.</summary>
    decimal DistanceKm,
    /// <summary>DistanceKm ÷ DataDays.</summary>
    decimal AvgKmPerDay,
    /// <summary>Time inside trips with the ignition ON and the vehicle moving; a silence inside a trip counts at most a few minutes.</summary>
    int DrivingMinutes,
    /// <summary>Standstills of <see cref="MinStopMinutes"/> or longer, without the time before the first and after the last fix when that is a data gap.</summary>
    int ParkedMinutes,
    /// <summary>Every trip of the period, listed or not.</summary>
    int TripCount,
    /// <summary>TripCount ÷ DataDays.</summary>
    decimal TripsPerDay,
    decimal MaxSpeedKmh,
    DateTime? MaxSpeedAt,
    int OverspeedCount,
    decimal SpeedLimitKmh,
    /// <summary>True when no speed rule is set for the vehicle or its company.</summary>
    bool SpeedLimitIsDefault,
    decimal? OdometerStartKm,
    decimal? OdometerEndKm,
    DateTime? FirstFixAt,
    DateTime? LastFixAt,
    int PointCount,
    /// <summary>Local days from the first to the last day with data.</summary>
    int DataDays,
    /// <summary>Local day (yyyy-MM-dd) with the longest distance.</summary>
    string? BusiestDate,
    /// <summary>Local day (yyyy-MM-dd) with the shortest distance.</summary>
    string? QuietestDate,
    /// <summary>A standstill this long or longer is listed as a stop and counted as parked.</summary>
    int MinStopMinutes,
    /// <summary>A trip shorter than this is not listed.</summary>
    decimal MinListedTripKm,
    /// <summary>A silence this long or longer is a data gap.</summary>
    int DataGapHours,
    /// <summary>A fix at this speed or faster is moving.</summary>
    decimal MovingSpeedKmh);

public record ReportDayDto(
    /// <summary>Local calendar day in the report's zone, yyyy-MM-dd.</summary>
    string Date,
    decimal DistanceKm,
    int DrivingMinutes,
    int TripCount);

public record ReportDateRangeDto(
    /// <summary>First local day, yyyy-MM-dd.</summary>
    string FromDate,
    /// <summary>Last local day, yyyy-MM-dd.</summary>
    string ToDate);

public record ReportDataQualityDto(
    /// <summary>Local days of the period on which no fix arrived, as ranges.</summary>
    IReadOnlyList<ReportDateRangeDto> NoDataDays,
    int PointCount,
    int NoIgnitionPoints,
    /// <summary>NoIgnitionPoints as a share of PointCount, one decimal.</summary>
    decimal NoIgnitionPercent,
    int MovingWithIgnitionOffPoints);

public record ReportRoutePointDto(double Latitude, double Longitude);

public record ReportRouteDto(
    /// <summary>The route thinned for drawing, in time order.</summary>
    IReadOnlyList<ReportRoutePointDto> Points,
    ReportRoutePointDto? Start,
    ReportRoutePointDto? End);

/// <summary>A place as the report names it: geofence first, then street address, then coordinates.</summary>
public record ReportPlaceDto(
    double Latitude,
    double Longitude,
    string? GeofenceName,
    string? Address);

public record ReportTripDto(
    /// <summary>Counts the listed trips of the period from 1.</summary>
    int Number,
    /// <summary>The local day the trip starts, yyyy-MM-dd.</summary>
    string Date,
    DateTime StartTime,
    DateTime EndTime,
    int DurationMinutes,
    decimal DistanceKm,
    decimal MaxSpeedKmh,
    /// <summary>DistanceKm ÷ duration, never above MaxSpeedKmh.</summary>
    decimal AvgSpeedKmh,
    ReportPlaceDto From,
    ReportPlaceDto To);

public record ReportTripDayDto(
    string Date,
    /// <summary>Every trip that starts on the day.</summary>
    int TripCount,
    /// <summary>Trips of the day too short to be listed (part of TripCount).</summary>
    int NotListedTripCount,
    int DrivingMinutes,
    decimal DistanceKm);

public record ReportIdlingDto(
    int Minutes,
    DateTime From,
    DateTime To);

public record ReportStopDto(
    ReportPlaceDto Place,
    DateTime Arrived,
    DateTime Left,
    int DurationMinutes,
    /// <summary>Arrived and left on different local days.</summary>
    bool Overnight,
    /// <summary>The vehicle was still standing here when the period ended, and the period ends now.</summary>
    bool Ongoing,
    /// <summary>The longest stretch with the engine on while standing here.</summary>
    ReportIdlingDto? Idling);

public record ReportOverspeedDto(
    /// <summary>Time of the fastest fix of the event.</summary>
    DateTime Time,
    decimal SpeedKmh,
    decimal OverKmh,
    /// <summary>One of <see cref="ReportOverspeedLevels"/>.</summary>
    string Level,
    ReportPlaceDto Place);

public record ReportOtherEventDto(
    /// <summary>One of <see cref="ReportOtherEventKinds"/>.</summary>
    string Kind,
    DateTime From,
    /// <summary>Data gaps only.</summary>
    DateTime? To,
    /// <summary>Data gaps only.</summary>
    int? DurationMinutes,
    string Label);

public record ReportPositionRowDto(
    DateTime Time,
    /// <summary>Set when standing fixes at one place were merged into this row.</summary>
    DateTime? EndTime,
    /// <summary>The local day the row is listed under, yyyy-MM-dd.</summary>
    string Date,
    /// <summary>One of <see cref="ReportPositionStatuses"/>.</summary>
    string Status,
    double Latitude,
    double Longitude,
    string? Address,
    decimal SpeedKmh,
    /// <summary>Degrees from north. Null when the vehicle is not moving.</summary>
    double? Heading,
    /// <summary>One of <see cref="ReportIgnitionStates"/>.</summary>
    string Ignition,
    decimal DistanceSoFarKm,
    /// <summary>Fixes this row stands for; 1 when nothing was merged.</summary>
    int MergedPoints,
    /// <summary>Merged rows only: the row's time range crosses a local midnight.</summary>
    bool Overnight);

public record ReportPositionLogDto(
    IReadOnlyList<ReportPositionRowDto> Rows,
    /// <summary>Rows the whole period has, before the cap.</summary>
    int TotalRows,
    /// <summary>True when <see cref="Rows"/> stops short of <see cref="TotalRows"/>.</summary>
    bool Truncated);
