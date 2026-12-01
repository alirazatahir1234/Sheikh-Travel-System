using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

public sealed record AiPlace(string Name, double Latitude, double Longitude, string Source);

/// <summary>
/// Place name → map point for "which vehicle is nearest to X". The company's own geofence names
/// come first (a depot or customer site); then OpenStreetMap search limited to Pakistan, through
/// the same "Nominatim" client the reverse geocoder uses. One call per second, results cached.
/// </summary>
public sealed class AiPlaceSearch(
    IDbConnectionFactory dbFactory,
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache,
    IOptions<GeocodingOptions> options,
    ILogger<AiPlaceSearch> logger)
{
    public const string GeofenceSource = "geofence";
    public const string OpenStreetMapSource = "openstreetmap";

    private static readonly TimeSpan ThrottleInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan HitTtl = TimeSpan.FromDays(30);
    private static readonly TimeSpan MissTtl = TimeSpan.FromHours(6);
    private static readonly object ThrottleLock = new();
    private static DateTime _nextAllowedCallUtc = DateTime.MinValue;

    internal const string GeofenceSql = """
        SELECT TOP 1 g.Name, g.CenterLat AS Latitude, g.CenterLng AS Longitude
        FROM Geofences g
        WHERE g.TenantId = @TenantId AND g.IsDeleted = 0 AND g.IsActive = 1
          AND g.Name LIKE @Like ESCAPE N'\'
        ORDER BY CASE WHEN g.Name = @Raw THEN 0 ELSE 1 END, LEN(g.Name)
        """;

    public async Task<AiPlace?> FindAsync(string query, int tenantId, CancellationToken cancellationToken)
    {
        var raw = (query ?? string.Empty).Trim();
        if (raw.Length < 2 || tenantId <= 0)
            return null;

        using (var connection = dbFactory.CreateConnection())
        {
            var fence = await connection.QueryFirstOrDefaultAsync<GeofenceRow>(new CommandDefinition(
                GeofenceSql,
                new { TenantId = tenantId, Raw = raw, Like = "%" + EscapeLike(raw) + "%" },
                commandTimeout: 5,
                cancellationToken: cancellationToken));
            if (fence is not null)
                return new AiPlace(fence.Name, fence.Latitude, fence.Longitude, GeofenceSource);
        }

        if (!options.Value.Enabled)
            return null;

        var key = "ai-place:" + raw.ToLowerInvariant();
        if (cache.TryGetValue(key, out AiPlace? cached))
            return cached;

        var found = await SearchOpenStreetMapAsync(raw, cancellationToken);
        cache.Set(key, found, found is null ? MissTtl : HitTtl);
        return found;
    }

    private async Task<AiPlace?> SearchOpenStreetMapAsync(string query, CancellationToken cancellationToken)
    {
        TimeSpan wait;
        lock (ThrottleLock)
        {
            wait = _nextAllowedCallUtc - DateTime.UtcNow;
            if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;
            _nextAllowedCallUtc = DateTime.UtcNow.Add(ThrottleInterval) + wait;
        }
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken);

        try
        {
            var client = httpClientFactory.CreateClient("Nominatim");
            var url = "/search?format=jsonv2&limit=1&countrycodes=pk&accept-language=en&q=" + Uri.EscapeDataString(query);
            var results = await client.GetFromJsonAsync<List<NominatimSearchResult>>(url, cancellationToken);
            var top = results?.FirstOrDefault();
            if (top is null
                || !double.TryParse(top.Lat, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
                || !double.TryParse(top.Lon, NumberStyles.Float, CultureInfo.InvariantCulture, out var lng))
                return null;

            var name = string.IsNullOrWhiteSpace(top.DisplayName) ? query : top.DisplayName.Trim();
            if (name.Length > 120)
                name = name[..120];
            return new AiPlace(name, lat, lng, OpenStreetMapSource);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                   && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Place search failed");
            return null;
        }
    }

    private static string EscapeLike(string value)
        => value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[");

    private sealed record GeofenceRow(string Name, double Latitude, double Longitude);

    private sealed class NominatimSearchResult
    {
        [JsonPropertyName("lat")] public string? Lat { get; set; }
        [JsonPropertyName("lon")] public string? Lon { get; set; }
        [JsonPropertyName("display_name")] public string? DisplayName { get; set; }
    }
}
