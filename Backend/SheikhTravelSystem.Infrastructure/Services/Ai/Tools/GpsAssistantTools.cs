using System.Text.RegularExpressions;
using Dapper;
using MediatR;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers;
using SheikhTravelSystem.Application.Features.GpsTracking.Trackers.Commands;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

/// <summary>Shared JSON-schema snippets for the GPS assistant tools.</summary>
internal static class GpsToolSchemas
{
    public static Dictionary<string, object> Vehicle(bool required) => new()
    {
        ["type"] = "string",
        ["description"] = required
            ? "Vehicle as the user named it: plate (\"BWY 217\"), name, code or tracker IMEI. Leave out only when the screen has a vehicle selected."
            : "Vehicle as the user named it (plate, name, code or IMEI). Leave out for the whole fleet."
    };

    public static readonly Dictionary<string, object> VehicleId = new()
    {
        ["type"] = "integer",
        ["description"] = "Internal vehicle id from an earlier tool result or the selected screen vehicle. Never digits taken from a plate."
    };

    public static Dictionary<string, object> Date(string what) => new()
    {
        ["type"] = "string",
        ["description"] = $"{what} in local time, yyyy-MM-dd or yyyy-MM-ddTHH:mm. Leave out for today."
    };

    public static object Object(Dictionary<string, object> properties, params string[] required)
        => required.Length == 0
            ? new Dictionary<string, object> { ["type"] = "object", ["properties"] = properties }
            : new Dictionary<string, object> { ["type"] = "object", ["properties"] = properties, ["required"] = required };
}

/// <summary>Plate / name / IMEI → the vehicles the user can see.</summary>
public sealed class ResolveVehicleTool(
    IAiVehicleResolver resolver,
    AiFleetSnapshot fleet) : IAiCallableTool
{
    public string Name => "resolve_vehicle";
    public string Description =>
        "Find a vehicle by plate, name, code or tracker IMEI (\"BWY 217\", \"bwy-217\"). Returns vehicleId, plate and name. " +
        "Use when the user's vehicle is ambiguous or you need its id.";
    public string RequiredPermission => AnalyticsPermissions.GpsView;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["query"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "What the user called the vehicle." }
    }, "query");

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var query = AiToolArgs.Text(args, "query");
        if (query is null)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "Say which vehicle to look for.");

        var matches = await resolver.ResolveAsync(query, context.TenantId, cancellationToken);
        var visible = new List<object>();
        foreach (var m in matches)
        {
            if (await fleet.FindAsync(m.VehicleId, cancellationToken) is not null)
                visible.Add(new { vehicleId = m.VehicleId, plate = m.Plate, name = m.Name });
        }

        return visible.Count == 0
            ? new AiToolExecutionResult(Name, true, $"No vehicle matches '{query}'.", new { found = false, matches = visible })
            : new AiToolExecutionResult(Name, true, $"{visible.Count} vehicle(s) match '{query}'.", new { found = true, matches = visible });
    }
}

