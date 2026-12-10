using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Assignments;
using SheikhTravelSystem.Application.Features.Drivers.Queries;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

/// <summary>What an "assign vehicle to driver" chat message asked for, before any lookup.</summary>
public sealed record AssignVehicleRequest(string? VehicleText, int? VehicleId, string? DriverText, int? DriverId);

/// <summary>
/// Reads "Assign DPT897 to Ahmed", "Assign driver Ahmed to DPT897", "Assign DPT897 to its company driver",
/// "DPT897 ko Ahmed ko assign karo" and the chip text "Assign vehicle #8084 to driver #12".
/// Words like "its company driver" mean no driver was named.
/// </summary>
public static class AssignVehicleRequestParser
{
    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex AssignWord = new(@"\b(?:re)?assign\b", Opts);
    private static readonly Regex DriverFirst = new(@"\b(?:re)?assign\s+(?:the\s+)?driver\s+(?<driver>.+?)\s+to\s+(?<vehicle>.+)$", Opts);
    private static readonly Regex VehicleFirst = new(@"\b(?:re)?assign\s+(?<vehicle>.+?)\s+to\s+(?<driver>.+)$", Opts);
    private static readonly Regex RomanUrdu = new(@"^(?<vehicle>.+?)\s+ko\s+(?<driver>.+?)\s+(?:ko\s+)?(?:re)?assign\b", Opts);
    private static readonly Regex ExplicitId = new(@"(?:\bid\s*:?\s*|#)(?<id>\d+)\b", Opts);
    private static readonly Regex DriverIdAnywhere = new(@"\bdriver\s+(?:id\s*:?\s*|#)?(?<id>\d+)\b", Opts);
    private static readonly Regex PlateLike = new(@"\b[A-Za-z]{1,4}(?:[-\s]?\d{2,4}){1,2}\b", Opts);
    private static readonly Regex LeadingVehicleWords = new(@"^(?:(?:the|vehicle|car|truck|bus|van|plate|number|no\.?)\s+)+", Opts);
    private static readonly Regex TrailingNoise = new(@"(?:\s+(?:please|pls|plz|now|karo|kar\s+do|kardo|kar\s+dein))+\s*$|[\s.!?,;:]+$", Opts);

    /// <summary>Words that say "some driver" without naming one.</summary>
    private static readonly HashSet<string> NoNameWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "its", "it's", "the", "a", "an", "any", "our", "their", "his", "her", "my", "this", "that",
        "company", "company's", "companys", "own", "available", "free", "driver", "drivers", "one", "some",
        "of", "with", "ka", "ki", "ke", "wala", "wale", "ko"
    };

    public static bool IsAssignRequest(string? message) => AssignWord.IsMatch(message ?? string.Empty);

    public static AssignVehicleRequest Parse(string? message)
    {
        var text = (message ?? string.Empty).Trim();
        string? vehiclePart = null;
        string? driverPart = null;

        var m = DriverFirst.Match(text);
        if (!m.Success) m = VehicleFirst.Match(text);
        if (!m.Success) m = RomanUrdu.Match(text);
        if (m.Success)
        {
            vehiclePart = m.Groups["vehicle"].Value;
            driverPart = m.Groups["driver"].Value;
        }

        if (vehiclePart is null)
        {
            // "assign DPT897" / "assign driver 12 DPT897": no "to" — take a plate-looking token.
            var plates = PlateLike.Matches(ExplicitId.Replace(text, " ")).Where(p => !IsWordOnly(p.Value)).ToList();
            vehiclePart = plates.Count > 0 ? plates[^1].Value : null;
            var did = DriverIdAnywhere.Match(text);
            driverPart = did.Success ? "#" + did.Groups["id"].Value : null;
        }

        var (vehicleText, vehicleId) = CleanVehicle(vehiclePart);
        var (driverText, driverId) = CleanDriver(driverPart);

        // "Assign Ahmed to DPT897": the plate ended up on the driver side.
        if (vehicleId is null && driverId is null && vehicleText is not null && driverText is not null
            && !vehicleText.Any(char.IsDigit) && PlateLike.IsMatch(driverText))
        {
            (vehicleText, driverText) = (driverText, vehicleText);
        }

        return new AssignVehicleRequest(vehicleText, vehicleId, driverText, driverId);
    }

    private static (string? Text, int? Id) CleanVehicle(string? part)
    {
        var v = TrailingNoise.Replace((part ?? string.Empty).Trim(), string.Empty).Trim();
        v = LeadingVehicleWords.Replace(v, string.Empty).Trim();
        if (v.Length == 0) return (null, null);

        var id = ExplicitId.Match(v);
        if (id.Success && int.TryParse(id.Groups["id"].Value, out var vid) && vid > 0)
            return (null, vid);
        return (v, null);
    }

    private static (string? Text, int? Id) CleanDriver(string? part)
    {
        var d = (part ?? string.Empty).Trim();
        for (var i = 0; i < 3; i++)
            d = TrailingNoise.Replace(d, string.Empty).Trim();
        if (d.Length == 0) return (null, null);

        var id = ExplicitId.Match(d);
        if (id.Success && int.TryParse(id.Groups["id"].Value, out var did) && did > 0)
            return (null, did);
        if (int.TryParse(d, out var bare) && bare > 0)
            return (null, bare);
        var driverNumber = DriverIdAnywhere.Match(d);
        if (driverNumber.Success && int.TryParse(driverNumber.Groups["id"].Value, out var dn) && dn > 0)
            return (null, dn);

        var words = d.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !NoNameWords.Contains(w.Trim('\'', '"', ',', '.')))
            .ToList();
        return words.Count == 0 ? (null, null) : (string.Join(' ', words), null);
    }

    private static bool IsWordOnly(string value) => !value.Any(char.IsDigit);
}

