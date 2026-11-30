using System.Text.Json;
using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;
using Xunit;

namespace SheikhTravelSystem.Tests.Maintenance;

/// <summary>Rule-based predictions: each one needs real evidence; without it there is no prediction.</summary>
public class MaintenancePredictionRulesTests
{
    private static readonly DateTime Today = new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
    private static readonly CompanyCostFacts NoCosts = new(new Dictionary<string, decimal>(), new Dictionary<string, decimal>());

    private static VehiclePredictionFacts Vehicle(
        IEnumerable<SignalDay>? signals = null, IEnumerable<DailyDriving>? driving = null, IEnumerable<ServiceEvent>? services = null,
        IEnumerable<DueTaskFact>? tasks = null, Dictionary<string, int>? feedback = null, decimal km = 16_410, decimal? fleetHarsh = null,
        IEnumerable<(string, int)>? byDriver = null, decimal? resale = null)
        => new(1, "LEB-8825", "Toyota Corolla 2023", km, (signals ?? []).ToList(), (driving ?? []).ToList(), (services ?? []).ToList(),
            (tasks ?? []).ToList(), feedback ?? new Dictionary<string, int>(), (byDriver ?? []).ToList(), resale, fleetHarsh);

    private static IEnumerable<SignalDay> Rest(params decimal[] volts) =>
        volts.Select((v, i) => new SignalDay(Today.AddDays(i - volts.Length + 1), SignalNames.RestVoltage, v, v, v, null));

    private static IEnumerable<DailyDriving> Days(decimal kmPerDay, int harshPerDay, int days = 30) =>
        Enumerable.Range(0, days).Select(i => new DailyDriving(Today.AddDays(i - days + 1), kmPerDay, harshPerDay));

    [Fact]
    public void No_signal_no_record_means_no_prediction()
    {
        PredictionRules.Predict(Vehicle(), NoCosts, Today).Should().BeEmpty();
        var heat = PredictionRules.Heat(Vehicle(), [], Today);
        heat.Score.Should().BeNull();
        heat.Cells.Should().OnlyContain(c => c.Health == null, "every cell says No data");
    }

    [Fact]
    public void A_falling_resting_voltage_predicts_the_battery_with_its_evidence()
    {
        var v = Vehicle(Rest(12.45m, 12.40m, 12.34m, 12.30m, 12.25m, 12.20m, 12.16m, 12.12m, 12.08m));
        var p = PredictionRules.Battery(v, NoCosts, Today);
        p.Should().NotBeNull();
        p!.Component.Should().Be(Components.Battery);
        p.WindowFromDays.Should().BeGreaterThan(0).And.BeLessThan(30);
        p.Evidence.First().Series.Should().HaveCount(30);
        p.Evidence.Should().Contain(e => e.Label.Contains("No battery replacement on record"));
        p.CostNow.Should().BeNull("the company has no battery jobs to price it from");
    }

    [Fact]
    public void A_healthy_or_too_short_voltage_history_predicts_nothing()
    {
        PredictionRules.Battery(Vehicle(Rest(12.6m, 12.6m, 12.61m, 12.6m, 12.62m, 12.6m)), NoCosts, Today).Should().BeNull();
        PredictionRules.Battery(Vehicle(Rest(11.5m, 11.5m, 11.5m)), NoCosts, Today).Should().BeNull("fewer than 5 days of data");
    }

    [Fact]
    public void A_battery_below_the_replace_line_is_now()
    {
        var p = PredictionRules.Battery(Vehicle(Rest(11.8m, 11.75m, 11.7m, 11.65m, 11.6m)), NoCosts, Today)!;
        p.Window.Should().Be("Now");
        p.Severity.Should().Be("Critical");
    }

    [Fact]
    public void Brake_pads_need_a_job_on_record_and_wear_faster_with_harsh_braking()
    {
        var driving = Days(80, 3).ToList();
        PredictionRules.WearPart(Vehicle(driving: driving), NoCosts, Today, Components.Brakes, "Front brake pads", PredictionRules.PadLifeKm, "x", "y")
            .Should().BeNull("no pad job on record: no guessing");

        var services = new[] { new ServiceEvent(Today.AddMonths(-6), 2_000, "Front brake pads", 9_500, "Preventive") };
        // 14,410 km since; 35,000 / 2.5 = 14,000 km life → already used up.
        var p = PredictionRules.WearPart(Vehicle(driving: driving, services: services, fleetHarsh: 1.5m), NoCosts, Today,
            Components.Brakes, "Front brake pads", PredictionRules.PadLifeKm, "Rotor damage", "Replace pads");
        p.Should().NotBeNull();
        p!.Window.Should().Be("Now");
        p.Evidence.Should().Contain(e => e.Label.StartsWith("Harsh braking"));
        PredictionRules.HarshRatio(Vehicle(driving: driving, fleetHarsh: 1.5m)).Should().Be(2.5m);
    }

    [Fact]
    public void Repeated_thermostat_codes_are_critical_cooling()
    {
        var codes = new[] { 1, 5, 9 }.Select(d => new SignalDay(Today.AddDays(-d), SignalNames.FaultCodes, null, null, null, "P0128"));
        var p = PredictionRules.Cooling(Vehicle(codes), NoCosts, Today)!;
        p.Severity.Should().Be("Critical");
        p.Headline.Should().Contain("P0128");
        PredictionRules.Cooling(Vehicle(codes.Take(1)), NoCosts, Today).Should().BeNull("one occurrence is not a pattern");
    }

