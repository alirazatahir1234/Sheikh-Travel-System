using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

/// <summary>
/// Scoped per request: the tappable options and guided-task progress one AI turn produced.
/// Filled by guided tools (tracker onboarding); read by the chat endpoint, which copies them
/// onto <see cref="AiChatTurnResponse"/>. The last tool to speak wins, like the prompt chips.
/// </summary>
public sealed class AiTurnGuidedFlow : IAiGuidedTurn
{
    public const int MaxChoices = 12;

    private readonly List<AiChoiceDto> _choices = [];

    public IReadOnlyList<AiChoiceDto>? Choices => _choices.Count == 0 ? null : _choices;

    public AiTaskDto? GuidedTask { get; private set; }

    public void SetChoices(IEnumerable<AiChoiceDto> choices)
    {
        _choices.Clear();
        foreach (var choice in choices)
        {
            if (string.IsNullOrWhiteSpace(choice.Label) || string.IsNullOrWhiteSpace(choice.Value))
                continue;
            if (_choices.Any(c => string.Equals(c.Value, choice.Value, StringComparison.OrdinalIgnoreCase)))
                continue;
            _choices.Add(choice);
            if (_choices.Count >= MaxChoices)
                break;
        }
    }

    public void SetTask(AiTaskDto task) => GuidedTask = task;
}

/// <summary>
/// The guided tracker-onboarding task as the UI shows it: Company → Vehicle → Driver → Tracker.
/// Pure and static so the step logic is unit-testable.
/// </summary>
public static class TrackerOnboardingFlow
{
    public const string TaskKey = "tracker_onboarding";
    public const string Company = "company";
    public const string Vehicle = "vehicle";
    public const string Driver = "driver";
    public const string Tracker = "tracker";

    /// <summary>Rows listed as options; leaves room for the "register new" / "skip" options under <see cref="AiTurnGuidedFlow.MaxChoices"/>.</summary>
    public const int MaxListedRows = 10;

    private static readonly (string Key, string Label)[] Steps =
    [
        (Company, "Company"),
        (Vehicle, "Vehicle"),
        (Driver, "Driver"),
        (Tracker, "Tracker")
    ];

    /// <summary>
    /// Progress with <paramref name="currentStep"/> in progress; steps before it are done.
    /// Pass null when the whole task is finished. <paramref name="values"/> are the picks known this turn.
    /// </summary>
    public static AiTaskDto At(string? currentStep, IReadOnlyDictionary<string, string>? values = null)
    {
        var currentIndex = currentStep is null
            ? Steps.Length
            : Math.Max(0, Array.FindIndex(Steps, s => s.Key == currentStep));

        var steps = Steps
            .Select((step, index) => new AiTaskStepDto(
                step.Key,
                step.Label,
                index < currentIndex
                    ? AiTaskStepStates.Done
                    : index == currentIndex ? AiTaskStepStates.Current : AiTaskStepStates.Upcoming,
                values is not null && values.TryGetValue(step.Key, out var value) ? value : null))
            .ToList();

        return new AiTaskDto(TaskKey, "Register tracker", steps);
    }

    public static IReadOnlyList<AiChoiceDto> ModelChoices() =>
    [
        new("Jimi VG03", "jimi_vg03", "Model: jimi_vg03"),
        new("Jimi GT06", "jimi_gt06", "Model: jimi_gt06"),
        new("Teltonika FMB920", "teltonika_fmb920", "Model: teltonika_fmb920"),
        new("Concox GT06N", "concox_gt06n", "Model: concox_gt06n")
    ];

    public static IReadOnlyList<AiChoiceDto> CategoryChoices() =>
    [
        new("Car", null, "Category: car"),
        new("Truck", null, "Category: truck"),
        new("Bus", null, "Category: bus"),
        new("Motorcycle", null, "Category: motorcycle"),
        new("Trailer", null, "Category: trailer"),
        new("Asset", null, "Category: asset")
    ];

    public static IReadOnlyList<AiChoiceDto> VehicleTypeChoices() =>
    [
        new("Car", null, "Vehicle type: Car"),
        new("Truck", null, "Vehicle type: Truck"),
        new("Bus", null, "Vehicle type: Bus"),
        new("Van", null, "Vehicle type: Van"),
        new("Motorcycle", null, "Vehicle type: Motorcycle"),
        new("Other", null, "Vehicle type: Other")
    ];
}
