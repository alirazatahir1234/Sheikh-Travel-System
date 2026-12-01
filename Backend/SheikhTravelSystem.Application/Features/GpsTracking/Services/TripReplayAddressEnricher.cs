using SheikhTravelSystem.Application.Features.GpsTracking;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;

namespace SheikhTravelSystem.Application.Features.GpsTracking.Services;

/// <summary>
/// Fills missing / coarse human-readable addresses on replay bundles (first/last playback points and stops).
/// </summary>
public static class TripReplayAddressEnricher
{
    /// <summary>
    /// Geocoder lookups that missed the address cache, allowed per bundle. A miss waits about a
    /// second on the free geocoder's rate limit, so an unbounded week of stops and events ran past
    /// the mobile app's 90s replay timeout. Past the cap an address stays as it came; the
    /// background backfill and later loads fill it in. Endpoints, then the longest stops, go first.
    /// </summary>
    public const int MaxLookupMisses = 12;

    private sealed class LookupBudget(int misses)
    {
        public int MissesLeft { get; private set; } = misses;
        public bool Exhausted => MissesLeft <= 0;
        public void Record(bool fromCache)
        {
            if (!fromCache) MissesLeft--;
        }
    }

    public static async Task<TripReplayBundleDto> EnrichAsync(
        TripReplayBundleDto bundle,
        IReverseGeocodingService geocoder,
        CancellationToken cancellationToken)
    {
        var route = bundle.Route.ToList();
        var playback = bundle.Playback.ToList();
        var stops = bundle.Stops.ToList();
        var events = bundle.Events.ToList();

        // One budget per bundle: cache hits are free, each miss waits on the geocoder's rate limit.
        var budget = new LookupBudget(MaxLookupMisses);
        await EnrichPositionListAsync(route, geocoder, budget, cancellationToken);
        await EnrichPositionListAsync(playback, geocoder, budget, cancellationToken);
        await EnrichStopsAsync(stops, geocoder, budget, cancellationToken);
        await EnrichEventsAsync(events, geocoder, budget, cancellationToken);

        return new TripReplayBundleDto(
            route,
            playback,
            stops,
            events,
            bundle.Summary);
    }

    public static async Task<HistoryReplayBundleDto> EnrichAsync(
        HistoryReplayBundleDto bundle,
        IReverseGeocodingService geocoder,
        CancellationToken cancellationToken)
    {
        var route = bundle.Route.ToList();
        var playback = bundle.Playback.ToList();
        var stops = bundle.Stops.ToList();
        var events = bundle.Events.ToList();

        // One budget per bundle: cache hits are free, each miss waits on the geocoder's rate limit.
        var budget = new LookupBudget(MaxLookupMisses);
        await EnrichPositionListAsync(route, geocoder, budget, cancellationToken);
        await EnrichPositionListAsync(playback, geocoder, budget, cancellationToken);
        await EnrichStopsAsync(stops, geocoder, budget, cancellationToken);
        await EnrichEventsAsync(events, geocoder, budget, cancellationToken);

        return new HistoryReplayBundleDto(
            route,
            playback,
            stops,
            events,
            bundle.Summary,
            bundle.Statistics,
            bundle.MileageKm,
            bundle.Vehicle,
            bundle.DeviceId,
            bundle.DeviceName,
            bundle.From,
            bundle.To,
            bundle.DisplaySummary,
            bundle.Positions is null ? null : bundle.Positions.ToList(),
            bundle.Parking is null ? null : bundle.Parking.ToList());
    }

