using System.Globalization;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

/// <summary>
/// Rule-based predictive maintenance (the user's choice: rules on real data, no AI-written numbers). Every prediction
/// names its evidence; a vehicle without the needed signal or service record gets no prediction for that part.
/// "Not accurate" feedback lowers confidence for that vehicle and part, and two of them in 30 days silence it.
/// </summary>
public static class PredictionRules
{
    public const int HorizonDays = 30;
    public const decimal RestVoltageReplaceBelow = 11.9m;
    public const decimal RestVoltageHealthy = 12.4m;
    public const decimal PadLifeKm = 35_000m;
    public const decimal TyreLifeKm = 45_000m;
    public const decimal CoolantHotC = 105m;

    /// <summary>OBD codes about the thermostat / coolant temperature circuit.</summary>
    public static readonly IReadOnlySet<string> CoolingCodes =
        new HashSet<string>(["P0115", "P0116", "P0117", "P0118", "P0119", "P0125", "P0128", "P0217"], StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<PredictionDto> Predict(VehiclePredictionFacts v, CompanyCostFacts costs, DateTime todayUtc)
    {
        var list = new List<PredictionDto>();
        void Add(PredictionDto? p)
        {
            if (p is null) return;
            var flags = v.InaccurateFeedback.TryGetValue(p.Component, out var n) ? n : 0;
            if (flags >= 2) return;
            list.Add(p with { Confidence = Math.Max(10, p.Confidence - 20 * flags) });
        }

        Add(Battery(v, costs, todayUtc));
        Add(WearPart(v, costs, todayUtc, Components.Brakes, "Front brake pads", PadLifeKm, "Rotor damage",
            "Inspect and replace the brake pads; measure rotor thickness."));
        Add(WearPart(v, costs, todayUtc, Components.Tyres, "Tyres", TyreLifeKm, "Blow-out risk",
            "Check tread depth and replace the worn tyres."));
        Add(Cooling(v, costs, todayUtc));
        Add(EngineFaults(v, costs, todayUtc));

        return list
            .OrderByDescending(p => SeverityRank(p.Severity))
            .ThenBy(p => p.WindowFromDays ?? 0)
            .ToList();
    }

    // ── Battery ──────────────────────────────────────────────────────────────────────────────────

    public static PredictionDto? Battery(VehiclePredictionFacts v, CompanyCostFacts costs, DateTime today)
    {
        var rest = Series(v, SignalNames.RestVoltage, d => d.Min ?? d.Last, today);
        var days = rest.Count(x => x is not null);
        if (days < 5) return null;

        var recent = rest.Where(x => x is not null).TakeLast(3).Select(x => x!.Value).ToList();
        var latest = recent.Average();
        var slope = Slope(rest);
        if (latest >= RestVoltageHealthy && slope >= -0.005m) return null;

        int? from, to;
        string window, severity;
        if (latest < RestVoltageReplaceBelow) { from = 0; to = 7; window = "Now"; severity = latest < 11.7m ? "Critical" : "High"; }
        else if (slope < 0)
        {
            var d = (int)Math.Round((latest - RestVoltageReplaceBelow) / -slope);
            if (d > HorizonDays) return null;
            from = Math.Max(1, (int)(d * 0.7m)); to = Math.Max(from.Value + 1, (int)Math.Ceiling(d * 1.3m));
            window = $"{from}–{to} days"; severity = d <= 14 ? "High" : "Medium";
        }
        else return null;

        var lowest = Series(v, SignalNames.PowerVoltage, d => d.Min, today);
        var replaced = LastService(v, Components.Battery);
        var evidence = new List<PredictionEvidenceDto>
        {
            new($"Resting voltage {Fmt(rest.First(x => x is not null)!.Value)} V → {Fmt(latest)} V",
                "Engine off, per day, last 30 days; healthy is 12.4 V or more", rest)
        };
        if (lowest.Any(x => x is not null))
            evidence.Add(new($"Lowest voltage of the day {Fmt(lowest.Where(x => x is not null).Min()!.Value)} V", "Includes starting the engine", lowest));
        evidence.Add(new(replaced is null ? "No battery replacement on record" : $"Battery replaced {MonthsAgo(replaced.At, today)} months ago",
            replaced is null ? "From work orders and the maintenance log" : $"On {replaced.At:d MMM yyyy}", []));

        return Make(v, costs, Components.Battery, "Battery", severity,
            "The battery's resting voltage keeps dropping; it may not start the engine soon.",
            window, from, to, Confidence(days, 40), "No-start",
            latest < RestVoltageReplaceBelow ? "Act now" : $"~{(to + from) / 2} days",
            (int)Math.Clamp(Math.Round((latest - 11.6m) / (12.6m - 11.6m) * 100), 0, 100),
            evidence, "Test the battery and replace it during a planned stop.");
    }

    // ── Brake pads, tyres ────────────────────────────────────────────────────────────────────────

    public static PredictionDto? WearPart(VehiclePredictionFacts v, CompanyCostFacts costs, DateTime today,
        string component, string part, decimal baseLifeKm, string ifIgnored, string action)
    {
        var last = LastService(v, component);
        if (last?.Km is null) return null; // no job on record: no guessing
        var kmPerDay = KmPerDay(v);
        if (kmPerDay is null or <= 0) return null;

        var ratio = HarshRatio(v);
        var life = component == Components.Brakes && ratio is > 1 ? baseLifeKm / ratio.Value : baseLifeKm;
        var since = Math.Max(0, v.CurrentKm - last.Km.Value);
        var left = life - since;
        var lifePct = (int)Math.Clamp(Math.Round(100 * left / life), 0, 100);
        var daysLeft = left <= 0 ? 0 : (int)Math.Round(left / kmPerDay.Value);
        if (daysLeft > HorizonDays && lifePct > 25) return null;

        var from = Math.Max(0, (int)(daysLeft * 0.7m));
        var to = Math.Max(from + 1, (int)Math.Ceiling(daysLeft * 1.3m));
        var severity = left <= 0 ? "High" : daysLeft <= 10 ? "High" : "Medium";

        var evidence = new List<PredictionEvidenceDto>
        {
            new($"{Fmt0(since)} km since the last {part.ToLowerInvariant()} job", $"On {last.At:d MMM yyyy} at {Fmt0(last.Km.Value)} km",
                []),
            new($"About {Fmt0(kmPerDay.Value)} km a day", "Tracker distance, last 30 days", v.Driving.Select(d => (decimal?)d.Km).ToList()),
        };
        if (component == Components.Brakes && ratio is not null)
            evidence.Add(new($"Harsh braking {ratio.Value.ToString("0.0", CultureInfo.InvariantCulture)}× the fleet average",
                "Per 100 km, last 30 days", v.Driving.Select(d => (decimal?)d.HarshBrakes).ToList()));

        var headline = component == Components.Brakes && ratio is > 1.2m
            ? $"{part} were fitted {Fmt0(since)} km ago and this vehicle brakes hard more than the fleet average."
            : $"{part} were fitted {Fmt0(since)} km ago; at this pace they reach the end of their life soon.";
        return Make(v, costs, component, part, severity, headline,
            left <= 0 ? "Now" : $"{from}–{to} days", left <= 0 ? 0 : from, left <= 0 ? 7 : to,
            Confidence(v.Driving.Count(d => d.Km > 0), 35), ifIgnored,
            left <= 0 ? "Due now" : $"~{Fmt0(left)} km", lifePct, evidence, action);
    }

    // ── Cooling ──────────────────────────────────────────────────────────────────────────────────

    public static PredictionDto? Cooling(VehiclePredictionFacts v, CompanyCostFacts costs, DateTime today)
    {
        var since = today.Date.AddDays(-14);
        var codeDays = v.Signals.Where(s => s.Signal == SignalNames.FaultCodes && s.Day >= since)
            .Select(s => (s.Day, Codes: Codes(s.Codes).Where(CoolingCodes.Contains).ToList()))
            .Where(x => x.Codes.Count > 0).ToList();
        var coolant = Series(v, SignalNames.CoolantTemp, d => d.Max, today);
        var hotDays = coolant.TakeLast(7).Count(x => x >= CoolantHotC);

        if (codeDays.Count < 2 && hotDays < 2) return null;

        var critical = hotDays >= 2 || codeDays.Count >= 3;
        var code = codeDays.SelectMany(x => x.Codes).GroupBy(c => c, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
        var evidence = new List<PredictionEvidenceDto>();
        if (codeDays.Count > 0)
            evidence.Add(new($"{code} on {codeDays.Count} days in 2 weeks", "Coolant / thermostat fault code from the engine computer",
                Enumerable.Range(0, 14).Select(i => (decimal?)(codeDays.Any(c => c.Day == since.AddDays(i + 1)) ? 1 : 0)).ToList()));
        if (coolant.Any(x => x is not null))
            evidence.Add(new($"Hottest coolant {Fmt0(coolant.Where(x => x is not null).Max()!.Value)} °C", "Per day, last 30 days; normal is 85–95 °C", coolant));

        return Make(v, costs, Components.Cooling, "Cooling · thermostat", critical ? "Critical" : "High",
            hotDays >= 2 ? "The engine is running hot on several days." : $"Fault {code} keeps coming back.",
            critical ? "Now" : "0–14 days", 0, critical ? 7 : 14, Confidence(codeDays.Count * 3 + coolant.Count(x => x is not null), 45),
            "Overheating", "Act now", critical ? 6 : 20, evidence, "Check the thermostat and coolant level; flush the coolant.");
    }

    // ── Other engine faults ──────────────────────────────────────────────────────────────────────

    public static PredictionDto? EngineFaults(VehiclePredictionFacts v, CompanyCostFacts costs, DateTime today)
    {
        var since = today.Date.AddDays(-14);
        var repeated = v.Signals.Where(s => s.Signal == SignalNames.FaultCodes && s.Day >= since)
            .SelectMany(s => Codes(s.Codes).Where(c => !CoolingCodes.Contains(c)).Select(c => (s.Day, Code: c)))
            .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Code: g.Key, Days: g.Select(x => x.Day).Distinct().Count()))
            .Where(x => x.Days >= 3)
            .OrderByDescending(x => x.Days).ToList();
        if (repeated.Count == 0) return null;
        var top = repeated[0];
        return Make(v, costs, Components.Engine, $"Engine · {top.Code}", "Medium",
            $"Fault {top.Code} came back on {top.Days} days in 2 weeks.", "0–30 days", 0, HorizonDays,
            Confidence(top.Days * 3, 40), "Breakdown", "Read the code",
            Math.Max(10, 100 - 15 * repeated.Count),
            [new($"{string.Join(", ", repeated.Select(r => r.Code))}", "Fault codes seen on 3 or more days", [])],
            $"Read fault {top.Code} with a scanner at the next stop.");
    }

