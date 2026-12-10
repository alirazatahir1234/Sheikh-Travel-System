using System.Text.Json;

namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>Secure tool surface for AI — never lets the LLM touch SQL directly.</summary>
public interface IAiToolEngine
{
    IReadOnlyList<AiToolDescriptor> ListTools(bool includeWriteTools = true);

    Task<IReadOnlyList<AiToolExecutionResult>> SelectAndExecuteAsync(
        AiToolExecutionContext context,
        string userMessage,
        CancellationToken cancellationToken = default);

    Task<AiToolExecutionResult> ExecuteAsync(
        string toolName,
        AiToolExecutionContext context,
        JsonElement? args = null,
        CancellationToken cancellationToken = default);
}

public interface IAiTool
{
    string Name { get; }
    string Description { get; }
    /// <summary>read | write</summary>
    string Kind { get; }
    bool RequiresConfirmation { get; }
    IReadOnlyList<string> TriggerKeywords { get; }

    Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context,
        JsonElement? args,
        CancellationToken cancellationToken = default);
}

public record AiToolDescriptor(
    string Name,
    string Description,
    string Kind,
    bool RequiresConfirmation);

public record AiToolExecutionContext(
    int TenantId,
    int UserId,
    bool AllowWriteTools = false,
    bool ConfirmWrite = false,
    bool CanExecuteWrite = false,
    bool IsPlatformSuperAdmin = false,
    int? VehicleId = null);

public record AiToolExecutionResult(
    string ToolName,
    bool Success,
    string Summary,
    object? Data = null,
    bool PendingConfirmation = false,
    string? Error = null);

/// <summary>
/// A backend tool the model may call by name during the tool-calling loop (next to the MCP
/// tools). Tenant and user always come from the login; arguments come from the model and are
/// untrusted. Read-only by contract.
/// </summary>
public interface IAiCallableTool
{
    string Name { get; }
    string Description { get; }
    /// <summary>JSON-schema object for the tool's arguments.</summary>
    object ParametersSchema { get; }
    /// <summary>Permission the caller needs, e.g. <c>GPS.View</c>.</summary>
    string RequiredPermission { get; }
    /// <summary>When true the router resolves <c>vehicle</c> / <c>vehicleId</c> (or the page vehicle) into <see cref="AiToolExecutionContext.VehicleId"/>.</summary>
    bool TakesVehicle { get; }
    /// <summary>When true a vehicle is required; without one the tool answers for the whole fleet.</summary>
    bool RequiresVehicle { get; }
    /// <summary>When true only platform Super Admins see and may invoke this tool.</summary>
    bool SuperAdminOnly => false;
    /// <summary>
    /// True for a tool that changes data. It first returns a plan (<see cref="AiToolExecutionResult.PendingConfirmation"/>)
    /// and writes only when called again with <see cref="AiToolExecutionContext.ConfirmWrite"/>. Hidden from surfaces that cannot approve.
    /// </summary>
    bool IsWrite => false;
    /// <summary>True when a platform Super Admin may pass <c>companyId</c> to act in another company; everyone else gets the login's company.</summary>
    bool AcceptsTargetCompany => false;

    Task<AiToolExecutionResult> ExecuteAsync(
        AiToolExecutionContext context,
        IReadOnlyDictionary<string, object?> args,
        CancellationToken cancellationToken = default);
}
