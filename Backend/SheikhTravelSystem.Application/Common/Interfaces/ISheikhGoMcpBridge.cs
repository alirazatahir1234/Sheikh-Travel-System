namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>
/// Glue layer: SheikhGo AI Assistant chat → allowlisted SheikhGo MCP tools (stdio) with server-side tenant injection.
/// Architecture / write / scaffold tools are never exposed (ADR-AI-001).
/// </summary>
public interface ISheikhGoMcpBridge
{
    bool IsEnabled { get; }

    IReadOnlyList<string> ListAllowlistedToolNames();

    /// <summary>OpenAI-style function schemas for allowlisted tools (for DeepInfra/Qwen tool-calling).</summary>
    Task<IReadOnlyList<AiLlmToolDefinition>> GetAllowlistedLlmToolsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Execute one allowlisted MCP tool. Always injects <paramref name="tenantId"/> from auth context;
    /// client-supplied tenantId in arguments is overwritten.
    /// </summary>
    Task<McpToolCallResult> CallAsync(
        int tenantId,
        string toolName,
        IReadOnlyDictionary<string, object?>? arguments,
        CancellationToken cancellationToken = default);
}

public record AiLlmToolDefinition(
    string Name,
    string Description,
    object ParametersSchema);

public record AiToolCallDto(
    string Id,
    string Name,
    string ArgumentsJson);

public record McpToolCallResult(
    bool Success,
    string ToolName,
    string Content,
    string? Error = null,
    /// <summary>
    /// True when <see cref="Error"/> is a message written for people (validation, not found, no
    /// permission) and may be shown to the user as-is. False for exception text and anything else
    /// that must stay internal.
    /// </summary>
    bool UserSafeError = false,
    /// <summary>Set when the tool returned a plan that needs the user's approval instead of writing.</summary>
    AiPendingToolDto? PendingAction = null);

/// <summary>A write a backend tool proposed; saved as a pending action and re-run on approve with the same arguments.</summary>
public record AiPendingToolDto(string ToolName, string ArgsJson, string Summary);
