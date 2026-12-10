using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using MediatR;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Bookings.Commands;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

public sealed class AiToolEngine(
    IEnumerable<IAiTool> tools,
    AiEntityResolver entityResolver,
    ILogger<AiToolEngine> logger) : IAiToolEngine
{
    private readonly IReadOnlyList<IAiTool> _tools = tools.ToList();

    public IReadOnlyList<AiToolDescriptor> ListTools(bool includeWriteTools = true)
        => _tools
            .Where(t => includeWriteTools || t.Kind == "read")
            .Select(t => new AiToolDescriptor(t.Name, t.Description, t.Kind, t.RequiresConfirmation))
            .ToList();

    public async Task<IReadOnlyList<AiToolExecutionResult>> SelectAndExecuteAsync(
        AiToolExecutionContext context,
        string userMessage,
        CancellationToken cancellationToken = default)
    {
        var q = userMessage.Trim().ToLowerInvariant();
        var selected = new List<IAiTool>();

        // An assign request runs only the matching assign action, never unrelated read checks
        // ("Assign DPT897 to its company driver" used to answer with driver risk).
        var assignTool = PickAssignTool(q);
        if (assignTool is not null)
        {
            if (!context.AllowWriteTools || !context.CanExecuteWrite)
                return [new AiToolExecutionResult(assignTool.Name, true, NoWritePermissionAnswer)];
            selected.Add(assignTool);
        }
        else
        {
            foreach (var tool in _tools)
            {
                if (tool.Kind == "write" && !context.AllowWriteTools)
                    continue;

                if (tool.Kind == "write" && !context.CanExecuteWrite)
                    continue;

                if (tool.TriggerKeywords.Any(k => q.Contains(k, StringComparison.OrdinalIgnoreCase)))
                    selected.Add(tool);
            }

            if (selected.Count == 0 && LooksOperational(q))
            {
                var health = _tools.FirstOrDefault(t => t.Name == "GetFleetHealth");
                if (health is not null) selected.Add(health);
            }
        }

        selected = selected.DistinctBy(t => t.Name).Take(4).ToList();

        var results = new List<AiToolExecutionResult>();
        foreach (var tool in selected)
        {
            try
            {
                var args = await BuildArgsForToolAsync(tool.Name, context, userMessage, cancellationToken);
                results.Add(await tool.ExecuteAsync(context, args, cancellationToken));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "AI tool {Tool} failed", tool.Name);
                results.Add(new AiToolExecutionResult(tool.Name, false, string.Empty, Error: ex.Message));
            }
        }

        return results;
    }

    private const string NoWritePermissionAnswer =
        "You don't have permission to make changes from the AI assistant. Ask an administrator for the AI write permission, or use Fleet → Assignments.";

    /// <summary>"assign … booking" → the booking action; any other "assign" → vehicle to driver. Null when not an assign request.</summary>
    private IAiTool? PickAssignTool(string q)
    {
        if (!AssignVehicleRequestParser.IsAssignRequest(q))
            return null;
        var name = q.Contains("booking", StringComparison.OrdinalIgnoreCase)
            ? "AssignDriver"
            : AssignVehicleToDriverTool.ToolName;
        return _tools.FirstOrDefault(t => t.Name == name);
    }

    private async Task<JsonElement?> BuildArgsForToolAsync(
        string toolName,
        AiToolExecutionContext context,
        string userMessage,
        CancellationToken cancellationToken)
    {
        if (toolName is "GetSalesTrendComparison")
        {
            var q = userMessage.ToLowerInvariant();
            var mode = q.Contains("month") || q.Contains("mom") ? "mom" : "wow";
            return JsonSerializer.SerializeToElement(new { mode });
        }

        if (toolName is "GetFuelCostSummary" or "GetTripSummary" or "GetVehicleUtilizationSummary"
            or "GetRevenueAnalytics" or "GetTopCustomersByRevenue" or "GetFuelUsageTopVehicle"
            or "GetBestDriverPerformance"
            or "GetCostPerKilometer" or "GetOverspeedGeofenceSummary"
            or "GetIdleTimeReport" or "GetSosEventsSummary" or "GetExpenseTracking"
            or "GetTenantComparison" or "GetPeakHoursAnalysis"
            or "GetFuelAnomalyInvestigation")
        {
            var (from, to, _) = AssistantPeriodHelper.Resolve(userMessage, null);
            return AssistantPeriodHelper.PeriodArgs(from, to);
        }

        if (toolName is "GetTenantSubscriptionModules" or "GetTenantCompanyImage")
        {
            var hint = AssistantTenantNameNormalizer.ExtractTenantNameHint(userMessage);
            var index = AssistantImageIndexParser.ExtractIndex(userMessage, defaultIndex: 1);
            return JsonSerializer.SerializeToElement(new
            {
                tenantNameHint = hint,
                index = toolName == "GetTenantCompanyImage" ? index : (int?)null,
                question = toolName == "GetTenantCompanyImage" ? userMessage : null
            });
        }

        if (toolName == "GetVehicleStatus")
        {
            var plate = ExtractPlateHint(userMessage);
            if (plate is null) return null;
            return JsonSerializer.SerializeToElement(new { plate });
        }

        if (toolName == "AssignDriver")
        {
            int? bookingId = ExtractIdAfterKeyword(userMessage, "booking");
            int? driverId = ExtractIdAfterKeyword(userMessage, "driver");

            if (driverId is null)
            {
                var driverName = ExtractDriverNameHint(userMessage);
                if (driverName is not null)
                    driverId = await entityResolver.ResolveDriverIdAsync(context.TenantId, driverName, cancellationToken);
            }

            if (bookingId is null || driverId is null)
            {
                var ids = ExtractTwoInts(userMessage);
                if (ids is not null)
                {
                    bookingId ??= ids.Value.A;
                    driverId ??= ids.Value.B;
                }
            }

            if (bookingId is null || driverId is null) return null;
            return JsonSerializer.SerializeToElement(new { bookingId, driverId });
        }

        if (toolName == AssignVehicleToDriverTool.ToolName)
        {
            var request = AssignVehicleRequestParser.Parse(userMessage);
            return JsonSerializer.SerializeToElement(new
            {
                vehicleText = request.VehicleText,
                vehicleId = request.VehicleId,
                driverText = request.DriverText,
                driverId = request.DriverId
            });
        }

        if (toolName == "SendNotification")
        {
            return JsonSerializer.SerializeToElement(new
            {
                title = "SheikhGo AI Assistant reminder",
                message = userMessage.Length > 200 ? userMessage[..200] : userMessage
            });
        }

        return null;
    }

    private static int? ExtractIdAfterKeyword(string message, string keyword)
    {
        var m = Regex.Match(message, $@"{keyword}\s+#?(\d+)", RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, out var id) ? id : null;
    }

    private static string? ExtractDriverNameHint(string message)
    {
        var m = Regex.Match(message, @"assign(?:\s+the)?\s+driver\s+([A-Za-z][A-Za-z\s'-]{1,40}?)(?:\s+to|\s*$)", RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value.Trim();
        return null;
    }

    private static string? ExtractPlateHint(string message)
    {
        var quoted = Regex.Match(message, "[\"']([A-Za-z0-9\\-]{4,})[\"']");
        if (quoted.Success) return quoted.Groups[1].Value;

        var tokens = Regex.Matches(message, @"\b[A-Za-z]{1,3}[-\s]?\d{2,4}[-\s]?[A-Za-z0-9]{0,4}\b");
        return tokens.Count > 0 ? tokens[^1].Value.Replace(" ", "") : null;
    }

    private static (int A, int B)? ExtractTwoInts(string message)
    {
        var nums = System.Text.RegularExpressions.Regex.Matches(message, @"\b\d+\b")
            .Select(m => int.Parse(m.Value))
            .ToList();
        return nums.Count >= 2 ? (nums[0], nums[1]) : null;
    }

    public async Task<AiToolExecutionResult> ExecuteAsync(
        string toolName,
        AiToolExecutionContext context,
        JsonElement? args = null,
        CancellationToken cancellationToken = default)
    {
        var tool = _tools.FirstOrDefault(t => t.Name.Equals(toolName, StringComparison.OrdinalIgnoreCase));
        if (tool is null)
            return new AiToolExecutionResult(toolName, false, string.Empty, Error: $"Unknown tool '{toolName}'.");

        if (tool.Kind == "write" && !context.AllowWriteTools)
            return new AiToolExecutionResult(toolName, false, string.Empty, Error: "Write tools are disabled for this session.");

        if (tool.Kind == "write" && !context.CanExecuteWrite)
            return new AiToolExecutionResult(toolName, false, string.Empty, Error: "Missing Ai.ExecuteWrite permission.");

        if (tool.RequiresConfirmation && !context.ConfirmWrite)
        {
            var preview = await tool.ExecuteAsync(
                context with { ConfirmWrite = false },
                args,
                cancellationToken);
            return preview with { PendingConfirmation = true };
        }

        return await tool.ExecuteAsync(context, args, cancellationToken);
    }

    private static bool LooksOperational(string q)
        => q.Contains("fleet") || q.Contains("vehicle") || q.Contains("gps")
           || q.Contains("driver") || q.Contains("status") || q.Contains("how")
           || q.Contains("what") || q.Contains("show") || q.Contains("list");
}