    [Fact]
    public void Other_codes_seen_on_three_days_are_an_engine_warning()
    {
        var codes = new[] { 1, 3, 6 }.Select(d => new SignalDay(Today.AddDays(-d), SignalNames.FaultCodes, null, null, null, "P0301"));
        PredictionRules.EngineFaults(Vehicle(codes), NoCosts, Today)!.Part.Should().Be("Engine · P0301");
    }

    [Fact]
    public void Feedback_lowers_confidence_and_two_flags_silence_the_rule()
    {
        var signals = Rest(12.45m, 12.40m, 12.34m, 12.30m, 12.25m, 12.20m, 12.16m, 12.12m, 12.08m).ToList();
        var plain = PredictionRules.Predict(Vehicle(signals), NoCosts, Today).Single();
        var once = PredictionRules.Predict(Vehicle(signals, feedback: new() { [Components.Battery] = 1 }), NoCosts, Today).Single();
        once.Confidence.Should().Be(plain.Confidence - 20);
        PredictionRules.Predict(Vehicle(signals, feedback: new() { [Components.Battery] = 2 }), NoCosts, Today).Should().BeEmpty();
    }

    [Fact]
    public void Cost_now_and_if_it_fails_come_from_the_companys_own_jobs_and_bundle_names_another_due_task()
    {
        var costs = new CompanyCostFacts(new Dictionary<string, decimal> { [Components.Battery] = 18_000 },
            new Dictionary<string, decimal> { [Components.Battery] = 26_000 });
        var tasks = new[] { new DueTaskFact(9, "Engine oil & filter", "Overdue", "Overdue 410 km", 100) };
        var p = PredictionRules.Battery(Vehicle(Rest(12.45m, 12.40m, 12.34m, 12.30m, 12.25m, 12.20m, 12.16m, 12.12m, 12.08m), tasks: tasks), costs, Today)!;
        p.CostNow.Should().Be(18_000);
        p.CostIfFails.Should().Be(26_000);
        p.Bundle.Should().Contain("Engine oil & filter is overdue");
    }

    [Fact]
    public void Insights_need_their_data()
    {
        var harsh = Vehicle(driving: Days(80, 3), fleetHarsh: 1.0m);
        PredictionRules.Insights([harsh], Today).Should().ContainSingle(i => i.Kind == "IntervalTuning");

        var driver = Vehicle(byDriver: [("Kashif Butt", 18), ("Ali", 4)]);
        PredictionRules.Insights([driver], Today).Should().ContainSingle(i => i.Kind == "DriverLink").Which.Detail.Should().Contain("82%");

        var costly = Vehicle(services: [new ServiceEvent(Today.AddMonths(-2), null, "Gearbox repair", 900_000, "Corrective")], resale: 2_000_000);
        PredictionRules.Insights([costly], Today).Should().ContainSingle(i => i.Kind == "RepairOrReplace");
        PredictionRules.Insights([costly with { ResaleValue = null }], Today).Should().BeEmpty("no resale value entered");
    }

    [Theory]
    [InlineData("Engine oil & filter", Components.Oil)]
    [InlineData("Front brake pad set", Components.Brakes)]
    [InlineData("Tyre rotation", Components.Tyres)]
    [InlineData("Replace 12 V battery", Components.Battery)]
    [InlineData("Thermostat and gasket", Components.Cooling)]
    [InlineData("AC service", Components.Ac)]
    [InlineData("Wash", null)]
    public void Service_names_map_to_components(string name, string? component) => Components.FromServiceName(name).Should().Be(component);

    [Fact]
    public void Tracker_attributes_become_signals_and_glitches_are_dropped()
    {
        static TraccarPositionAttributes Attrs(decimal? power = null, decimal? hours = null, decimal? coolant = null, string? dtcs = null) =>
            new(null, null, null, null, null, null, null, Power: power, Hours: hours, CoolantTemp: coolant,
                Dtcs: dtcs is null ? null : JsonDocument.Parse(JsonSerializer.Serialize(dtcs)).RootElement);

        var r = VehicleSignalRules.Extract(Attrs(12.3m, 1_483_200_000m, 92m, "P0128 P0301 junk"), ignition: false);
        r.Should().Contain(x => x.Signal == SignalNames.PowerVoltage && x.Value == 12.3m);
        r.Should().Contain(x => x.Signal == SignalNames.RestVoltage, "ignition off = resting voltage");
        r.Should().Contain(x => x.Signal == SignalNames.EngineHours && x.Value == 412m);
        r.Should().Contain(x => x.Signal == SignalNames.CoolantTemp && x.Value == 92m);
        r.Should().Contain(x => x.Signal == SignalNames.FaultCodes && x.Codes == "P0128,P0301");

        VehicleSignalRules.Extract(Attrs(0.4m, null, 400m, "none"), ignition: true).Should().BeEmpty();
        VehicleSignalRules.Extract(Attrs(12.3m), ignition: true).Should().NotContain(x => x.Signal == SignalNames.RestVoltage);
        VehicleSignalRules.MergeCodes("P0128", "P0301,P0128").Should().Be("P0128,P0301");
    }
}