/// <summary>Stored GPS alert events (ignition, overspeed, harsh driving, power cut, SOS, battery, offline, geofence).</summary>
public sealed class VehicleAlertsTool(
    IMediator mediator,
    AiToolClock clock,
    AiTurnVehicleTracker tracker) : IAiCallableTool
{
    /// <summary>Command/heartbeat noise that is not an alert for a person.</summary>
    internal static readonly HashSet<string> NoiseTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "command_result", "commandresult", "queuedcommandsent", "queued_command_sent",
        "devicemoving", "device_moving", "devicestopped", "device_stopped", "online", "device_online"
    };

    public string Name => "get_vehicle_alerts";
    public string Description =>
        "GPS alerts for one vehicle or the whole fleet in a period: ignition on/off, overspeed, harsh braking/acceleration, " +
        "power cut, SOS, low battery, device offline, geofence enter/exit. Returns counts by type and the latest events. " +
        "For idling time use get_vehicle_day_summary or get_vehicle_stops.";
    public string RequiredPermission => GpsPermissions.AlertView;
    public bool TakesVehicle => true;
    public bool RequiresVehicle => false;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["vehicle"] = GpsToolSchemas.Vehicle(required: false),
        ["vehicleId"] = GpsToolSchemas.VehicleId,
        ["from"] = GpsToolSchemas.Date("Start"),
        ["to"] = GpsToolSchemas.Date("End"),
        ["type"] = new Dictionary<string, object>
        {
            ["type"] = "string",
            ["description"] = "Optional single type: ignition_on, ignition_off, overspeed, harsh_braking, harsh_acceleration, power_cut, sos, low_battery, vehicle_offline, geofence_enter, geofence_exit."
        }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var zone = await clock.ZoneAsync(cancellationToken);
        var (fromUtc, toUtc) = AiToolClock.ResolveRange(AiToolArgs.Text(args, "from"), AiToolArgs.Text(args, "to"), zone, DateTime.UtcNow);
        tracker.SetRange(fromUtc, toUtc);
        var type = AiToolArgs.Text(args, "type");

        var response = await mediator.Send(new GetGpsAlertEventsQuery(
            context.VehicleId, null, fromUtc, toUtc,
            EventType: type, Page: 1, PageSize: 200), cancellationToken);
        if (!response.Success)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: response.Message ?? "Alerts could not be read.");

        var events = (response.Data ?? [])
            .Where(e => !NoiseTypes.Contains(e.EventType))
            .OrderByDescending(e => e.Timestamp)
            .ToList();

        var byType = events
            .GroupBy(e => GpsEventTypeNormalizer.Normalize(e.EventType))
            .Select(g => new { type = g.Key, label = TraccarAlertEventMapper.FormatMessage(g.Key), count = g.Count() })
            .OrderByDescending(g => g.count)
            .ToList();

        var latest = events.Take(25).Select(e => new
        {
            time = AiToolClock.Local(e.Timestamp, zone),
            vehicle = e.RegistrationNumber ?? e.VehicleName,
            type = GpsEventTypeNormalizer.Normalize(e.EventType),
            message = e.Message,
            speedKmh = e.Speed,
            geofence = e.GeofenceName,
            driver = e.DriverName
        }).ToList();

        var period = $"{AiToolClock.Local(fromUtc, zone)} to {AiToolClock.Local(toUtc, zone)}";
        var summary = events.Count == 0
            ? $"No alerts from {period}."
            : $"{events.Count} alert(s) from {period}" + (events.Count >= 200 ? " (first 200 shown)." : ".");
        return new AiToolExecutionResult(Name, true, summary, new
        {
            period,
            total = events.Count,
            capped = events.Count >= 200,
            byType,
            latest
        });
    }
}

/// <summary>Where a vehicle stopped/parked, for how long, with addresses (Vehicle Activity Report stops).</summary>
public sealed class VehicleStopsTool(
    IMediator mediator,
    AiToolClock clock,
    AiTurnVehicleTracker tracker) : IAiCallableTool
{
    public string Name => "get_vehicle_stops";
    public string Description =>
        "Where one vehicle stopped or parked in a period (default today): arrival and departure time, minutes, idling minutes " +
        "(engine on while stopped), address or geofence name. Use for 'kahan kahan ruki', 'where did it stop', parking questions.";
    public string RequiredPermission => AnalyticsPermissions.GpsView;
    public bool TakesVehicle => true;
    public bool RequiresVehicle => true;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["vehicle"] = GpsToolSchemas.Vehicle(required: true),
        ["vehicleId"] = GpsToolSchemas.VehicleId,
        ["from"] = GpsToolSchemas.Date("Start"),
        ["to"] = GpsToolSchemas.Date("End")
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var zone = await clock.ZoneAsync(cancellationToken);
        var (fromUtc, toUtc) = AiToolClock.ResolveRange(AiToolArgs.Text(args, "from"), AiToolArgs.Text(args, "to"), zone, DateTime.UtcNow);
        tracker.SetRange(fromUtc, toUtc);

        var report = await mediator.Send(new GetVehicleActivityReportQuery(context.VehicleId, fromUtc, toUtc), cancellationToken);
        if (!report.Success || report.Data is null)
            return new AiToolExecutionResult(Name, true, report.Message ?? "No tracking points in this period.",
                new { found = false, reason = report.Message });

        var r = report.Data;
        var stops = r.Stops.Select(s => new
        {
            arrived = AiToolClock.Local(s.Arrived, zone),
            left = s.Ongoing ? "still there" : AiToolClock.Local(s.Left, zone),
            minutes = s.DurationMinutes,
            idlingMinutes = s.Idling?.Minutes ?? 0,
            place = s.Place.GeofenceName ?? s.Place.Address,
            address = s.Place.Address,
            latitude = Math.Round(s.Place.Latitude, 5),
            longitude = Math.Round(s.Place.Longitude, 5),
            overnight = s.Overnight,
            ongoing = s.Ongoing
        }).ToList();

        var period = $"{AiToolClock.Local(fromUtc, zone)} to {AiToolClock.Local(toUtc, zone)}";
        return new AiToolExecutionResult(Name, true,
            $"{stops.Count} stop(s) for {r.Vehicle.PlateNumber ?? r.Vehicle.Name} from {period} (stops of {r.Summary.MinStopMinutes}+ min).",
            new
            {
                vehicle = r.Vehicle.PlateNumber ?? r.Vehicle.Name,
                period,
                minStopMinutes = r.Summary.MinStopMinutes,
                totalStoppedMinutes = stops.Sum(s => s.minutes),
                totalIdlingMinutes = stops.Sum(s => s.idlingMinutes),
                stops
            });
    }
}

