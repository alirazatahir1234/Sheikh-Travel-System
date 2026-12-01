namespace SheikhTravelSystem.Application.Features.AI.DTOs;

/// <summary>Raw usage counters for one tenant and one UTC window (repository shape).</summary>
public sealed record AiUsageCounters(
    int Questions,
    int Conversations,
    int TokensUsed,
    decimal CostUsd,
    int HelpfulVotes,
    int NotHelpfulVotes);

/// <summary>AI settings KPI strip. Every figure covers <see cref="WindowStartUtc"/>..<see cref="WindowEndUtc"/>.</summary>
public sealed record AiUsageOverviewDto(
    DateTime WindowStartUtc,
    DateTime WindowEndUtc,
    string WindowLabel,
    int Questions,
    int Conversations,
    int TokensUsed,
    decimal CostUsd,
    decimal? MonthlyBudgetUsd,
    int HelpfulVotes,
    int NotHelpfulVotes,
    /// <summary>Thumbs up ÷ all rated answers, 0–100; null when nothing was rated.</summary>
    decimal? HelpfulPercent);

/// <summary>One assistant turn as stored in chat memory (repository shape).</summary>
public sealed record AiAuditRow(
    DateTime AtUtc,
    string? UserName,
    string? Request,
    string? ToolsUsed);

/// <summary>Audit log row for the AI settings screen.</summary>
public sealed record AiAuditEntryDto(
    DateTime AtUtc,
    string UserName,
    string Request,
    IReadOnlyList<string> ToolsUsed,
    /// <summary>answered | waiting_approval | approved | failed</summary>
    string Outcome);

/// <summary>Latest morning briefing for the tenant (from AiDigests).</summary>
public sealed record AiBriefingDto(
    int Id,
    string Title,
    string Body,
    string? StatsJson,
    DateTime CreatedAtUtc);
