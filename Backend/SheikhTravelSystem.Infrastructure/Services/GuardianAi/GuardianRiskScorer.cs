using SheikhTravelSystem.Application.Features.GuardianAi.Services;

namespace SheikhTravelSystem.Infrastructure.Services.GuardianAi;

public sealed class GuardianRiskScorer : IGuardianRiskScorer
{
    public GuardianRiskScoreOutput Evaluate(
        string eventType,
        int baseRulePoints,
        bool isArmed,
        bool isWithinAuthorizedHours,
        IReadOnlyCollection<string> recentDistinctEventTypesLast30Min)
    {
        var score = Math.Max(0, baseRulePoints);

        if (isArmed)
            score += 15;

        if (!isWithinAuthorizedHours)
            score += 15;

        var priorDistinctCount = recentDistinctEventTypesLast30Min
            .Count(t => !string.Equals(t, eventType, StringComparison.OrdinalIgnoreCase));

        // Correlated suspicious events within 30 minutes escalate risk significantly.
        score += Math.Min(30, priorDistinctCount * 15);
        score = Math.Clamp(score, 0, 100);

        return score switch
        {
            <= 30 => new GuardianRiskScoreOutput(
                score, "Low", "Protected", "Normal monitoring"),
            <= 60 => new GuardianRiskScoreOutput(
                score, "Medium", "Warning", "Notify vehicle owner via Push"),
            <= 80 => new GuardianRiskScoreOutput(
                score, "High", "Warning", "Send Push notification, SMS, and verification prompt"),
            _ => new GuardianRiskScoreOutput(
                score, "Critical", "Critical", "Emergency escalation: Push, SMS, and operator review")
        };
    }

    public bool IsWithinAuthorizedHours(int utcOrLocalHour, int? startHour, int? endHour)
    {
        if (startHour is null || endHour is null)
            return true;

        var hour = ((utcOrLocalHour % 24) + 24) % 24;
        var start = ((startHour.Value % 24) + 24) % 24;
        var end = ((endHour.Value % 24) + 24) % 24;

        if (start == end)
            return true;

        return start < end
            ? hour >= start && hour < end
            : hour >= start || hour < end;
    }
}
