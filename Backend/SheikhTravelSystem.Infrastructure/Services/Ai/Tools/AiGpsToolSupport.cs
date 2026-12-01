using System.Globalization;
using MediatR;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Vehicles.Queries;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

/// <summary>
/// Scoped per request: the vehicles one AI turn looked up, and the period it asked about.
/// Filled by the backend tool router and the MCP bridge; read by <see cref="AiAnswerCardBuilder"/>.
/// </summary>
public sealed class AiTurnVehicleTracker
{
    private readonly List<int> _vehicleIds = [];

    public IReadOnlyList<int> VehicleIds => _vehicleIds;
    public DateTime? RangeFromUtc { get; private set; }
    public DateTime? RangeToUtc { get; private set; }

    public void Add(int vehicleId)
    {
        if (vehicleId > 0 && !_vehicleIds.Contains(vehicleId))
            _vehicleIds.Add(vehicleId);
    }

    public void SetRange(DateTime fromUtc, DateTime toUtc)
    {
        RangeFromUtc = fromUtc;
        RangeToUtc = toUtc;
    }
}

/// <summary>
/// The caller's live fleet roster (tenant from the login, filtered by the user's data scope),
/// loaded at most once per request. It doubles as the "may this user see vehicle X" check.
/// </summary>
public sealed class AiFleetSnapshot(IMediator mediator)
{
    private IReadOnlyList<GpsLiveFleetVehicleDto>? _fleet;

    public async Task<IReadOnlyList<GpsLiveFleetVehicleDto>> GetAsync(CancellationToken cancellationToken)
    {
        if (_fleet is not null)
            return _fleet;

        var response = await mediator.Send(new GetGpsLiveFleetQuery(), cancellationToken);
        _fleet = response.Success && response.Data is not null
            ? response.Data
            : [];
        return _fleet;
    }

    public async Task<GpsLiveFleetVehicleDto?> FindAsync(int vehicleId, CancellationToken cancellationToken)
        => (await GetAsync(cancellationToken)).FirstOrDefault(v => v.VehicleId == vehicleId);

    /// <summary>
    /// "Toyota Hiace 2022" for a vehicle on the caller's roster; null when the vehicle has none of
    /// make, model or year. The vehicle query takes the tenant from the login (no tenant passed).
    /// </summary>
    public async Task<string?> ModelLabelAsync(int vehicleId, CancellationToken cancellationToken)
    {
        if (await FindAsync(vehicleId, cancellationToken) is null)
            return null;
        try
        {
            var response = await mediator.Send(new GetVehicleByIdQuery(vehicleId), cancellationToken);
            return response is { Success: true, Data: { } v } ? ModelLabel(v.Make, v.Model, v.Year) : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The model line is extra: without it the card still shows.
            return null;
        }
    }

    internal static string? ModelLabel(string? make, string? model, int? year)
    {
        make = make?.Trim();
        model = model?.Trim();
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(make)
            && (string.IsNullOrEmpty(model) || !model.StartsWith(make, StringComparison.OrdinalIgnoreCase)))
            parts.Add(make);
        if (!string.IsNullOrEmpty(model))
            parts.Add(model);
        if (year is > 1900)
            parts.Add(year.Value.ToString(CultureInfo.InvariantCulture));
        return parts.Count == 0 ? null : string.Join(' ', parts);
    }
}

