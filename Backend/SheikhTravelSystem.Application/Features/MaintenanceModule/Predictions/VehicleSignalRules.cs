using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

/// <summary>One maintenance signal read from a tracker position.</summary>
public sealed record SignalReading(string Signal, decimal? Value, string? Codes);

/// <summary>
/// Which maintenance signals a Traccar position carries. Out-of-range values are dropped (a 0 V or 400 °C reading is a
/// sensor glitch, not a fact). Fault codes are kept only when they look like OBD codes (P/C/B/U + 4 hex digits).
/// </summary>
public static partial class VehicleSignalRules
{
    [GeneratedRegex(@"\b[PCBU][0-9A-F]{4}\b", RegexOptions.IgnoreCase)]
    private static partial Regex ObdCode();

    public static IReadOnlyList<SignalReading> Extract(TraccarPositionAttributes a, bool? ignition)
    {
        var list = new List<SignalReading>();
        if (a.Power is >= 6 and <= 32)
        {
            list.Add(new(SignalNames.PowerVoltage, Math.Round(a.Power.Value, 2), null));
            if (ignition == false) list.Add(new(SignalNames.RestVoltage, Math.Round(a.Power.Value, 2), null));
        }

        if (a.Hours is > 0) list.Add(new(SignalNames.EngineHours, Math.Round(a.Hours.Value / 3_600_000m, 1), null));

        var coolant = a.CoolantTemp ?? Number(a.Io32);
        if (coolant is >= -40 and <= 150) list.Add(new(SignalNames.CoolantTemp, Math.Round(coolant.Value, 1), null));

        var codes = CodesFrom(Text(a.Dtcs)) ?? CodesFrom(Text(a.Io281));
        if (codes is not null) list.Add(new(SignalNames.FaultCodes, null, codes));
        return list;
    }

    /// <summary>Distinct OBD codes, comma separated, or null when there are none.</summary>
    public static string? CodesFrom(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var codes = ObdCode().Matches(text).Select(m => m.Value.ToUpperInvariant()).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
        return codes.Count == 0 ? null : string.Join(",", codes);
    }

    /// <summary>Merges the codes seen today with a new reading's, keeping the column short.</summary>
    public static string MergeCodes(string? existing, string add)
    {
        var all = (existing ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Concat(add.Split(',', StringSplitOptions.RemoveEmptyEntries))
            .Select(c => c.Trim().ToUpperInvariant()).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
        var text = string.Join(",", all);
        return text.Length <= 400 ? text : text[..400];
    }

    private static string? Text(JsonElement? e) => e switch
    {
        { ValueKind: JsonValueKind.String } s => s.GetString(),
        { ValueKind: JsonValueKind.Array } arr => string.Join(",", arr.EnumerateArray().Select(x => x.ToString())),
        _ => null
    };

    private static decimal? Number(JsonElement? e) => e switch
    {
        { ValueKind: JsonValueKind.Number } n when n.TryGetDecimal(out var d) => d,
        { ValueKind: JsonValueKind.String } s when decimal.TryParse(s.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        _ => null
    };
}