/// <summary>Tracker health: last seen, offline for how long, battery, GSM signal, GPS fix validity.</summary>
public sealed class DeviceHealthTool(
    AiFleetSnapshot fleet,
    AiToolClock clock,
    IOptions<GpsSettings> gpsSettings) : IAiCallableTool
{
    public string Name => "get_device_health";
    public string Description =>
        "GPS tracker health for one vehicle, or the trackers with problems across the fleet: last seen, how long offline, " +
        "battery, GSM signal, GPS fix valid, active alarm. Use for 'device ki battery', 'tracker offline kab se', signal questions.";
    public string RequiredPermission => AnalyticsPermissions.GpsView;
    public bool TakesVehicle => true;
    public bool RequiresVehicle => false;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["vehicle"] = GpsToolSchemas.Vehicle(required: false),
        ["vehicleId"] = GpsToolSchemas.VehicleId
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var zone = await clock.ZoneAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var stale = AiVehicleStatus.StaleMinutes(gpsSettings);
        var all = await fleet.GetAsync(cancellationToken);

        if (context.VehicleId is int id)
        {
            var v = all.FirstOrDefault(x => x.VehicleId == id);
            if (v is null)
                return new AiToolExecutionResult(Name, false, string.Empty, Error: "That vehicle is not in your fleet view.");
            var row = Describe(v, zone, now, stale);
            return new AiToolExecutionResult(Name, true,
                $"{row.vehicle}: {row.status}, last seen {row.lastSeenAgo}.", row);
        }

        var rows = all.Select(v => Describe(v, zone, now, stale)).ToList();
        var problems = rows.Where(r => r.problems.Count > 0).OrderBy(r => r.status).Take(40).ToList();
        return new AiToolExecutionResult(Name, true,
            $"{rows.Count} vehicles; {problems.Count} tracker(s) with a problem.",
            new
            {
                vehicles = rows.Count,
                withTracker = rows.Count(r => r.hasTracker),
                offline = rows.Count(r => r.hasTracker && r.status == AiVehicleStatus.Offline),
                noTracker = rows.Count(r => !r.hasTracker),
                offlineAfterMinutes = stale,
                problems
            });
    }

    internal static HealthRow Describe(GpsLiveFleetVehicleDto v, TimeZoneInfo zone, DateTime utcNow, int staleMinutes)
    {
        var status = AiVehicleStatus.Of(v, utcNow, staleMinutes);
        var problems = new List<string>();
        if (!v.HasGpsDevice) problems.Add("no tracker");
        else if (v.LastUpdated is null) problems.Add("never reported");
        else if (status == AiVehicleStatus.Offline) problems.Add($"offline (no data for more than {staleMinutes} min)");
        if (v.HasGpsDevice && !v.IsGpsValid) problems.Add("GPS fix not valid");
        if (!string.IsNullOrWhiteSpace(v.AlarmType)) problems.Add($"alarm: {v.AlarmType}");

        return new HealthRow(
            v.VehicleId,
            string.IsNullOrWhiteSpace(v.RegistrationNumber) ? v.VehicleName : v.RegistrationNumber,
            v.HasGpsDevice,
            status,
            AiToolClock.Local(v.LastUpdated, zone),
            AiToolClock.Ago(v.LastUpdated, utcNow),
            v.BatteryLevel,
            v.GsmSignal,
            v.IsGpsValid,
            v.AlarmType,
            v.TrackerName,
            problems);
    }

    internal sealed record HealthRow(
        int vehicleId,
        string vehicle,
        bool hasTracker,
        string status,
        string? lastSeen,
        string lastSeenAgo,
        decimal? battery,
        int? gsmSignal,
        bool gpsFixValid,
        string? alarm,
        string? tracker,
        List<string> problems);
}