/// <summary>
/// Write tool: assign a vehicle to a driver (a Permanent fleet assignment), same command and
/// checks as Fleet → Assignments → New. Shows a plan first; nothing is written until the user approves.
/// Vehicle and driver are looked up only in the company the user is working in.
/// </summary>
public sealed class AssignVehicleToDriverTool(
    IMediator mediator,
    IAiVehicleResolver vehicleResolver,
    ICurrentUserService currentUser,
    ITenantContext tenantContext,
    AiTurnGuidedFlow? guided = null) : IAiTool
{
    public const string ToolName = "AssignVehicleToDriver";
    public const string AssignmentType = "Permanent";
    private const int MaxListed = 12;

    public string Name => ToolName;
    public string Description => "Assigns a vehicle to a driver (permanent fleet assignment). Requires confirmation before write.";
    public string Kind => "write";
    public bool RequiresConfirmation => true;

    /// <summary>Picked by the engine's assign-request routing, never by keyword.</summary>
    public IReadOnlyList<string> TriggerKeywords { get; } = [];

    private sealed record DriverOption(int Id, string FullName, string? Code, string? AssignedPlate);

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken cancellationToken = default)
    {
        if (tenantContext.TenantId != context.TenantId)
            return Refuse(context, "This chat is pointed at a different company from the one you are working in. Switch to that company in the header first, then ask again.");

        if (!currentUser.HasPermission(DriverPermissions.DriverAssign))
            return Refuse(context, "You don't have permission to assign vehicles to drivers (Driver.Assign). Ask an administrator, or use Fleet → Assignments.");

        return context.ConfirmWrite
            ? await ApplyAsync(args, cancellationToken)
            : await PlanAsync(context, args, cancellationToken);
    }

    private AiToolExecutionResult Refuse(AiToolExecutionContext context, string message)
        => context.ConfirmWrite
            ? new AiToolExecutionResult(Name, false, string.Empty, Error: message)
            : new AiToolExecutionResult(Name, true, message);

    private async Task<AiToolExecutionResult> PlanAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken ct)
    {
        var request = ReadRequest(args);
        var driverPhrase = request.DriverId is int askedId ? $"driver #{askedId}"
            : request.DriverText is { } dt ? dt : "a driver";

        // Vehicle
        if (request.VehicleId is null && string.IsNullOrWhiteSpace(request.VehicleText))
            return Answer("Which vehicle? Write its plate, for example: \"Assign DPT897 to Ahmed\".");

        var vehicleQuery = request.VehicleId?.ToString() ?? request.VehicleText!;
        var vehicles = await vehicleResolver.ResolveAsync(vehicleQuery, context.TenantId, ct);
        if (vehicles.Count == 0)
            return Answer($"I couldn't find vehicle \"{request.VehicleText ?? "#" + request.VehicleId}\" in this company. Check the plate and try again.");

        if (vehicles.Count > 1)
        {
            guided?.SetChoices(vehicles.Select(v => new AiChoiceDto(
                v.Plate ?? $"Vehicle #{v.VehicleId}", v.Name, $"Assign vehicle #{v.VehicleId} to {driverPhrase}")));
            var sb = new StringBuilder($"More than one vehicle matches \"{vehicleQuery}\". Which one?");
            foreach (var v in vehicles)
                sb.Append($"\n• {VehicleLabel(v)} — reply \"Assign vehicle #{v.VehicleId} to {driverPhrase}\"");
            return Answer(sb.ToString());
        }

        var vehicle = vehicles[0];
        var vehicleLabel = VehicleLabel(vehicle);

        // Driver
        var drivers = await FindDriversAsync(request, ct);
        if (drivers.Count == 0)
        {
            return Answer(request.DriverId is int missingId
                ? $"I couldn't find an active driver #{missingId} in this company."
                : request.DriverText is { } name
                    ? $"I couldn't find an active driver named \"{name}\" in this company."
                    : "This company has no active drivers. Add one under Drivers first.");
        }

        if (drivers.Count > 1)
        {
            var listed = drivers
                .OrderBy(d => d.AssignedPlate is null ? 0 : 1)
                .ThenBy(d => d.FullName, StringComparer.OrdinalIgnoreCase)
                .Take(MaxListed)
                .ToList();
            guided?.SetChoices(listed.Select(d => new AiChoiceDto(
                d.FullName, DriverDetail(d), $"Assign vehicle #{vehicle.VehicleId} to driver #{d.Id}")));

            var sb = new StringBuilder(request.DriverText is { } name
                ? $"More than one driver matches \"{name}\". Which one should get {vehicleLabel}?"
                : $"Which driver should get {vehicleLabel}?");
            foreach (var d in listed)
                sb.Append($"\n• {d.FullName} (ID {d.Id}) — {DriverDetail(d)}");
            if (drivers.Count > listed.Count)
                sb.Append($"\n…and {drivers.Count - listed.Count} more. Type the driver's name to narrow it down.");
            sb.Append($"\n\nTap a driver, or reply \"Assign vehicle #{vehicle.VehicleId} to driver #<ID>\".");
            return Answer(sb.ToString());
        }

        var driver = drivers[0];

        // Same checks as the Assignments screen.
        var check = await mediator.Send(new ValidateAssignmentQuery(new ValidateAssignmentRequest(
            vehicle.VehicleId, driver.Id, DateTime.UtcNow, AssignmentType)), ct);
        if (!check.Success || check.Data is null)
            return Answer($"I couldn't check this assignment: {check.Message}");

        var errors = check.Data.Issues.Where(i => i.Severity == "Error").Select(i => i.Message).ToList();
        if (!check.Data.CanProceed || errors.Count > 0)
        {
            return Answer($"I can't assign {vehicleLabel} to {driver.FullName}:\n" +
                          string.Join("\n", errors.Select(e => "• " + e)));
        }

        var plan = new StringBuilder(
            $"Assign **{vehicleLabel}** to **{driver.FullName}** as a permanent assignment, starting now.");
        var warnings = check.Data.Issues.Where(i => i.Severity != "Error").Select(i => i.Message).ToList();
        if (warnings.Count > 0)
        {
            plan.Append("\nPlease note:");
            foreach (var w in warnings) plan.Append("\n• " + w);
        }
        plan.Append("\n\nApprove to apply, or reply **CONFIRM**.");

        return new AiToolExecutionResult(
            Name,
            true,
            plan.ToString(),
            new { vehicleId = vehicle.VehicleId, driverId = driver.Id, vehicleLabel, driverName = driver.FullName },
            PendingConfirmation: true);
    }

    private async Task<AiToolExecutionResult> ApplyAsync(JsonElement? args, CancellationToken ct)
    {
        int? vehicleId = null, driverId = null;
        string? vehicleLabel = null, driverName = null;
        if (args is { ValueKind: JsonValueKind.Object } el)
        {
            if (el.TryGetProperty("vehicleId", out var v) && v.TryGetInt32(out var vi)) vehicleId = vi;
            if (el.TryGetProperty("driverId", out var d) && d.TryGetInt32(out var di)) driverId = di;
            if (el.TryGetProperty("vehicleLabel", out var vl) && vl.ValueKind == JsonValueKind.String) vehicleLabel = vl.GetString();
            if (el.TryGetProperty("driverName", out var dn) && dn.ValueKind == JsonValueKind.String) driverName = dn.GetString();
        }

        if (vehicleId is null or <= 0 || driverId is null or <= 0)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "The plan is missing the vehicle or the driver. Please ask again.");

        try
        {
            var response = await mediator.Send(new CreateAssignmentCommand(new CreateAssignmentRequest(
                vehicleId.Value,
                driverId.Value,
                AssignmentType,
                DateTime.UtcNow,
                EndDate: null,
                Purpose: null,
                PickupLocation: null,
                DropLocation: null,
                OdometerStart: null,
                Reason: "Assigned from the SheikhGo AI assistant.",
                Notes: null)), ct);

            if (!response.Success)
                return new AiToolExecutionResult(Name, false, string.Empty, Error: response.Message);

            return new AiToolExecutionResult(
                Name,
                true,
                $"Assigned {vehicleLabel ?? $"vehicle #{vehicleId}"} to {driverName ?? $"driver #{driverId}"}. You can see it under Fleet → Assignments.",
                new { assignmentId = response.Data, vehicleId, driverId });
        }
        catch (Exception ex) when (ex is ConflictException or NotFoundException)
        {
            return new AiToolExecutionResult(Name, false, string.Empty, Error: ex.Message);
        }
    }

    private async Task<IReadOnlyList<DriverOption>> FindDriversAsync(AssignVehicleRequest request, CancellationToken ct)
    {
        if (request.DriverId is int id)
        {
            try
            {
                var one = await mediator.Send(new GetDriverByIdQuery(id), ct);
                return one is { Success: true, Data: { IsActive: true } d }
                    ? [new DriverOption(d.Id, d.FullName, d.DriverCode, d.AssignedVehicleRegistration)]
                    : [];
            }
            catch (NotFoundException)
            {
                return [];
            }
        }

        var page = await mediator.Send(new GetDriversQuery(Page: 1, PageSize: 50, Q: request.DriverText), ct);
        if (!page.Success || page.Data is null)
            return [];

        var active = page.Data.Items
            .Where(d => d.IsActive)
            .Select(d => new DriverOption(d.Id, d.FullName, d.DriverCode, d.AssignedVehicleRegistration))
            .ToList();

        // "Ahmed Khan" when "Ahmed Khan" and "Ahmed Khan Jr" both match: the exact name wins.
        if (request.DriverText is { } name && active.Count > 1)
        {
            var exact = active.Where(d => string.Equals(d.FullName.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (exact.Count == 1) return exact;
        }

        return active;
    }

    private static AssignVehicleRequest ReadRequest(JsonElement? args)
    {
        if (args is not { ValueKind: JsonValueKind.Object } el)
            return new AssignVehicleRequest(null, null, null, null);

        static string? Str(JsonElement e, string name)
            => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        static int? Int(JsonElement e, string name)
            => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var i) ? i : null;

        return new AssignVehicleRequest(Str(el, "vehicleText"), Int(el, "vehicleId"), Str(el, "driverText"), Int(el, "driverId"));
    }

    private AiToolExecutionResult Answer(string text) => new(Name, true, text);

    private static string VehicleLabel(AiResolvedVehicle v)
    {
        var plate = string.IsNullOrWhiteSpace(v.Plate) ? $"vehicle #{v.VehicleId}" : v.Plate.Trim();
        return string.IsNullOrWhiteSpace(v.Name) || string.Equals(v.Name.Trim(), plate, StringComparison.OrdinalIgnoreCase)
            ? plate
            : $"{plate} ({v.Name.Trim()})";
    }

    private static string DriverDetail(DriverOption d)
    {
        var where = d.AssignedPlate is null ? "free" : $"now on {d.AssignedPlate}";
        return string.IsNullOrWhiteSpace(d.Code) ? where : $"{d.Code} · {where}";
    }
}