    // ── Heatmap and insights ─────────────────────────────────────────────────────────────────────

    public static HeatRowDto Heat(VehiclePredictionFacts v, IReadOnlyList<PredictionDto> predictions, DateTime today)
    {
        int? FromPrediction(string component) => predictions.Where(p => p.Component == component).Select(p => (int?)p.LifePct).Min();

        int? battery = FromPrediction(Components.Battery);
        if (battery is null)
        {
            var rest = Series(v, SignalNames.RestVoltage, d => d.Min ?? d.Last, today).Where(x => x is not null).TakeLast(3).ToList();
            if (rest.Count > 0) battery = (int)Math.Clamp(Math.Round((rest.Average()!.Value - 11.6m) / 1.0m * 100), 0, 100);
        }

        int? Wear(string component, decimal life)
        {
            var p = FromPrediction(component);
            if (p is not null) return p;
            var last = LastService(v, component);
            if (last?.Km is null) return null;
            var used = Math.Max(0, v.CurrentKm - last.Km.Value);
            return (int)Math.Clamp(Math.Round(100 * (life - used) / life), 0, 100);
        }

        int? cooling = FromPrediction(Components.Cooling);
        if (cooling is null && v.Signals.Any(s => s.Signal is SignalNames.CoolantTemp or SignalNames.FaultCodes)) cooling = 90;

        int? engine = FromPrediction(Components.Engine);
        if (engine is null && v.Signals.Any(s => s.Signal == SignalNames.FaultCodes)) engine = 92;

        var oilTask = v.DueTasks.FirstOrDefault(t => Components.FromServiceName(t.Name) == Components.Oil);
        int? oil = oilTask is null ? null : Math.Clamp(100 - oilTask.ProgressPct, 0, 100);

        var acLast = LastService(v, Components.Ac);
        int? ac = acLast is null ? null : (int)Math.Clamp(Math.Round(100 - (today - acLast.At).TotalDays / 365 * 100), 0, 100);

        var cells = new List<HeatCellDto>
        {
            new(Components.Engine, engine), new(Components.Battery, battery), new(Components.Brakes, Wear(Components.Brakes, PadLifeKm)),
            new(Components.Tyres, Wear(Components.Tyres, TyreLifeKm)), new(Components.Cooling, cooling), new(Components.Oil, oil), new(Components.Ac, ac)
        };
        var known = cells.Where(c => c.Health is not null).Select(c => c.Health!.Value).ToList();
        return new HeatRowDto(v.VehicleId, v.Plate, v.Model, known.Count == 0 ? null : (int)Math.Round(known.Average()), cells);
    }

