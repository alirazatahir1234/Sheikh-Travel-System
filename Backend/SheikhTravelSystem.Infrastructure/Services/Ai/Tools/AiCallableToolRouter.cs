using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Services.Ai.Mcp;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

/// <summary>
/// Runs the backend tools (<see cref="IAiCallableTool"/>) that the model may call next to the
/// MCP tools. Tenant and user come from the login only. A vehicle the model names is resolved in
/// the caller's tenant and must be in the caller's data scope (live fleet roster) before any tool runs.
/// </summary>
public sealed class AiCallableToolRouter(
    IEnumerable<IAiCallableTool> tools,
    ICurrentUserService currentUser,
    ITenantContext tenantContext,
    IAiTurnPreferences turnPreferences,
    IAiVehicleResolver vehicleResolver,
    AiFleetSnapshot fleet,
    AiTurnVehicleTracker tracker,
    IMcpToolExecutionLogger executionLogger,
    IMcpExecutionAmbient executionAmbient,
    ILogger<AiCallableToolRouter> logger)
{
    public const string ToolsUsedPrefix = "tool:";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IReadOnlyList<IAiCallableTool> _tools = tools.ToList();

    /// <summary>Schemas for the tools this caller has permission to use. Write tools only where a plan can be approved.</summary>
    public IReadOnlyList<AiLlmToolDefinition> GetDefinitions(bool includeWrites = true)
        => _tools
            .Where(t => (!t.SuperAdminOnly || currentUser.IsPlatformSuperAdmin)
                        && (includeWrites || !t.IsWrite)
                        && currentUser.HasPermission(t.RequiredPermission))
            .Select(t => new AiLlmToolDefinition(t.Name, t.Description, t.ParametersSchema))
            .ToList();

    public bool Handles(string? toolName)
        => !string.IsNullOrWhiteSpace(toolName)
           && _tools.Any(t => t.Name.Equals(toolName, StringComparison.OrdinalIgnoreCase));

    /// <summary>True only when the caller is Platform Super Admin invoking a tool that may target a chosen companyId.</summary>
    public bool AllowsTargetCompany(string? toolName)
        => currentUser.IsPlatformSuperAdmin
           && !string.IsNullOrWhiteSpace(toolName)
           && _tools.Any(t => (t.SuperAdminOnly || t.AcceptsTargetCompany)
                              && t.Name.Equals(toolName, StringComparison.OrdinalIgnoreCase));

    /// <param name="confirmWrite">True when the user approved this tool's plan: the tool writes now.</param>
    public async Task<McpToolCallResult> CallAsync(
        int tenantId,
        string toolName,
        IReadOnlyDictionary<string, object?> arguments,
        CancellationToken cancellationToken,
        bool confirmWrite = false)
    {
        var tool = _tools.FirstOrDefault(t => t.Name.Equals(toolName, StringComparison.OrdinalIgnoreCase));
        if (tool is null)
            return Fail(toolName, "Unknown tool.");

        if (tool.SuperAdminOnly && !currentUser.IsPlatformSuperAdmin)
            return Fail(toolName, "This feature is restricted to Super Admin only.");

        // Non-SuperAdmin tools read the tenant from the login (ITenantContext). A turn
        // for any other tenant (platform "view as") must not run them against the login's tenant.
        if (!tool.SuperAdminOnly && (tenantId <= 0 || tenantContext.TenantId != tenantId))
            return Fail(toolName, "This tool is only available for your own company.");

        if (!currentUser.HasPermission(tool.RequiredPermission))
            return Fail(toolName, $"This needs the {tool.RequiredPermission} permission.");

        var correlationId = executionAmbient.EnsureCorrelationId();
        executionAmbient.ToolCallIndex++;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var args = new Dictionary<string, object?>(arguments, StringComparer.OrdinalIgnoreCase);
        try
        {
            int? vehicleId = null;
            if (tool.TakesVehicle)
            {
                var (resolved, error) = await ResolveVehicleAsync(tool, args, tenantId, cancellationToken);
                if (error is not null)
                    return await LogAndReturnAsync(tenantId, tool.Name, args, sw, correlationId, Fail(tool.Name, error), cancellationToken);
                vehicleId = resolved;
            }

            var context = new AiToolExecutionContext(
                tenantId,
                currentUser.UserId ?? 0,
                AllowWriteTools: tool.IsWrite,
                ConfirmWrite: confirmWrite && tool.IsWrite,
                CanExecuteWrite: tool.IsWrite,
                IsPlatformSuperAdmin: currentUser.IsPlatformSuperAdmin,
                VehicleId: vehicleId);

            var result = await tool.ExecuteAsync(context, args, cancellationToken);
            var outcome = result.Success
                ? result.PendingConfirmation
                    // A plan, not a write: the chat saves it and asks the user to approve.
                    ? new McpToolCallResult(true, tool.Name, Serialize(result),
                        PendingAction: new AiPendingToolDto(
                            tool.Name,
                            JsonSerializer.Serialize(result.Data ?? new { }, JsonOptions),
                            result.Summary))
                    : new McpToolCallResult(true, tool.Name, Serialize(result))
                : Fail(tool.Name, result.Error ?? "The data could not be read.");
            return await LogAndReturnAsync(tenantId, tool.Name, args, sw, correlationId, outcome, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "AI backend tool {Tool} failed correlationId={CorrelationId}", tool.Name, correlationId);
            return await LogAndReturnAsync(tenantId, tool.Name, args, sw, correlationId,
                Fail(tool.Name, "The data could not be read."), cancellationToken);
        }
    }

    /// <summary>
    /// <c>vehicle</c> text wins, then a numeric <c>vehicleId</c>, then (only when the tool needs
    /// one) the vehicle selected on the user's page. Returns an error for the model otherwise.
    /// </summary>
    internal async Task<(int? VehicleId, string? Error)> ResolveVehicleAsync(
        IAiCallableTool tool,
        IDictionary<string, object?> args,
        int tenantId,
        CancellationToken cancellationToken)
    {
        int? id = null;
        var named = AiToolArgs.Text((IReadOnlyDictionary<string, object?>)args, AiToolVehicleArguments.VehicleArg);
        var rawId = AiToolArgs.Text((IReadOnlyDictionary<string, object?>)args, "vehicleId");

        if (named is null && rawId is not null
            && !int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            named = rawId; // the model put a plate into the id field

        // "this vehicle" is a pointer to the page, not a plate: fall through to the selected vehicle.
        var referenced = AiToolVehicleArguments.IsVehicleReference(named);
        if (referenced)
            named = null;

        if (named is not null)
        {
            var matches = await vehicleResolver.ResolveAsync(named, tenantId, cancellationToken);
            if (matches.Count == 0)
                return (null, $"No vehicle matches '{Short(named)}'. Ask the user to check the plate or name; do not guess an id.");
            if (matches.Count > 1)
                return (null, $"More than one vehicle matches '{Short(named)}': " +
                              string.Join("; ", matches.Select(m => $"vehicleId {m.VehicleId} = {m.Plate ?? "no plate"}{(string.IsNullOrWhiteSpace(m.Name) ? "" : $" ({m.Name})")}")) +
                              ". Ask the user which one they mean.");
            id = matches[0].VehicleId;
        }
        else if (rawId is not null && int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0)
        {
            id = n;
        }
        else if (tool.RequiresVehicle || referenced)
        {
            id = turnPreferences.PageVehicleId;
            if (id is null)
                return (null, referenced ? AiToolVehicleArguments.NoVehicleSelectedError : "Which vehicle? Ask the user for the plate.");
        }

        if (id is null)
            return (null, null);

        if (await fleet.FindAsync(id.Value, cancellationToken) is null)
            return (null, "That vehicle is not in your fleet view. Ask the user to check the plate.");

        tracker.Add(id.Value);
        return (id, null);
    }

    private async Task<McpToolCallResult> LogAndReturnAsync(
        int tenantId,
        string toolName,
        IReadOnlyDictionary<string, object?> args,
        System.Diagnostics.Stopwatch sw,
        string correlationId,
        McpToolCallResult outcome,
        CancellationToken cancellationToken)
    {
        sw.Stop();
        executionAmbient.McpLatencyMs += sw.ElapsedMilliseconds;
        try
        {
            await executionLogger.LogAsync(new McpToolExecutionLogEntry(
                tenantId,
                toolName,
                outcome.Success,
                (int)Math.Min(sw.ElapsedMilliseconds, int.MaxValue),
                correlationId,
                executionAmbient.ChatSessionId,
                currentUser.UserId,
                McpToolExecutionLogger.SanitizeArgsPreview(args),
                McpToolExecutionLogger.Sanitize(outcome.Error)), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "AI tool execution log write failed for {Tool}", toolName);
        }
        return outcome;
    }

    internal static string Serialize(AiToolExecutionResult result)
    {
        var json = JsonSerializer.Serialize(new { summary = result.Summary, data = result.Data }, JsonOptions);
        return json.Length <= 12_000 ? json : json[..12_000] + "…";
    }

    // Every message built here is written for the user, so the loop may show it instead of a generic line.
    private static McpToolCallResult Fail(string toolName, string error)
        => new(false, toolName, string.Empty, error, UserSafeError: true);

    private static string Short(string value) => value.Length <= 60 ? value : value[..60] + "…";
}
