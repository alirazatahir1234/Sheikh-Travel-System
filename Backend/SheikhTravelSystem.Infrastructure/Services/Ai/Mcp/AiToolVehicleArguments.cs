using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Mcp;

/// <summary>
/// The SheikhGo MCP GPS/fleet tools only take a numeric vehicle id, but users name vehicles by
/// plate ("BWY 217"), name or tracker IMEI. The model used to guess an id from the plate digits
/// (BWY 217 → Id=217). This adds a <c>vehicle</c> text argument to those tools and resolves it
/// to the id here, scoped to the caller's own tenant, before the MCP server is called.
/// </summary>
public static class AiToolVehicleArguments
{
    public const string VehicleArg = "vehicle";

    /// <summary>Tool name → the argument that carries the numeric vehicle id.</summary>
    public static readonly IReadOnlyDictionary<string, string> IdArgByTool =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["get_vehicle"] = "id",
            ["get_vehicle_details"] = "id",
            ["get_live_positions"] = "vehicleId",
            ["get_vehicle_history"] = "vehicleId",
            ["get_gps_trips"] = "vehicleId",
            ["get_geofence_events"] = "vehicleId",
            ["get_geofences"] = "vehicleId",
            ["get_devices"] = "vehicleId",
            ["get_fuel_expenses"] = "vehicleId",
            ["list_fuel_records"] = "vehicleId",
            ["get_maintenance_due"] = "vehicleId",
            ["get_maintenance_reminders"] = "vehicleId",
            ["get_vehicles_on_trips"] = "vehicleId",
            ["list_vehicle_assignments"] = "vehicleId",
        };

    public const string VehicleArgDescription =
        "Vehicle as the user named it: plate (e.g. \"BWY 217\"), name, vehicle code or tracker IMEI. " +
        "Use this whenever the user names a vehicle. Never copy digits from a plate into the numeric id.";

    public static bool TakesVehicle(string toolName) => IdArgByTool.ContainsKey(toolName);

    /// <summary>Shown to the model when the user said "this vehicle" but no vehicle is selected on their screen.</summary>
    public const string NoVehicleSelectedError =
        "Which vehicle? The user said 'this vehicle' but none is selected on their screen. Ask the user for the plate.";

    // "this vehicle", "selected car", "is gaari", "it", "this one" … — a pointer to the screen, not a name.
    private static readonly System.Text.RegularExpressions.Regex VehicleReference = new(
        @"^(?:(?:this|that|the|selected|current|my|is|iss|ye|yeh|yah|wo|woh)\s+(?:(?:selected|current)\s+)?(?:vehicle|car|truck|van|bus|gaari|gari|gadi)|(?:this|that)\s+one|it|selected|current)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    /// <summary>
    /// True when the model passed the user's pointer ("this vehicle") as if it were a plate or name.
    /// Such text must never be looked up as a plate; the vehicle selected on the page is meant instead.
    /// </summary>
    public static bool IsVehicleReference(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var cleaned = System.Text.RegularExpressions.Regex.Replace(
            text.Trim().Trim('\'', '"', '`', '.', '?', '!'), @"\s+", " ");
        return VehicleReference.IsMatch(cleaned);
    }

    /// <summary>Adds the optional <c>vehicle</c> property and makes the numeric id optional.</summary>
    public static void AugmentSchema(string toolName, JsonObject schema)
    {
        if (!IdArgByTool.TryGetValue(toolName, out var idArg))
            return;

        if (schema["properties"] is not JsonObject props)
        {
            props = new JsonObject();
            schema["properties"] = props;
        }

        props[VehicleArg] = new JsonObject
        {
            ["type"] = "string",
            ["description"] = VehicleArgDescription
        };

        if (props[idArg] is JsonObject idProp)
            idProp["description"] = "Internal numeric vehicle id from an earlier tool result. If you only have a plate or name, leave this out and use 'vehicle'.";

        if (schema["required"] is JsonArray required)
        {
            for (var i = required.Count - 1; i >= 0; i--)
            {
                if (string.Equals(required[i]?.GetValue<string>(), idArg, StringComparison.OrdinalIgnoreCase))
                    required.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// Replaces <c>vehicle</c> (or a non-numeric id) with the resolved numeric id.
    /// Returns an error for the model when nothing or more than one vehicle matches; null when fine.
    /// </summary>
    public static async Task<string?> ResolveAsync(
        string toolName,
        IDictionary<string, object?> args,
        int tenantId,
        IAiVehicleResolver resolver,
        CancellationToken cancellationToken,
        int? pageVehicleId = null)
    {
        if (!IdArgByTool.TryGetValue(toolName, out var idArg))
            return null;

        var referenced = false;
        string? query = null;
        if (args.TryGetValue(VehicleArg, out var named))
        {
            args.Remove(VehicleArg);
            query = AsText(named);
            if (IsVehicleReference(query))
            {
                query = null;
                referenced = true;
            }
        }

        if (args.TryGetValue(idArg, out var rawId) && rawId is not null)
        {
            var idText = AsText(rawId);
            if (int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numericId) && numericId > 0)
            {
                // A real id beats a name; keep it as a number for the MCP schema.
                if (string.IsNullOrWhiteSpace(query))
                {
                    args[idArg] = numericId;
                    return null;
                }
                args.Remove(idArg);
            }
            else
            {
                // Model put a plate or name in the numeric field.
                args.Remove(idArg);
                if (string.IsNullOrWhiteSpace(query))
                {
                    if (IsVehicleReference(idText))
                        referenced = true;
                    else
                        query = idText;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            if (!referenced)
                return null;
            if (pageVehicleId is > 0)
            {
                args[idArg] = pageVehicleId.Value;
                return null;
            }
            return NoVehicleSelectedError;
        }

        var matches = await resolver.ResolveAsync(query, tenantId, cancellationToken);
        if (matches.Count == 1)
        {
            args[idArg] = matches[0].VehicleId;
            return null;
        }

        var shown = Truncate(query.Trim(), 60);
        if (matches.Count == 0)
            return $"No vehicle matches '{shown}'. Ask the user to check the plate or name; do not guess an id.";

        var options = string.Join("; ", matches.Select(m =>
            $"vehicleId {m.VehicleId} = {m.Plate ?? "no plate"}{(string.IsNullOrWhiteSpace(m.Name) ? "" : $" ({m.Name})")}"));
        return $"More than one vehicle matches '{shown}': {options}. Ask the user which one they mean.";
    }

    private static string? AsText(object? value) => value switch
    {
        null => null,
        string s => s,
        JsonElement { ValueKind: JsonValueKind.String } e => e.GetString(),
        JsonElement { ValueKind: JsonValueKind.Number } e => e.GetRawText(),
        JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
        JsonElement e => e.GetRawText(),
        JsonNode n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n.ToJsonString(),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()
    };

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..max] + "…";
}