public sealed class GetFleetHealthTool(IFleetHealthService fleetHealth) : IAiTool
{
    public string Name => "GetFleetHealth";
    public string Description => "Returns overall fleet health %, GPS online rate, maintenance/compliance scores, and critical alert count.";
    public string Kind => "read";
    public bool RequiresConfirmation => false;
    public IReadOnlyList<string> TriggerKeywords { get; } = ["health", "fleet", "overview", "summary", "dashboard"];

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken cancellationToken = default)
    {
        var h = await fleetHealth.ComputeAsync(context.TenantId, cancellationToken);
        var summary =
            $"Fleet health {h.HealthPercent:0.#}%. GPS online {h.GpsOnlineRate:0.#}%. " +
            $"Maintenance {h.MaintenanceScore:0.#}%, compliance {h.ComplianceScore:0.#}%, " +
            $"driver score {h.DriverScore:0.#}. Critical alerts: {h.CriticalAlerts}. {h.Summary}";
        return new AiToolExecutionResult(Name, true, summary, h);
    }
}

public sealed class GetOfflineVehiclesTool(IDbConnectionFactory dbFactory) : IAiTool
{
    public string Name => "GetOfflineVehicles";
    public string Description => "Lists vehicles with no GPS update for 30+ minutes, including company name.";
    public string Kind => "read";
    public bool RequiresConfirmation => false;
    public IReadOnlyList<string> TriggerKeywords { get; } =
        ["offline", "no gps", "not reporting", "disconnected", "gps offline", "vehicles offline", "how many offline"];

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var companyName = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT TOP 1 Name FROM Tenants WHERE Id = @TenantId",
            new { context.TenantId },
            cancellationToken: cancellationToken));
        companyName = string.IsNullOrWhiteSpace(companyName) ? "your company" : companyName.Trim();

        // Vehicles table uses RegistrationNumber (not PlateNumber).
        var rows = (await connection.QueryAsync<(int Id, string PlateNumber, string? Name, string? Make, string? Model, DateTime? LastUpdate)>(
            new CommandDefinition("""
                SELECT TOP 25
                    v.Id,
                    v.RegistrationNumber AS PlateNumber,
                    v.Name,
                    v.Make,
                    v.Model,
                    vcl.LastUpdate
                FROM Vehicles v
                LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                WHERE v.IsDeleted = 0 AND v.TenantId = @TenantId
                  AND (vcl.LastUpdate IS NULL OR vcl.LastUpdate < DATEADD(MINUTE, -30, GETUTCDATE()))
                  AND (@VehicleId IS NULL OR v.Id = @VehicleId)
                ORDER BY vcl.LastUpdate ASC
                """, new { context.TenantId, VehicleId = context.VehicleId }, cancellationToken: cancellationToken))).ToList();

        // System.Text.Json omits ValueTuple fields by default (IncludeFields=false) → UI gets [{}].
        var vehicles = rows.Select(r => new
        {
            id = r.Id,
            plateNumber = r.PlateNumber,
            name = r.Name,
            make = r.Make,
            model = r.Model,
            lastUpdate = r.LastUpdate
        }).ToList();

        if (rows.Count == 0)
        {
            var allClear =
                $"For {companyName}: no vehicles are offline right now. All tracked vehicles reported GPS within the last 30 minutes.";
            return new AiToolExecutionResult(Name, true, allClear, new { companyName, count = 0, vehicles });
        }

        var sb = new StringBuilder();
        sb.AppendLine($"For {companyName}: {rows.Count} vehicle{(rows.Count == 1 ? "" : "s")} offline (no GPS for 30+ minutes).");
        foreach (var r in rows.Take(15))
        {
            var label = string.Join(' ', new[] { r.Name, r.Make, r.Model }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
            var ago = r.LastUpdate is null
                ? "never reported"
                : $"last seen {r.LastUpdate.Value:yyyy-MM-dd HH:mm} UTC";
            sb.AppendLine(string.IsNullOrEmpty(label)
                ? $"• {r.PlateNumber} — {ago}"
                : $"• {r.PlateNumber} ({label}) — {ago}");
        }
        if (rows.Count > 15)
            sb.AppendLine($"…and {rows.Count - 15} more.");

        return new AiToolExecutionResult(
            Name,
            true,
            sb.ToString().Trim(),
            new { companyName, count = rows.Count, vehicles });
    }
}