/// <summary>One local day for one vehicle: km, driving, parked, idle, trips, stops, speed, alerts, fuel.</summary>
public sealed class VehicleDaySummaryTool(
    IMediator mediator,
    AiFleetSnapshot fleet,
    AiToolClock clock,
    ICurrentUserService currentUser,
    AiTurnVehicleTracker tracker) : IAiCallableTool
{
    public string Name => "get_vehicle_day_summary";
    public string Description =>
        "Daily summary for one vehicle (default today): km, driving minutes (ignition on and moving), parked minutes, " +
        "idling minutes, trips, stops, max speed, overspeeds, alert count, fuel level if the tracker reports it. " +
        "Use for 'aaj ka summary', 'kitna chali', daily report questions.";
    public string RequiredPermission => AnalyticsPermissions.GpsView;
    public bool TakesVehicle => true;
    public bool RequiresVehicle => true;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["vehicle"] = GpsToolSchemas.Vehicle(required: true),
        ["vehicleId"] = GpsToolSchemas.VehicleId,
        ["date"] = GpsToolSchemas.Date("Day")
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var zone = await clock.ZoneAsync(cancellationToken);
        var date = AiToolArgs.Text(args, "date");
        var day = date is not null && date.Length >= 10 ? date[..10] : null;
        var (fromUtc, toUtc) = AiToolClock.ResolveRange(day, day, zone, DateTime.UtcNow, maxDays: 1);
        tracker.SetRange(fromUtc, toUtc);

        var report = await mediator.Send(new GetVehicleActivityReportQuery(context.VehicleId, fromUtc, toUtc), cancellationToken);
        if (!report.Success || report.Data is null)
            return new AiToolExecutionResult(Name, true, report.Message ?? "No tracking points that day.",
                new { found = false, reason = report.Message });

        var r = report.Data;
        int? alertCount = null;
        if (currentUser.HasPermission(GpsPermissions.AlertView))
        {
            var alerts = await mediator.Send(new GetGpsAlertEventsQuery(
                context.VehicleId, null, fromUtc, toUtc, Page: 1, PageSize: 200), cancellationToken);
            if (alerts.Success)
                alertCount = (alerts.Data ?? []).Count(e => !VehicleAlertsTool.NoiseTypes.Contains(e.EventType));
        }

        var live = context.VehicleId is int id ? await fleet.FindAsync(id, cancellationToken) : null;
        var s = r.Summary;
        var idle = r.Stops.Sum(x => x.Idling?.Minutes ?? 0);
        var localDay = TimeZoneInfo.ConvertTimeFromUtc(fromUtc, zone).ToString("yyyy-MM-dd");

        return new AiToolExecutionResult(Name, true,
            $"{r.Vehicle.PlateNumber ?? r.Vehicle.Name} on {localDay}: {s.DistanceKm:0.#} km, {s.DrivingMinutes} min driving, {r.Stops.Count} stop(s).",
            new
            {
                vehicle = r.Vehicle.PlateNumber ?? r.Vehicle.Name,
                driver = r.Vehicle.DriverName,
                date = localDay,
                distanceKm = Math.Round(s.DistanceKm, 1),
                drivingMinutes = s.DrivingMinutes,
                parkedMinutes = s.ParkedMinutes,
                idlingMinutes = idle,
                trips = s.TripCount,
                stops = r.Stops.Count,
                maxSpeedKmh = Math.Round(s.MaxSpeedKmh, 0),
                overspeeds = s.OverspeedCount,
                speedLimitKmh = s.SpeedLimitKmh,
                alerts = alertCount,
                firstFix = AiToolClock.Local(s.FirstFixAt, zone),
                lastFix = AiToolClock.Local(s.LastFixAt, zone),
                odometerStartKm = s.OdometerStartKm,
                odometerEndKm = s.OdometerEndKm,
                fuel = live?.FuelLevel is null && live?.ObdFuelUsedLiters is null
                    ? (object)"not reported by this tracker"
                    : new { levelNow = live?.FuelLevel, obdUsedLitersTotal = live?.ObdFuelUsedLiters }
            });
    }
}