    public static IReadOnlyList<PredictionInsightDto> Insights(IReadOnlyList<VehiclePredictionFacts> fleet, DateTime today)
    {
        var list = new List<PredictionInsightDto>();
        foreach (var v in fleet)
        {
            if (HarshRatio(v) is { } r && r >= 1.8m)
                list.Add(new("IntervalTuning", v.VehicleId, v.Plate, $"{v.Plate} wears brakes about {r.ToString("0.0", CultureInfo.InvariantCulture)}× faster",
                    "Harsh braking is well above the fleet average. Shorten its brake inspection interval in its service program."));

            var total = v.HarshByDriver.Sum(d => d.HarshBrakes);
            if (total >= 10 && v.HarshByDriver.OrderByDescending(d => d.HarshBrakes).FirstOrDefault() is { HarshBrakes: > 0 } top
                && top.HarshBrakes >= total * 0.6m)
                list.Add(new("DriverLink", v.VehicleId, v.Plate, $"Brake wear on {v.Plate} follows one driver",
                    $"{top.Driver} accounts for {Math.Round(100m * top.HarshBrakes / total)}% of its harsh braking in 30 days. Coaching is cheaper than pads."));

            if (v.ResaleValue is > 0)
            {
                var repairs = v.Services.Where(s => s.At >= today.AddMonths(-12) && s.Kind != "Preventive").Sum(s => s.Cost);
                if (repairs >= v.ResaleValue.Value * 0.4m)
                    list.Add(new("RepairOrReplace", v.VehicleId, v.Plate, $"{v.Plate} repair cost is high for its value",
                        $"Repairs in the last 12 months are {Math.Round(100 * repairs / v.ResaleValue.Value)}% of its resale value. Compare the cost of keeping it with replacing it."));
            }
        }
        return list;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────────────

    public static int SeverityRank(string s) => s switch { "Critical" => 4, "High" => 3, "Medium" => 2, _ => 1 };

    /// <summary>A value per day for the last 30 days (oldest first), null on days without data.</summary>
    public static IReadOnlyList<decimal?> Series(VehiclePredictionFacts v, string signal, Func<SignalDay, decimal?> pick, DateTime today)
    {
        var byDay = v.Signals.Where(s => s.Signal == signal).GroupBy(s => s.Day.Date).ToDictionary(g => g.Key, g => pick(g.Last()));
        return Enumerable.Range(0, HorizonDays).Select(i => today.Date.AddDays(i - HorizonDays + 1))
            .Select(d => byDay.TryGetValue(d, out var x) ? x : null).ToList();
    }

    /// <summary>Least-squares slope per day over the non-null points.</summary>
    public static decimal Slope(IReadOnlyList<decimal?> series)
    {
        var pts = series.Select((y, i) => (x: (decimal)i, y)).Where(p => p.y is not null).Select(p => (p.x, y: p.y!.Value)).ToList();
        if (pts.Count < 2) return 0;
        var mx = pts.Average(p => p.x); var my = pts.Average(p => p.y);
        var num = pts.Sum(p => (p.x - mx) * (p.y - my));
        var den = pts.Sum(p => (p.x - mx) * (p.x - mx));
        return den == 0 ? 0 : num / den;
    }

    public static decimal? KmPerDay(VehiclePredictionFacts v)
    {
        var days = v.Driving.Where(d => d.Km > 0).ToList();
        return days.Count < 3 ? null : v.Driving.Sum(d => d.Km) / Math.Max(1, v.Driving.Count);
    }

    /// <summary>This vehicle's harsh brakes per 100 km over the fleet's (null without enough km or a fleet figure).</summary>
    public static decimal? HarshRatio(VehiclePredictionFacts v)
    {
        var km = v.Driving.Sum(d => d.Km);
        if (km < 100 || v.FleetHarshPer100Km is not > 0) return null;
        return Math.Round(v.Driving.Sum(d => d.HarshBrakes) * 100m / km / v.FleetHarshPer100Km.Value, 2);
    }

    public static ServiceEvent? LastService(VehiclePredictionFacts v, string component) =>
        v.Services.Where(s => Components.FromServiceName(s.Name) == component).OrderByDescending(s => s.At).FirstOrDefault();

    public static IEnumerable<string> Codes(string? text) =>
        (text ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(c => c.Length is >= 4 and <= 8).Select(c => c.ToUpperInvariant()).Distinct();

    /// <summary>More days of data, more confidence; never above 90%.</summary>
    public static int Confidence(int dataPoints, int floor) => Math.Clamp(floor + 2 * dataPoints, floor, 90);

    private static PredictionDto Make(VehiclePredictionFacts v, CompanyCostFacts costs, string component, string part, string severity,
        string headline, string window, int? from, int? to, int confidence, string ifIgnored, string remaining, int lifePct,
        IReadOnlyList<PredictionEvidenceDto> evidence, string action)
    {
        var bundle = v.DueTasks
            .Where(t => t.Status != "Upcoming" && Components.FromServiceName(t.Name) != component)
            .Select(t => $"{t.Name} is {(t.Status == "Overdue" ? "overdue" : "due soon")} ({t.DueText}): book both in one visit.")
            .FirstOrDefault();
        return new PredictionDto($"{v.VehicleId}:{component}", v.VehicleId, v.Plate, v.Model, component, part, severity, headline,
            window, from, to, confidence, ifIgnored, remaining, lifePct, evidence, action, bundle,
            costs.PlannedAverage.TryGetValue(component, out var now) ? now : null,
            costs.UnplannedAverage.TryGetValue(component, out var fail) ? fail : null);
    }

    private static int MonthsAgo(DateTime at, DateTime today) => Math.Max(0, (today.Year - at.Year) * 12 + today.Month - at.Month);
    private static string Fmt(decimal v) => v.ToString("0.0", CultureInfo.InvariantCulture);
    private static string Fmt0(decimal v) => v.ToString("#,0", CultureInfo.InvariantCulture);
}
