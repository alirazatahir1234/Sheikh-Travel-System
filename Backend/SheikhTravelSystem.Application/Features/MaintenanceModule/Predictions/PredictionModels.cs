namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

/// <summary>Wire strings (match the ERP's TypeScript unions).</summary>
public static class Components
{
    public const string Battery = "Battery";
    public const string Brakes = "Brakes";
    public const string Tyres = "Tyres";
    public const string Cooling = "Cooling";
    public const string Engine = "Engine";
    public const string Oil = "Oil";
    public const string Ac = "AC";

    public static readonly IReadOnlyList<string> HeatmapOrder = [Engine, Battery, Brakes, Tyres, Cooling, Oil, Ac];

    /// <summary>Which component a service / task name is about, from its words; null when unclear.</summary>
    public static string? FromServiceName(string? name)
    {
        var n = (name ?? "").ToLowerInvariant();
        if (n.Contains("batter")) return Battery;
        if (n.Contains("brake") || n.Contains("pad") || n.Contains("rotor") || n.Contains("disc")) return Brakes;
        if (n.Contains("tyre") || n.Contains("tire") || n.Contains("wheel") || n.Contains("alignment")) return Tyres;
        if (n.Contains("coolant") || n.Contains("radiator") || n.Contains("thermostat") || n.Contains("cooling")) return Cooling;
        if (n.Contains("oil")) return Oil;
        if (n.Contains("a/c") || n.Contains("aircon") || n.Contains("air con") || n == "ac" || n.StartsWith("ac ") || n.Contains(" ac ")) return Ac;
        if (n.Contains("engine")) return Engine;
        return null;
    }
}

/// <summary>Signals the tracker can send, stored per vehicle and day.</summary>
public static class SignalNames
{
    /// <summary>External (vehicle battery) voltage, any time.</summary>
    public const string PowerVoltage = "PowerVoltage";
    /// <summary>External voltage while the ignition is off: the battery's resting voltage.</summary>
    public const string RestVoltage = "RestVoltage";
    public const string CoolantTemp = "CoolantTemp";
    public const string EngineHours = "EngineHours";
    /// <summary>OBD fault codes (text, comma separated).</summary>
    public const string FaultCodes = "FaultCodes";
}

public sealed record SignalDay(DateTime Day, string Signal, decimal? Min, decimal? Max, decimal? Last, string? Codes);

public sealed record DailyDriving(DateTime Day, decimal Km, int HarshBrakes);

/// <summary>A closed work order or old maintenance record. <c>Kind</c>: Preventive | Corrective | Emergency.</summary>
public sealed record ServiceEvent(DateTime At, decimal? Km, string Name, decimal Cost, string Kind);

public sealed record DueTaskFact(int ScheduleId, string Name, string Status, string DueText, int ProgressPct);

/// <summary>Everything the rules look at for one vehicle. Missing data stays missing: no defaults are invented.</summary>
public sealed record VehiclePredictionFacts(
    int VehicleId,
    string Plate,
    string? Model,
    decimal CurrentKm,
    IReadOnlyList<SignalDay> Signals,
    IReadOnlyList<DailyDriving> Driving,
    IReadOnlyList<ServiceEvent> Services,
    IReadOnlyList<DueTaskFact> DueTasks,
    IReadOnlyDictionary<string, int> InaccurateFeedback,
    IReadOnlyList<(string Driver, int HarshBrakes)> HarshByDriver,
    decimal? ResaleValue,
    decimal? FleetHarshPer100Km = null);

/// <summary>The company's own average costs per component, from closed work orders (none = not shown).</summary>
public sealed record CompanyCostFacts(
    IReadOnlyDictionary<string, decimal> PlannedAverage,
    IReadOnlyDictionary<string, decimal> UnplannedAverage);

// ── Output ────────────────────────────────────────────────────────────────────────────────────────

/// <summary>One trend line: values oldest → newest (nulls are days without data).</summary>
public sealed record PredictionEvidenceDto(string Label, string Note, IReadOnlyList<decimal?> Series);

/// <summary>
/// A likely failure in the next 30 days. <c>Severity</c>: Critical | High | Medium | Low. Window and confidence come
/// from the data; cost now / if it fails come from the company's own work orders (null when it has none).
/// </summary>
public sealed record PredictionDto(
    string Key,
    int VehicleId,
    string Plate,
    string? Model,
    string Component,
    string Part,
    string Severity,
    string Headline,
    string Window,
    int? WindowFromDays,
    int? WindowToDays,
    int Confidence,
    string IfIgnored,
    string Remaining,
    int LifePct,
    IReadOnlyList<PredictionEvidenceDto> Evidence,
    string Action,
    string? Bundle,
    decimal? CostNow,
    decimal? CostIfFails);

/// <summary>One cell of the component heatmap: 0–100, or null when there is no data.</summary>
public sealed record HeatCellDto(string Component, int? Health);

public sealed record HeatRowDto(int VehicleId, string Plate, string? Model, int? Score, IReadOnlyList<HeatCellDto> Cells);

/// <summary><c>Kind</c>: IntervalTuning | DriverLink | RepairOrReplace.</summary>
public sealed record PredictionInsightDto(string Kind, int VehicleId, string Plate, string Title, string Detail);

/// <summary>How many vehicles sent each signal in the last 7 days.</summary>
public sealed record SignalCoverageDto(string Signal, string Label, int Vehicles, int Total);

public sealed record FleetPredictionsDto(
    string CurrencyCode,
    IReadOnlyList<SignalCoverageDto> Coverage,
    IReadOnlyList<PredictionDto> Predictions,
    IReadOnlyList<HeatRowDto> Heatmap,
    IReadOnlyList<PredictionInsightDto> Insights);

public sealed record PredictionFeedbackDto(int VehicleId, string Component, string Verdict, string? Note);