    /// <summary>
    /// The History replay's naming. The same places as <c>EnrichAsync</c> (route and playback ends, stops,
    /// events), named only from the address cache: a place the cache does not know keeps what it came
    /// with and is queued for a background lookup, so the response never waits for the geocoder.
    /// </summary>
    /// <param name="includeStops">False when the stops were already named (the timeline's standstills).</param>
    public static async Task<TripReplayBundleDto> EnrichFromCacheAsync(
        TripReplayBundleDto bundle,
        IReverseGeocodingService geocoder,
        IGpsAddressLookupQueue queue,
        CancellationToken cancellationToken,
        bool includeStops = true,
        AddressLookupTally? tally = null)
    {
        tally ??= new AddressLookupTally();
        var route = bundle.Route.ToList();
        var playback = bundle.Playback.ToList();
        var stops = bundle.Stops.ToList();
        var events = bundle.Events.ToList();

        async Task<string?> NameAsync(double latitude, double longitude)
        {
            var address = FormatResolvedAddress(
                await geocoder.GetCachedAddressAsync(latitude, longitude, cancellationToken));
            if (address is null)
            {
                queue.Enqueue(latitude, longitude);
                tally.Queued++;
            }
            else
            {
                tally.Named++;
            }
            return address;
        }

        foreach (var positions in new[] { route, playback })
        {
            foreach (var i in new[] { 0, positions.Count - 1 }.Distinct())
            {
                if (i < 0 || i >= positions.Count || !IsCoarseAddress(positions[i].Address)) continue;
                var address = await NameAsync(positions[i].Latitude, positions[i].Longitude);
                if (address is not null) positions[i] = positions[i] with { Address = address };
            }
        }

        if (includeStops)
        {
            for (var i = 0; i < stops.Count; i++)
            {
                if (!IsCoarseAddress(stops[i].Address)) continue;
                var address = await NameAsync(stops[i].Latitude, stops[i].Longitude);
                if (address is not null) stops[i] = stops[i] with { Address = address };
            }
        }

        for (var i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e.Latitude is not { } latitude || e.Longitude is not { } longitude || !IsCoarseAddress(e.Address)) continue;
            var address = await NameAsync(latitude, longitude);
            if (address is not null) events[i] = e with { Address = address };
        }