public sealed class GetCriticalAlertsTool(IDbConnectionFactory dbFactory) : IAiTool
{
    public string Name => "GetCriticalAlerts";
    public string Description => "Lists unacknowledged critical GPS alerts from the last 24 hours.";
    public string Kind => "read";
    public bool RequiresConfirmation => false;
    public IReadOnlyList<string> TriggerKeywords { get; } = ["critical", "alert", "alarm", "sos"];

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken cancellationToken = default)
    {
        if (context.TenantId <= 0)
            return new AiToolExecutionResult(Name, false, string.Empty, Error: "Tenant context is required.");

        using var connection = dbFactory.CreateConnection();
        // GpsAlertEvents has no TenantId column — scope via Vehicles join (same pattern as GpsFleetHealthCalculator).
        var sql = """
            SELECT TOP 20 e.Id, e.EventType, e.Severity, e.Timestamp, e.VehicleId
            FROM GpsAlertEvents e
            INNER JOIN Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE e.IsDeleted = 0 AND e.IsAcknowledged = 0 AND e.Severity = 'critical'
              AND e.Timestamp > DATEADD(DAY, -1, GETUTCDATE())
            """;
        object param;
        if (context.VehicleId is int vehicleId && vehicleId > 0)
        {
            sql += " AND e.VehicleId = @VehicleId";
            param = new { context.TenantId, VehicleId = vehicleId };
        }
        else
        {
            param = new { context.TenantId };
        }

        sql += " ORDER BY e.Timestamp DESC";

        var rows = (await connection.QueryAsync<(int Id, string EventType, string Severity, DateTime Timestamp, int? VehicleId)>(
            new CommandDefinition(sql, param, cancellationToken: cancellationToken))).ToList();

        if (rows.Count == 0)
            return new AiToolExecutionResult(Name, true, "No unacknowledged critical alerts in the last 24 hours.", rows);

        var sb = new StringBuilder();
        sb.AppendLine($"{rows.Count} critical alert(s):");
        foreach (var r in rows)
            sb.AppendLine($"• #{r.Id} {r.EventType} — vehicle {(r.VehicleId?.ToString() ?? "n/a")} @ {r.Timestamp:u}");

        return new AiToolExecutionResult(Name, true, sb.ToString().Trim(), rows);
    }
}