/// <summary>Tenant clock for one request: local day ranges in, local clock strings out.</summary>
public sealed class AiToolClock(
    ITenantContext tenantContext,
    ITenantTimeZoneResolver timeZoneResolver)
{
    private TimeZoneInfo? _zone;

    public async Task<TimeZoneInfo> ZoneAsync(CancellationToken cancellationToken)
    {
        if (_zone is not null)
            return _zone;
        var tenantId = tenantContext.TenantId ?? 0;
        var id = tenantId > 0
            ? await timeZoneResolver.GetTenantTimeZoneIdAsync(tenantId, cancellationToken)
            : timeZoneResolver.DefaultTimeZoneId;
        _zone = TenantTimeZoneHelper.Resolve(id, timeZoneResolver.DefaultTimeZoneId);
        return _zone;
    }

    /// <summary>
    /// Resolves the model's <c>from</c>/<c>to</c> (local dates or date-times) into a UTC range.
    /// Missing values mean "today so far". A bare date for <c>to</c> means the end of that day.
    /// The end is never later than now.
    /// </summary>
    public static (DateTime FromUtc, DateTime ToUtc) ResolveRange(
        string? from, string? to, TimeZoneInfo zone, DateTime utcNow, int maxDays = 31)
    {
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, zone);
        var fromLocal = ParseLocal(from, endOfDay: false) ?? localNow.Date;
        var toLocal = ParseLocal(to, endOfDay: true) ?? (ParseLocal(from, endOfDay: true) is { } fromDayEnd && from!.Trim().Length <= 10
            ? fromDayEnd
            : localNow);

        if (toLocal < fromLocal)
            (fromLocal, toLocal) = (toLocal, fromLocal);
        if ((toLocal - fromLocal).TotalDays > maxDays)
            fromLocal = toLocal.AddDays(-maxDays);

        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fromLocal, DateTimeKind.Unspecified), zone);
        var toUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(toLocal, DateTimeKind.Unspecified), zone);
        if (toUtc > utcNow)
            toUtc = utcNow;
        if (fromUtc >= toUtc)
            fromUtc = toUtc.AddHours(-1);
        return (DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc), DateTime.SpecifyKind(toUtc, DateTimeKind.Utc));
    }

    private static DateTime? ParseLocal(string? value, bool endOfDay)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var text = value.Trim();
        var lower = text.ToLowerInvariant();
        if (lower is "today" or "aaj")
            return null;

        if (DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return endOfDay ? day.Date.AddDays(1).AddSeconds(-1) : day.Date;

        // Offsets / Z are dropped on purpose: the model speaks in the tenant's local clock.
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto))
            return dto.DateTime;
        return null;
    }

    /// <summary>UTC instant → "2026-11-30 16:40" in the tenant zone.</summary>
    public static string Local(DateTime utc, TimeZoneInfo zone)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone)
            .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public static string? Local(DateTime? utc, TimeZoneInfo zone)
        => utc is { } u ? Local(u, zone) : null;

    /// <summary>"5 min", "3 h 20 min", "2 days".</summary>
    public static string Ago(DateTime? utc, DateTime utcNow)
    {
        if (utc is null)
            return "never";
        var span = utcNow - DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc);
        if (span < TimeSpan.Zero)
            span = TimeSpan.Zero;
        if (span.TotalMinutes < 1)
            return "just now";
        if (span.TotalHours < 1)
            return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalDays < 1)
            return span.Minutes == 0 ? $"{(int)span.TotalHours} h ago" : $"{(int)span.TotalHours} h {span.Minutes} min ago";
        return $"{(int)span.TotalDays} day{((int)span.TotalDays == 1 ? "" : "s")} ago";
    }
}

/// <summary>One status vocabulary for tools and cards, from <see cref="GpsFleetStatusBuckets"/>.</summary>
public static class AiVehicleStatus
{
    public const string Moving = "Moving";
    public const string Idle = "Idle";
    public const string Parked = "Parked";
    public const string Offline = "Offline";
    public const string Sos = "SOS";
    public const string Unknown = "Unknown";

    public static string Of(GpsLiveFleetVehicleDto v, DateTime utcNow, int offlineStaleMinutes)
    {
        var bucket = GpsFleetStatusBuckets.Classify(
            v.HasGpsDevice,
            v.LastUpdated is { } lu ? DateTime.SpecifyKind(lu, DateTimeKind.Utc) : null,
            v.Speed,
            v.Ignition,
            v.AlarmType,
            utcNow,
            offlineStaleMinutes <= 0 ? GpsFleetStatusBuckets.DefaultOfflineStaleMinutes : offlineStaleMinutes,
            isGpsValid: v.IsGpsValid);

        return bucket switch
        {
            "moving" => Moving,
            "idle" => Idle,
            "parked" => Parked,
            "sos" => Sos,
            "offline" or "never_seen" => Offline,
            _ => Unknown
        };
    }

    public static int StaleMinutes(IOptions<GpsSettings> settings)
        => settings.Value.OfflineStaleMinutes > 0
            ? settings.Value.OfflineStaleMinutes
            : GpsFleetStatusBuckets.DefaultOfflineStaleMinutes;
}

/// <summary>Reads typed values out of the model's (untrusted) tool arguments.</summary>
public static class AiToolArgs
{
    public static string? Text(IReadOnlyDictionary<string, object?> args, string key)
    {
        if (!args.TryGetValue(key, out var value) || value is null)
            return null;
        var text = value switch
        {
            string s => s,
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString()
        };
        text = text?.Trim();
        return string.IsNullOrEmpty(text) ? null : (text.Length > 200 ? text[..200] : text);
    }

    public static double? Number(IReadOnlyDictionary<string, object?> args, string key)
    {
        if (!args.TryGetValue(key, out var value) || value is null)
            return null;
        return value switch
        {
            double d => d,
            long l => l,
            int i => i,
            decimal m => (double)m,
            string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) => p,
            _ => null
        };
    }

    public static int Int(IReadOnlyDictionary<string, object?> args, string key, int fallback, int min, int max)
    {
        var n = Number(args, key);
        return n is null ? fallback : Math.Clamp((int)Math.Round(n.Value), min, max);
    }
}
