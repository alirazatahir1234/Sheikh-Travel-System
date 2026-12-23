namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>
/// Phase 2 read-only AI Assistant — allowlisted reporting tools only.
/// Tenant always comes from trusted server context; never from the LLM.
/// </summary>
public interface IAiAssistantGateway
{
    Task<AiAssistantQueryResponse> QueryAsync(
        int tenantId,
        int userId,
        AiAssistantQueryRequest request,
        CancellationToken cancellationToken = default);

    IReadOnlyList<string> ListAllowlistedTools();
}

public record AiAssistantQueryRequest(
    string Question,
    bool IsPlatformSuperAdmin = false,
    int? VehicleId = null,
    /// <summary>Phase 7 — optional SQL-backed conversation session (tenant+user scoped).</summary>
    Guid? SessionId = null);

public record AiAssistantPeriodDto(DateTime Start, DateTime End);

public record AiAssistantQueryResponse(
    string Answer,
    AiAssistantPeriodDto? Period,
    string? ToolUsed,
    object? Data,
    IReadOnlyList<string> Warnings,
    bool UsedLlm,
    string Mode,
    /// <summary>Phase 7 — conversation session for follow-ups (null when persistence skipped).</summary>
    Guid? SessionId = null,
    /// <summary>Phase 8 — turn correlation id for support / log linkage.</summary>
    string? CorrelationId = null,
    /// <summary>Vehicle cards for the vehicles this turn looked up (max 3); null when none.</summary>
    IReadOnlyList<AiAnswerCardDto>? Cards = null,
    /// <summary>Tappable options for a guided step; null when none. Same shape as on <see cref="AiChatTurnResponse"/>.</summary>
    IReadOnlyList<AiChoiceDto>? Choices = null,
    /// <summary>Progress of the guided task this turn belongs to; null when the turn is a plain answer.</summary>
    AiTaskDto? GuidedTask = null,
    /// <summary>LLM token consumption for this request (prompt, completion, total).</summary>
    AiTokenUsageDto? TokenUsage = null);
