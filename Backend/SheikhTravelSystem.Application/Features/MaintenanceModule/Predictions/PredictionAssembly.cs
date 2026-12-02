using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

/// <summary>Builds the AI predictions page, the vehicle health screen and the queue items from the facts (pure).</summary>
public static class PredictionAssembly
{
    public static FleetPredictionsDto Fleet(PredictionFactsBundle bundle, DateTime todayUtc)
    {
        var predictions = new List<PredictionDto>();
        var heat = new List<HeatRowDto>();
        foreach (var v in bundle.Vehicles)
        {
            var mine = PredictionRules.Predict(v, bundle.Costs, todayUtc);
            predictions.AddRange(mine);
            heat.Add(PredictionRules.Heat(v, mine, todayUtc));
        }
        return new FleetPredictionsDto(bundle.CurrencyCode, bundle.Coverage,
            predictions.OrderByDescending(p => PredictionRules.SeverityRank(p.Severity)).ThenBy(p => p.WindowFromDays ?? 0).ToList(),
            heat.OrderBy(h => h.Score ?? 101).ToList(), PredictionRules.Insights(bundle.Vehicles, todayUtc));
    }

    /// <summary>High / Critical predictions and repeated fault codes for the command center queue.</summary>
    public static IReadOnlyList<AttentionItemDto> AttentionItems(PredictionFactsBundle bundle, DateTime todayUtc)
    {
        var items = new List<AttentionItemDto>();
        foreach (var v in bundle.Vehicles)
        {
            foreach (var p in PredictionRules.Predict(v, bundle.Costs, todayUtc).Where(p => PredictionRules.SeverityRank(p.Severity) >= 3))
                items.Add(new AttentionItemDto($"pred:{p.Key}", AttentionSources.Prediction, v.VehicleId, v.Plate, v.Model,
                    p.Window == "Now" ? $"{p.Part}: act now" : $"{p.Part} likely to fail in {p.Window}", p.Headline,
                    p.Severity, todayUtc, AttentionActions.Review, v.VehicleId, null));

            var codes = v.Signals.Where(s => s.Signal == SignalNames.FaultCodes && s.Day >= todayUtc.Date.AddDays(-2) && s.Codes is not null).ToList();
            if (codes.Count > 0)
            {
                var latest = codes.OrderByDescending(s => s.Day).First();
                var repeat = v.Signals.Count(s => s.Signal == SignalNames.FaultCodes && s.Day >= todayUtc.Date.AddDays(-14));
                items.Add(new AttentionItemDto($"dtc:{v.VehicleId}", AttentionSources.FaultCode, v.VehicleId, v.Plate, v.Model,
                    $"Fault {latest.Codes}", repeat > 1 ? $"Seen on {repeat} days in 2 weeks" : "Reported by the engine computer",
                    repeat >= 3 ? AttentionSeverity.Critical : AttentionSeverity.High, latest.Day, AttentionActions.Review, v.VehicleId, null));
            }
        }
        return items;
    }

    public static VehicleHealthDto Health(PredictionFactsBundle bundle, VehicleHealthData data, DateTime todayUtc)
    {
        var v = bundle.Vehicles.Single();
        var predictions = PredictionRules.Predict(v, bundle.Costs, todayUtc);
        var heat = PredictionRules.Heat(v, predictions, todayUtc);
        var notes = new Dictionary<string, string>();
        foreach (var p in predictions) notes[p.Component] = $"{p.Remaining} (prediction)";
        foreach (var t in data.Tasks.Where(t => t.Status != ServiceTaskRules.Upcoming))
            if (Components.FromServiceName(t.Task) is { } comp && !notes.ContainsKey(comp)) notes[comp] = $"{t.Task}: {t.Status switch { "Overdue" => "overdue", _ => "due soon" }}";

        var components = heat.Cells.Select(c => new ComponentLifeDto(c.Component, c.Health,
            notes.TryGetValue(c.Component, out var n) ? n : c.Health is null ? "No data yet" : "OK")).ToList();

        var kmPerDay = PredictionRules.KmPerDay(v);
        var km90 = v.Driving.Sum(d => d.Km);
        var timeline = data.Timeline.Concat(predictions.Select(p => new TimelineItemDto(todayUtc, "Prediction", $"{p.Part}: {p.Window}", p.Headline, null)))
            .OrderByDescending(t => t.At).ToList();

        return new VehicleHealthDto(v.VehicleId, v.Plate, v.Model, data.VehicleCode, data.BranchName, data.DriverName,
            v.CurrentKm, data.EngineHours, kmPerDay is null ? null : Math.Round(kmPerDay.Value), CommandCenterRules.CostPerKm(data.Cost.Last90Days, km90),
            bundle.CurrencyCode, heat.Score, data.Tasks.Any(t => t.Status == ServiceTaskRules.Overdue), data.VehicleStatus == 3, data.ProgramName,
            components, predictions, timeline, data.Tasks, data.Cost, data.Profile, data.Compliance);
    }
}