/// <summary>Straight-line nearest vehicles to a place, another vehicle, or a point.</summary>
public sealed class NearestVehiclesTool(
    AiFleetSnapshot fleet,
    AiPlaceSearch places,
    IAiVehicleResolver resolver,
    AiToolClock clock,
    AiTurnVehicleTracker tracker,
    IOptions<GpsSettings> gpsSettings) : IAiCallableTool
{
    public string Name => "find_nearest_vehicles";
    public string Description =>
        "Vehicles nearest to a place (town, area, or one of the company's geofence names), to another vehicle, or to a point. " +
        "Distance is straight-line km from each vehicle's last known position. Use for 'Pasrur ke qareeb kaunsi gaari hai'.";
    public string RequiredPermission => AnalyticsPermissions.GpsView;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["place"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Place name, e.g. \"Pasrur\", \"Lahore depot\"." },
        ["nearVehicle"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Or: a vehicle's plate/name, to find the vehicles nearest to it." },
        ["latitude"] = new Dictionary<string, object> { ["type"] = "number" },
        ["longitude"] = new Dictionary<string, object> { ["type"] = "number" },
        ["limit"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "How many vehicles, 1-10 (default 5)." }
    });

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var all = await fleet.GetAsync(cancellationToken);
        double lat, lng;
        string origin;
        int? excludeId = null;

        var nearVehicle = AiToolArgs.Text(args, "nearVehicle");
        var place = AiToolArgs.Text(args, "place");
        if (nearVehicle is not null)
        {
            var matches = await resolver.ResolveAsync(nearVehicle, context.TenantId, cancellationToken);
            var reference = matches.Count == 1 ? all.FirstOrDefault(v => v.VehicleId == matches[0].VehicleId) : null;
            if (reference?.Latitude is null || reference.Longitude is null)
                return new AiToolExecutionResult(Name, false, string.Empty,
                    Error: matches.Count > 1
                        ? $"More than one vehicle matches '{nearVehicle}'. Ask the user which one."
                        : $"No vehicle with a known position matches '{nearVehicle}'.");
            (lat, lng, origin, excludeId) = (reference.Latitude.Value, reference.Longitude.Value, reference.RegistrationNumber, reference.VehicleId);
        }
        else if (AiToolArgs.Number(args, "latitude") is { } la && AiToolArgs.Number(args, "longitude") is { } lo
                 && la is >= -90 and <= 90 && lo is >= -180 and <= 180)
        {
            (lat, lng, origin) = (la, lo, "the given point");
        }
        else if (place is not null)
        {
            var found = await places.FindAsync(place, context.TenantId, cancellationToken);
            if (found is null)
                return new AiToolExecutionResult(Name, false, string.Empty,
                    Error: $"Could not find the place '{place}' on the map. Ask the user for a nearby town or a geofence name.");
            (lat, lng, origin) = (found.Latitude, found.Longitude, found.Name);
        }
        else
        {
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "Say a place, a vehicle, or a point to measure from.");
        }

        var limit = AiToolArgs.Int(args, "limit", 5, 1, 10);
        var zone = await clock.ZoneAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var stale = AiVehicleStatus.StaleMinutes(gpsSettings);

        var nearest = all
            .Where(v => v.VehicleId != excludeId && v.Latitude is not null && v.Longitude is not null
                        && !(v.Latitude == 0 && v.Longitude == 0))
            .Select(v => new { v, km = GpsGeoHelper.HaversineKm(lat, lng, v.Latitude!.Value, v.Longitude!.Value) })
            .OrderBy(x => x.km)
            .Take(limit)
            .ToList();

        foreach (var n in nearest.Take(3))
            tracker.Add(n.v.VehicleId);

        return new AiToolExecutionResult(Name, true,
            nearest.Count == 0 ? "No vehicle has a known position." : $"Nearest to {origin}: {nearest[0].v.RegistrationNumber}, {nearest[0].km:0.#} km.",
            new
            {
                origin,
                distance = "straight-line km from the last known position",
                vehicles = nearest.Select(n => new
                {
                    vehicleId = n.v.VehicleId,
                    plate = n.v.RegistrationNumber,
                    name = n.v.VehicleName,
                    km = Math.Round(n.km, 1),
                    status = AiVehicleStatus.Of(n.v, now, stale),
                    lastUpdate = AiToolClock.Local(n.v.LastUpdated, zone),
                    lastUpdateAgo = AiToolClock.Ago(n.v.LastUpdated, now),
                    address = n.v.Address,
                    driver = n.v.DriverName
                })
            });
    }
}