        return new TripReplayBundleDto(route, playback, stops, events, bundle.Summary);
    }

    /// <summary>
    /// Street/locality first. PlaceName is metadata only when distance-qualified by the geocoder —
    /// do not promote unchecked Nearby POIs into the stored address line.
    /// </summary>
    public static string? FormatResolvedAddress(ReverseGeocodeResult? result)
    {
        if (result is null) return null;

        // Prefer structured street + locality over POI-leading FormattedAddress.
        if (!string.IsNullOrWhiteSpace(result.PrimaryAddress))
        {
            var locality = result.LocalityLine?.Trim();
            return string.IsNullOrWhiteSpace(locality)
                ? result.PrimaryAddress.Trim()
                : $"{result.PrimaryAddress.Trim()}, {locality}";
        }

        if (!string.IsNullOrWhiteSpace(result.Road))
        {
            var bits = new[] { result.Road, result.City, result.State, result.Country }
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!.Trim());
            var rebuilt = string.Join(", ", bits);
            if (!string.IsNullOrWhiteSpace(rebuilt))
                return SanitizeFleetAddress(rebuilt);
        }

        var formatted = SanitizeFleetAddress(result.FormattedAddress);
        if (!string.IsNullOrWhiteSpace(formatted))
        {
            var place = result.PlaceName?.Trim();
            if (!string.IsNullOrWhiteSpace(place)
                && formatted.StartsWith(place, StringComparison.OrdinalIgnoreCase))
            {
                var comma = formatted.IndexOf(',');
                if (comma > 0)
                    formatted = SanitizeFleetAddress(formatted[(comma + 1)..]);
                else
                    formatted = null;
            }
        }

        return formatted;
    }

    /// <summary>
    /// City/region-only, plus-code, legacy "Near {POI}", or POI-only lines that need a street-level refresh.
    /// </summary>
    public static bool IsCoarseAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return true;
        var raw = address.Trim();

        var hasPlusCode = System.Text.RegularExpressions.Regex.IsMatch(
            raw,
            @"\b[23456789CFGHJMPQRVWX]{4,8}\+[23456789CFGHJMPQRVWX]{2,3}\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        // Non-ASCII (Urdu/Arabic) is valid geocoder output — do not force refresh loops.
        if (raw.Any(c => c > 0x7F) && !hasPlusCode)
            return false;

        var lower = raw.ToLowerInvariant();
        if (lower.Contains("tehsil") || lower.Contains("district") || lower.Contains("division"))
            return true;

        if (raw.StartsWith("Near ", StringComparison.OrdinalIgnoreCase))
            return true;

        if (hasPlusCode)
            return true;

        var parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return true;

        static bool LooksLikeRoad(string part)
        {
            var p = part.ToLowerInvariant();
            if (part.Any(char.IsDigit)) return true;
            return p.Contains("road") || p.Contains("street") || p.Contains("avenue")
                || p.Contains("lane") || p.Contains("highway") || p.Contains("bypass")
                || p.Contains("chowk") || p.Contains("boulevard");
        }

        if (parts.Length == 1 && !LooksLikeRoad(parts[0]))
            return true;

        if (!parts.Any(LooksLikeRoad) && !parts.Any(p => p.Any(char.IsDigit)))
            return true;

        return false;
    }

    /// <summary>Strip legacy Near-prefix and plus-code segments from a stored address line.</summary>
    public static string? SanitizeFleetAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        var raw = address.Trim();
        if (raw.StartsWith("Near ", StringComparison.OrdinalIgnoreCase))
        {
            var comma = raw.IndexOf(',');
            raw = comma > 0 ? raw[(comma + 1)..].Trim() : string.Empty;
        }

        var parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => !System.Text.RegularExpressions.Regex.IsMatch(
                p,
                @"\b[23456789CFGHJMPQRVWX]{4,8}\+[23456789CFGHJMPQRVWX]{2,3}\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Where(p => !p.StartsWith("Near ", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (parts.Count == 0) return null;
        var cleaned = string.Join(", ", parts);
        return RemoveDiacritics(cleaned);
    }

    private static string RemoveDiacritics(string text)
    {
        var normalized = text.Normalize(System.Text.NormalizationForm.FormD);
        var chars = normalized.Where(c =>
            System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
            != System.Globalization.UnicodeCategory.NonSpacingMark);
        return new string(chars.ToArray()).Normalize(System.Text.NormalizationForm.FormC);
    }

    private static async Task EnrichStopsAsync(
        List<TripStopDto> stops,
        IReverseGeocodingService geocoder,
        LookupBudget budget,
        CancellationToken cancellationToken)
    {
        // Longest stops first: those are the places a fleet manager actually looks for.
        var order = Enumerable.Range(0, stops.Count)
            .OrderByDescending(k => stops[k].DurationMinutes)
            .ToList();

        foreach (var i in order)
        {
            if (budget.Exhausted) return;
            var s = stops[i];
            if (!IsCoarseAddress(s.Address)) continue;

            var addr = await ResolveAsync(geocoder, s.Latitude, s.Longitude, budget, cancellationToken);
            if (addr is not null)
                stops[i] = s with { Address = addr };
        }
    }

    private static async Task EnrichEventsAsync(
        List<TripEventDto> events,
        IReverseGeocodingService geocoder,
        LookupBudget budget,
        CancellationToken cancellationToken)
    {
        for (var i = 0; i < events.Count; i++)
        {
            if (budget.Exhausted) return;
            var e = events[i];
            if (e.Latitude is null || e.Longitude is null) continue;
            if (!IsCoarseAddress(e.Address)) continue;

            var addr = await ResolveAsync(
                geocoder,
                e.Latitude.Value,
                e.Longitude.Value,
                budget,
                cancellationToken);
            if (addr is not null)
                events[i] = e with { Address = addr };
        }
    }

    private static async Task EnrichPositionListAsync(
        IList<TripReplayPositionDto> positions,
        IReverseGeocodingService geocoder,
        LookupBudget budget,
        CancellationToken cancellationToken)
    {
        if (positions.Count == 0) return;

        var indices = new[] { 0, positions.Count - 1 }.Distinct();
        foreach (var idx in indices)
        {
            if (budget.Exhausted) return;
            if (idx < 0 || idx >= positions.Count) continue;
            var p = positions[idx];
            if (!IsCoarseAddress(p.Address)) continue;
            var addr = await ResolveAsync(
                geocoder,
                p.Latitude,
                p.Longitude,
                budget,
                cancellationToken);
            if (addr is not null)
                positions[idx] = p with { Address = addr };
        }
    }

    private static async Task<string?> ResolveAsync(
        IReverseGeocodingService geocoder,
        double latitude,
        double longitude,
        LookupBudget budget,
        CancellationToken cancellationToken)
    {
        try
        {
            // Background enrich: never bypass cache / never PreferGoogle unless configured.
            var result = await geocoder.GetAddressAsync(
                latitude,
                longitude,
                forceRefresh: false,
                cancellationToken,
                allowGoogle: false);
            budget.Record(result?.FromCache == true);
            return FormatResolvedAddress(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Provider timeout or failure: it cost the wait, so it counts as a miss.
            budget.Record(fromCache: false);
            return null;
        }
    }
}