public sealed class GetMaintenancePrioritiesTool(
    IAiRecommendationService recommendations,
    IAiPredictionService predictions) : IAiTool
{
    public string Name => "GetMaintenancePriorities";
    public string Description => "Returns open maintenance recommendations and failure-risk predictions.";
    public string Kind => "read";
    public bool RequiresConfirmation => false;
    public IReadOnlyList<string> TriggerKeywords { get; } = ["maintenance", "repair", "service", "overdue", "workshop"];

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken cancellationToken = default)
    {
        var recs = await recommendations.GetActiveAsync(context.TenantId, cancellationToken);
        var preds = await predictions.GetPredictionsAsync(context.TenantId, "Vehicle", cancellationToken);
        var maintRecs = recs.Where(r => r.Category is "Maintenance" or "Battery").Take(8).ToList();
        var risk = preds.Where(p => p.PredictionType == "maintenance_failure").Take(5).ToList();

        var sb = new StringBuilder();
        sb.AppendLine("Maintenance priorities:");
        if (maintRecs.Count == 0) sb.AppendLine("• No open maintenance recommendations.");
        else foreach (var r in maintRecs) sb.AppendLine($"• {r.Title}: {r.Action}");

        sb.AppendLine();
        sb.AppendLine("Predicted risks:");
        if (risk.Count == 0) sb.AppendLine("• No elevated predictions.");
        else foreach (var p in risk) sb.AppendLine($"• Vehicle #{p.EntityId}: {p.Probability:0}% ({p.Label})");

        return new AiToolExecutionResult(Name, true, sb.ToString().Trim(), new { maintRecs, risk });
    }
}

