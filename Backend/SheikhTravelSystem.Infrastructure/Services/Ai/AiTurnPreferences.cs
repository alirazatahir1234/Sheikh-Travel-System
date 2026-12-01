using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Services.Ai;

/// <summary>Scoped holder for <see cref="IAiTurnPreferences"/>; defaults to English, no page.</summary>
public sealed class AiTurnPreferences : IAiTurnPreferences
{
    public string AnswerLanguage { get; private set; } = "en";

    public string? PageContext { get; private set; }

    public int? PageVehicleId { get; private set; }

    public void Apply(string? language, string? pageContext, int? pageVehicleId = null)
    {
        AnswerLanguage = AiTurnPreferenceRules.NormalizeLanguage(language);
        PageContext = AiTurnPreferenceRules.NormalizePageContext(pageContext);
        PageVehicleId = AiTurnPreferenceRules.NormalizePageVehicleId(pageVehicleId);
    }
}
