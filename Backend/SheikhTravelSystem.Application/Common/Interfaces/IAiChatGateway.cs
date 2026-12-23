namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>Provider-agnostic LLM chat (OpenAI, Azure, Ollama, etc.).</summary>
public interface IAiProvider
{
    string ProviderName { get; }

    Task<AiProviderChatResult> ChatAsync(
        AiProviderChatRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> IsAvailableAsync(string? baseUrl = null, CancellationToken cancellationToken = default);
}

public record AiProviderChatRequest(
    string Model,
    IReadOnlyList<AiChatMessageDto> Messages,
    string? BaseUrl = null,
    double Temperature = 0.3,
    int? MaxTokens = 1024,
    IReadOnlyList<AiLlmToolDefinition>? Tools = null,
    string? ToolChoice = null);

public record AiChatMessageDto(
    string Role,
    string Content,
    string? ToolCallId = null,
    IReadOnlyList<AiToolCallDto>? ToolCalls = null,
    /// <summary>JSON blob for UI widget rehydration (history load). Ignored by LLM providers.</summary>
    string? StructuredPayload = null,
    /// <summary>Tool that produced this assistant turn (history load).</summary>
    string? ToolUsed = null,
    /// <summary>Message timestamp for UI (history load).</summary>
    DateTime? CreatedAt = null);

public record AiProviderChatResult(
    bool Success,
    string Content,
    string Provider,
    string Model,
    int PromptTokens = 0,
    int CompletionTokens = 0,
    string? Error = null,
    IReadOnlyList<AiToolCallDto>? ToolCalls = null);

/// <summary>SheikhGo AI Gateway — memory + provider + rule fallback. Phase 1 = chat only.</summary>
public interface IAiChatGateway
{
    Task<AiChatTurnResponse> ChatAsync(
        int tenantId,
        int userId,
        AiChatTurnRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AiChatSessionDto>> ListSessionsAsync(
        int tenantId,
        int userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AiChatMessageDto>> GetMessagesAsync(
        int tenantId,
        int userId,
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<AiProviderHealthDto> GetProviderHealthAsync(
        int tenantId,
        CancellationToken cancellationToken = default);

    Task<AiPendingActionDto?> GetPendingActionAsync(
        int tenantId,
        int userId,
        Guid sessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards the session's pending (unconfirmed) write. Scoped to tenant + user so one user
    /// can never cancel another user's plan. Returns false when nothing was pending.
    /// </summary>
    Task<bool> CancelPendingActionAsync(
        int tenantId,
        int userId,
        Guid sessionId,
        CancellationToken cancellationToken = default);
}

public record AiChatTurnRequest(
    string Message,
    Guid? SessionId = null,
    string? Title = null,
    bool ConfirmWrite = false);

public record AiTokenUsageDto(
    int PromptTokens,
    int CompletionTokens,
    int TotalTokens);

public record AiChatTurnResponse(
    Guid SessionId,
    string Answer,
    string Mode,
    bool UsedLlm,
    string Provider,
    string? Model,
    IReadOnlyList<string> SuggestedPrompts,
    IReadOnlyList<string> ToolsUsed,
    AiPendingActionDto? PendingAction = null,
    /// <summary>Phase 8 — turn correlation id for support / log linkage.</summary>
    string? CorrelationId = null,
    /// <summary>Vehicle cards for the vehicles this turn looked up (max 3); null when none.</summary>
    IReadOnlyList<AiAnswerCardDto>? Cards = null,
    /// <summary>Tappable options for a guided step (pick a company, a vehicle, a model); null when none.</summary>
    IReadOnlyList<AiChoiceDto>? Choices = null,
    /// <summary>Progress of the guided task this turn belongs to; null when the turn is a plain answer.</summary>
    AiTaskDto? GuidedTask = null,
    /// <summary>LLM token consumption for this request (prompt, completion, total).</summary>
    AiTokenUsageDto? TokenUsage = null);

/// <summary>
/// One tappable option. <c>Value</c> is the message the client sends back when it is picked.
/// <c>Kind</c> is <c>primary</c> | <c>secondary</c> (string union <c>AiChoiceKind</c> in the ERP).
/// <c>Enabled</c> false means "show it, but it cannot be picked" (<c>Detail</c> says why).
/// </summary>
public record AiChoiceDto(
    string Label,
    string? Detail,
    string Value,
    string Kind = AiChoiceKinds.Primary,
    bool Enabled = true);

public static class AiChoiceKinds
{
    public const string Primary = "primary";
    public const string Secondary = "secondary";
}

/// <summary>
/// One step of a guided task. <c>State</c> is <c>done</c> | <c>current</c> | <c>upcoming</c>
/// (string union <c>AiTaskStepState</c> in the ERP). <c>Value</c> is what was chosen, when known.
/// </summary>
public record AiTaskStepDto(
    string Key,
    string Label,
    string State,
    string? Value = null);

public static class AiTaskStepStates
{
    public const string Done = "done";
    public const string Current = "current";
    public const string Upcoming = "upcoming";
}

public record AiTaskDto(
    string Key,
    string Title,
    IReadOnlyList<AiTaskStepDto> Steps);

/// <summary>Choices and guided-task progress collected during the current AI turn (scoped per request).</summary>
public interface IAiGuidedTurn
{
    /// <summary>Null when no tool offered options this turn.</summary>
    IReadOnlyList<AiChoiceDto>? Choices { get; }

    /// <summary>Null when the turn is not part of a guided task.</summary>
    AiTaskDto? GuidedTask { get; }
}

/// <summary>
/// A rich answer card. <c>Kind</c> is <c>vehicle</c> today. <c>Status</c> is one of
/// Moving | Idle | Parked | Offline | SOS | Unknown (string union <c>AiVehicleCardStatus</c> in the ERP).
/// </summary>
public record AiAnswerCardDto(
    string Kind,
    int VehicleId,
    string? Plate,
    string? Name,
    string Status,
    double? Latitude,
    double? Longitude,
    string? Address,
    decimal? SpeedKmh,
    bool? Ignition,
    DateTime? LastUpdateUtc,
    IReadOnlyList<AiAnswerActionDto> Actions);

/// <summary>A button on a card: an ERP route plus its query parameters.</summary>
public record AiAnswerActionDto(
    string Kind,
    string Label,
    string Route,
    IReadOnlyDictionary<string, string> QueryParams);

public record AiPendingActionDto(
    string ToolName,
    string Summary,
    DateTime ExpiresAt);

public record AiChatSessionDto(
    Guid Id,
    string Title,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int MessageCount);

public record AiProviderHealthDto(
    string Provider,
    string? Model,
    string? Endpoint,
    bool Configured,
    bool Reachable,
    string StatusMessage);

/// <summary>Vehicle cards for the vehicles the current AI turn looked up (scoped per request).</summary>
public interface IAiAnswerCards
{
    /// <summary>Null when the turn looked up no vehicle.</summary>
    Task<IReadOnlyList<AiAnswerCardDto>?> BuildAsync(int tenantId, CancellationToken cancellationToken = default);
}