public sealed class GetDriverRiskTool(IAiPredictionService predictions) : IAiTool
{
    public string Name => "GetDriverRisk";
    public string Description => "Returns elevated driver risk predictions (overspeed / safety).";
    public string Kind => "read";
    public bool RequiresConfirmation => false;
    public IReadOnlyList<string> TriggerKeywords { get; } = ["overspeed", "risk", "safety", "behaviour", "behavior"];

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken cancellationToken = default)
    {
        var preds = await predictions.GetPredictionsAsync(context.TenantId, "Driver", cancellationToken);
        var top = preds.Take(8).ToList();
        if (top.Count == 0)
            return new AiToolExecutionResult(Name, true, "No elevated driver risk predictions.", top);

        var sb = new StringBuilder("Driver risk today:");
        sb.AppendLine();
        foreach (var p in top)
            sb.AppendLine($"• Driver #{p.EntityId}: {p.Probability:0}% — {p.Label}");

        return new AiToolExecutionResult(Name, true, sb.ToString().Trim(), top);
    }
}

public sealed class GetVehicleStatusTool(IDbConnectionFactory dbFactory) : IAiTool
{
    public string Name => "GetVehicleStatus";
    public string Description => "Looks up a vehicle by plate number fragment and returns GPS/status snapshot.";
    public string Kind => "read";
    public bool RequiresConfirmation => false;
    public IReadOnlyList<string> TriggerKeywords { get; } = ["plate", "registration", "vehicle #", "vehicle status", "where is"];

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken cancellationToken = default)
    {
        string? plate = null;
        if (args is { } el && el.ValueKind == JsonValueKind.Object && el.TryGetProperty("plate", out var p))
            plate = p.GetString();

        using var connection = dbFactory.CreateConnection();
        var rows = (await connection.QueryAsync<(int Id, string PlateNumber, string Status, decimal? Speed, DateTime? LastUpdate, decimal? Lat, decimal? Lng)>(
            new CommandDefinition("""
                SELECT TOP 10
                       v.Id,
                       v.RegistrationNumber AS PlateNumber,
                       CAST(ISNULL(v.Status, 0) AS nvarchar(32)) AS Status,
                       vcl.Speed, vcl.LastUpdate, vcl.Latitude AS Lat, vcl.Longitude AS Lng
                FROM Vehicles v
                LEFT JOIN VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
                WHERE v.IsDeleted = 0 AND v.TenantId = @TenantId
                  AND (@Plate IS NULL
                       OR v.RegistrationNumber LIKE '%' + @Plate + '%'
                       OR v.Name LIKE '%' + @Plate + '%')
                ORDER BY vcl.LastUpdate DESC
                """, new { context.TenantId, Plate = plate }, cancellationToken: cancellationToken))).ToList();

        // Anonymous DTOs — ValueTuples serialize as empty {} under default System.Text.Json.
        var vehicles = rows.Select(r => new
        {
            id = r.Id,
            plateNumber = r.PlateNumber,
            status = r.Status,
            speed = r.Speed,
            lastUpdate = r.LastUpdate,
            lat = r.Lat,
            lng = r.Lng
        }).ToList();

        if (rows.Count == 0)
            return new AiToolExecutionResult(Name, true, "No matching vehicles found.", vehicles);

        var sb = new StringBuilder();
        foreach (var r in rows)
        {
            sb.AppendLine(
                $"• #{r.Id} {r.PlateNumber} — status {r.Status}, speed {(r.Speed?.ToString("0.#") ?? "—")} km/h, " +
                $"last GPS {(r.LastUpdate?.ToString("u") ?? "never")}, pos {(r.Lat is null ? "—" : $"{r.Lat:0.####},{r.Lng:0.####}")}");
        }

        return new AiToolExecutionResult(Name, true, sb.ToString().Trim(), vehicles);
    }
}

/// <summary>Phase 3 write tool — assigns driver to booking via MediatR (validation + audit).</summary>
public sealed class AssignDriverTool(IMediator mediator, AiEntityResolver entityResolver) : IAiTool
{
    public string Name => "AssignDriver";
    public string Description => "Assigns a driver to a booking. Requires confirmation before write.";
    public string Kind => "write";
    public bool RequiresConfirmation => true;
    public IReadOnlyList<string> TriggerKeywords { get; } =
        ["assign driver", "assign the driver", "set driver"];

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken cancellationToken = default)
    {
        int? bookingId = null;
        int? driverId = null;
        if (args is { } el && el.ValueKind == JsonValueKind.Object)
        {
            if (el.TryGetProperty("bookingId", out var b) && b.TryGetInt32(out var bi)) bookingId = bi;
            if (el.TryGetProperty("driverId", out var d) && d.TryGetInt32(out var di)) driverId = di;
        }

        if (bookingId is null || driverId is null)
        {
            return new AiToolExecutionResult(
                Name, false, string.Empty,
                Error: "AssignDriver needs bookingId and driverId. Example: assign driver Ahmed to booking 45.");
        }

        var labels = await entityResolver.GetAssignmentLabelsAsync(
            context.TenantId, bookingId.Value, driverId.Value, cancellationToken);
        var draftSummary =
            $"Proposed: assign **{labels.DriverName ?? $"driver #{driverId}"}** to booking **{labels.BookingRef}**.";

        if (!context.ConfirmWrite)
        {
            return new AiToolExecutionResult(
                Name,
                true,
                draftSummary + " Click **Confirm** or reply **CONFIRM** to apply.",
                new { bookingId, driverId },
                PendingConfirmation: true);
        }

        var response = await mediator.Send(
            new AssignDriverCommand(bookingId.Value, driverId.Value),
            cancellationToken);

        if (!response.Success)
        {
            return new AiToolExecutionResult(
                Name, false, string.Empty,
                Error: response.Message);
        }

        return new AiToolExecutionResult(
            Name, true,
            $"Assigned {labels.DriverName ?? $"driver #{driverId}"} to booking {labels.BookingRef}.",
            new { bookingId, driverId });
    }
}