/// <summary>
/// Register a new GPS tracker in SheikhGo ERP and Traccar (no auto-populated defaults). Shows a plan
/// first; the tracker is created only when the user approves. Super Admin may target another company.
/// </summary>
public sealed class RegisterTrackerTool(
    IMediator mediator,
    IDbConnectionFactory dbFactory,
    IAiVehicleResolver vehicleResolver,
    AiTurnVehicleTracker tracker,
    AiTurnSuggestedPrompts suggestedPrompts,
    AiTurnGuidedFlow? guided = null) : IAiCallableTool
{
    private static readonly Regex ImeiRegex = new(@"^\d{15}$", RegexOptions.Compiled);

    public string Name => "register_tracker";
    public string Description =>
        "Step 4 of guided tracker onboarding: register a GPS tracker in SheikhGo ERP and Traccar. Shows a plan the user must approve first. " +
        "NEVER auto-populate or guess name, model, or category — ask the user to select/provide them explicitly if missing. " +
        "companyId is only for Super Admins; other users always register in their own company.";
    public string RequiredPermission => GpsPermissions.DeviceManage;
    public bool TakesVehicle => false;
    public bool RequiresVehicle => false;
    public bool IsWrite => true;
    public bool AcceptsTargetCompany => true;
    public object ParametersSchema => GpsToolSchemas.Object(new()
    {
        ["companyId"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Super Admin only: selected company (tenant) ID from onboarding_list_companies." },
        ["imei"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "15-digit IMEI number from the tracker label." },
        ["name"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Tracker display name provided by the user (e.g. 'Jimi VG03 #12')." },
        ["model"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Tracker model selected by the user: jimi_vg03, jimi_gt06, jimi_ev26r, teltonika_fmb920, teltonika_fmb140, teltonika_fmb001, teltonika_fmc001, concox_gt06n, queclink_gv75." },
        ["category"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Vehicle category selected by the user: car, truck, bus, motorcycle, trailer, asset." },
        ["vehicleId"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Optional vehicle ID to install the tracker on." },
        ["vehicle"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional vehicle plate or name if vehicleId was not passed." },
        ["driverId"] = new Dictionary<string, object> { ["type"] = "integer", ["description"] = "Optional driver ID to assign." },
        ["phone"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Optional SIM phone number installed in the tracker." },
        ["supportsEngineCutoff"] = new Dictionary<string, object> { ["type"] = "boolean", ["description"] = "Optional: true if a remote engine cutoff relay is wired." },
        ["relayOutput"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Relay output if supportsEngineCutoff is true (e.g. OUT1)." }
    }, "imei", "name", "model", "category");

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, IReadOnlyDictionary<string, object?> args, CancellationToken cancellationToken = default)
    {
        var companyId = OnboardingCompany.Resolve(context, args);
        if (companyId <= 0)
        {
            return new AiToolExecutionResult(Name, false, string.Empty,
                Error: "Company ID is required. Run onboarding_list_companies first so the user can select a company.");
        }

        var rawImei = AiToolArgs.Text(args, "imei") ?? AiToolArgs.Text(args, "uniqueId");
        var imei = Regex.Replace(rawImei ?? string.Empty, @"[\s-]+", string.Empty);
        if (!ImeiRegex.IsMatch(imei))
            return new AiToolExecutionResult(Name, false, string.Empty,
                Error: "IMEI must be exactly 15 digits. Ask the user to enter the 15-digit IMEI number.");

        var name = AiToolArgs.Text(args, "name");
        if (string.IsNullOrWhiteSpace(name))
        {
            return new AiToolExecutionResult(Name, false, string.Empty,
                Error: "Tracker name is required. Ask the user what name to give this tracker (never auto-generate).");
        }

        var rawModel = AiToolArgs.Text(args, "model");
        if (string.IsNullOrWhiteSpace(rawModel))
        {
            suggestedPrompts.Set(["Model: jimi_vg03", "Model: jimi_gt06", "Model: teltonika_fmb920", "Model: concox_gt06n"]);
            guided?.SetChoices(TrackerOnboardingFlow.ModelChoices());
            guided?.SetTask(TrackerOnboardingFlow.At(TrackerOnboardingFlow.Tracker));
            return new AiToolExecutionResult(Name, false, string.Empty,
                Error: "Tracker model is required. Ask the user to select a model (e.g. jimi_vg03, jimi_gt06, teltonika_fmb920, concox_gt06n).");
        }

        var modelKey = ResolveModelKey(rawModel);
        if (modelKey is null)
        {
            suggestedPrompts.Set(["Model: jimi_vg03", "Model: jimi_gt06", "Model: teltonika_fmb920", "Model: concox_gt06n"]);
            guided?.SetChoices(TrackerOnboardingFlow.ModelChoices());
            guided?.SetTask(TrackerOnboardingFlow.At(TrackerOnboardingFlow.Tracker));
            var valid = string.Join(", ", TrackerCatalog.Models.Keys);
            return new AiToolExecutionResult(Name, false, string.Empty,
                Error: $"Unknown tracker model '{rawModel}'. Ask the user to pick one of: {valid}.");
        }

        var rawCategory = AiToolArgs.Text(args, "category");
        if (string.IsNullOrWhiteSpace(rawCategory))
        {
            suggestedPrompts.Set(["Category: car", "Category: truck", "Category: bus", "Category: motorcycle"]);
            guided?.SetChoices(TrackerOnboardingFlow.CategoryChoices());
            guided?.SetTask(TrackerOnboardingFlow.At(TrackerOnboardingFlow.Tracker));
            return new AiToolExecutionResult(Name, false, string.Empty,
                Error: "Vehicle category is required. Ask the user to select one: car, truck, bus, motorcycle, trailer, or asset.");
        }

        var category = rawCategory.Trim().ToLowerInvariant();
        if (!TrackerCatalog.ValidCategories.Contains(category))
        {
            suggestedPrompts.Set(["Category: car", "Category: truck", "Category: bus", "Category: motorcycle"]);
            guided?.SetChoices(TrackerOnboardingFlow.CategoryChoices());
            guided?.SetTask(TrackerOnboardingFlow.At(TrackerOnboardingFlow.Tracker));
            return new AiToolExecutionResult(Name, false, string.Empty,
                Error: $"Invalid category '{category}'. Ask the user to choose: car, truck, bus, motorcycle, trailer, asset.");
        }

        int? vehicleId = args.ContainsKey("vehicleId") ? AiToolArgs.Int(args, "vehicleId", 0, 0, int.MaxValue) : null;
        if (vehicleId is <= 0) vehicleId = null;

        var vehicleText = AiToolArgs.Text(args, "vehicle");
        if (vehicleId is null && !string.IsNullOrWhiteSpace(vehicleText))
        {
            var matches = await vehicleResolver.ResolveAsync(vehicleText, companyId, cancellationToken);
            if (matches.Count == 0)
                return new AiToolExecutionResult(Name, false, string.Empty,
                    Error: $"No vehicle matches '{vehicleText}' in company {companyId}. Ask the user to check the plate.");
            if (matches.Count > 1)
                return new AiToolExecutionResult(Name, false, string.Empty,
                    Error: $"Multiple vehicles match '{vehicleText}': {string.Join(", ", matches.Select(m => m.Plate ?? m.Name))}. Ask which one to assign.");
            vehicleId = matches[0].VehicleId;
        }
        if (vehicleId.HasValue)
            tracker.Add(vehicleId.Value);

        int? driverId = args.ContainsKey("driverId") ? AiToolArgs.Int(args, "driverId", 0, 0, int.MaxValue) : null;
        if (driverId is <= 0) driverId = null;

        var supportsCutoff = args.TryGetValue("supportsEngineCutoff", out var cutoffObj)
            && cutoffObj is bool b && b;
        var relayOutput = supportsCutoff
            ? (AiToolArgs.Text(args, "relayOutput") ?? "OUT1")
            : null;

        var dto = new RegisterTrackerDto(
            Name: name.Trim(),
            UniqueId: imei,
            Category: category,
            TrackerModelId: 0,
            TrackerModelKey: modelKey,
            Phone: AiToolArgs.Text(args, "phone"),
            VehicleId: vehicleId,
            DriverId: driverId,
            SupportsEngineCutoff: supportsCutoff,
            RelayOutput: relayOutput,
            TargetTenantId: companyId);

        if (!context.ConfirmWrite)
        {
            // Plan first: nothing is written to SheikhGo or Traccar until the user approves.
            var companyName = await OnboardingCompany.NameAsync(dbFactory, companyId, cancellationToken);
            if (companyName is null)
                return new AiToolExecutionResult(Name, false, string.Empty, Error: $"Company {companyId} was not found.");

            var modelLabel = TrackerCatalog.Models.TryGetValue(modelKey, out var info) ? info.Label : modelKey;
            var plan = $"Register tracker **{dto.Name}** (IMEI {dto.UniqueId}, {modelLabel}, {category}) in **{companyName}**" +
                       (vehicleId is int v ? $", installed on vehicle #{v}" : ", not linked to a vehicle yet") +
                       (driverId is int dr ? $", driver #{dr}" : "") +
                       (supportsCutoff ? $", engine cutoff on {relayOutput}" : "") +
                       ". It is created in SheikhGo and Traccar on approval.";
            guided?.SetTask(TrackerOnboardingFlow.At(TrackerOnboardingFlow.Tracker));
            return new AiToolExecutionResult(Name, true, plan, new
            {
                companyId,
                imei = dto.UniqueId,
                name = dto.Name,
                model = modelKey,
                category,
                vehicleId,
                driverId,
                phone = dto.Phone,
                supportsEngineCutoff = supportsCutoff,
                relayOutput
            }, PendingConfirmation: true);
        }

        var response = await mediator.Send(new RegisterTrackerCommand(dto), cancellationToken);
        if (!response.Success || response.Data is null)
            return new AiToolExecutionResult(Name, false, string.Empty,
                Error: response.Message ?? "Tracker registration failed.");

        var d = response.Data;
        using var connection = dbFactory.CreateConnection();
        var statusRow = await connection.QueryFirstOrDefaultAsync<(bool IsActive, bool Disabled, bool IsOnline, string? CompanyName, string? DriverName)>(
            new Dapper.CommandDefinition("""
                SELECT g.IsActive, g.Disabled,
                       CASE WHEN g.LastSeenAt IS NOT NULL AND g.LastSeenAt > DATEADD(minute, -30, GETUTCDATE())
                            THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsOnline,
                       t.Name AS CompanyName, dr.FullName AS DriverName
                FROM GpsDevices g
                LEFT JOIN Tenants t ON t.Id = g.TenantId
                LEFT JOIN Drivers dr ON dr.Id = g.DriverId
                WHERE g.Id = @Id
                """, new { d.Id }, cancellationToken: cancellationToken));

        var activeStatus = statusRow.IsActive && !statusRow.Disabled ? "Active" : "Deactivated";
        var connectionStatus = statusRow.IsOnline ? "Online" : d.StatusMessage;

        suggestedPrompts.Set([
            $"Check tracker status for {d.UniqueId}",
            "Register another tracker"
        ]);
        guided?.SetTask(TrackerOnboardingFlow.At(null, new Dictionary<string, string>
        {
            [TrackerOnboardingFlow.Company] = statusRow.CompanyName ?? $"Company {companyId}",
            [TrackerOnboardingFlow.Tracker] = d.Name
        }));

        var summary = $"Tracker '{d.Name}' (IMEI {d.UniqueId}, protocol {d.ProtocolLabel}) registered for {statusRow.CompanyName ?? $"Company {companyId}"}. Status: {activeStatus} · {connectionStatus}.";
        return new AiToolExecutionResult(Name, true, summary, new
        {
            registered = true,
            id = d.Id,
            companyId,
            company = statusRow.CompanyName,
            name = d.Name,
            imei = d.UniqueId,
            modelKey,
            category,
            protocol = d.ProtocolLabel,
            traccarDeviceId = d.TraccarDeviceId,
            vehicle = d.VehicleName,
            plate = d.PlateNumber,
            driver = statusRow.DriverName,
            activeStatus,
            connectionStatus,
            status = d.StatusMessage
        });
    }

    internal static string? ResolveModelKey(string? rawModel)
    {
        if (string.IsNullOrWhiteSpace(rawModel))
            return null;

        var needle = rawModel.Trim();
        if (TrackerCatalog.Models.ContainsKey(needle))
            return needle.ToLowerInvariant();

        var normalized = Regex.Replace(needle.ToLowerInvariant(), @"[\s-]+", "_");
        if (TrackerCatalog.Models.ContainsKey(normalized))
            return normalized;

        foreach (var (key, info) in TrackerCatalog.Models)
        {
            if (info.Label.Equals(needle, StringComparison.OrdinalIgnoreCase)
                || info.Label.Contains(needle, StringComparison.OrdinalIgnoreCase)
                || key.Contains(normalized, StringComparison.OrdinalIgnoreCase))
            {
                return key;
            }
        }

        return null;
    }
}