/// <summary>Phase 2 write tool — drafts a notification payload; sends only on confirm.</summary>
public sealed class SendNotificationTool(INotificationService notifications) : IAiTool
{
    public string Name => "SendNotification";
    public string Description => "Sends an in-app notification to the current user (or drafts one pending confirmation).";
    public string Kind => "write";
    public bool RequiresConfirmation => true;
    public IReadOnlyList<string> TriggerKeywords { get; } = ["notify me", "send notification", "remind me"];

    public async Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context, JsonElement? args, CancellationToken cancellationToken = default)
    {
        var title = "SheikhGo AI Assistant reminder";
        var message = "You asked SheikhGo AI Assistant to notify you.";
        if (args is { } el && el.ValueKind == JsonValueKind.Object)
        {
            if (el.TryGetProperty("title", out var t)) title = t.GetString() ?? title;
            if (el.TryGetProperty("message", out var m)) message = m.GetString() ?? message;
        }

        if (!context.ConfirmWrite)
        {
            return new AiToolExecutionResult(
                Name, true,
                $"Proposed notification: “{title}” — {message}. Click **Confirm** or reply **CONFIRM** to send.",
                new { title, message },
                PendingConfirmation: true);
        }

        await notifications.CreateAsync(
            context.UserId,
            title,
            message,
            NotificationType.TripUpdated,
            cancellationToken: cancellationToken);

        return new AiToolExecutionResult(Name, true, $"Notification sent: {title}");
    }
}
