using System.Globalization;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Triage;

/// <summary>What the vehicle's tracker says right now (each value may be missing).</summary>
public sealed record VehicleLiveFacts(
    decimal? SpeedKmh,
    bool? IgnitionOn,
    DateTime? LastUpdateUtc,
    decimal? CoolantC,
    string? FaultCodesToday,
    int FaultDays30);

/// <summary>The driver's report: free text (typed or spoken, Urdu or English) and two quick answers.</summary>
public sealed record IssueReport(string Text, bool VehicleStopped, bool PassengersOnBoard, bool RoadsideHelp);

/// <summary>
/// <c>Severity</c>: Critical | High | Medium | Low. <c>Category</c> is one of the maintenance issue categories.
/// The advice is fixed text from these rules, in English and Urdu (Roman), never written by an AI model.
/// </summary>
public sealed record TriageResult(
    string Severity,
    string Category,
    string AdviceTitle,
    string AdviceEnglish,
    string AdviceUrdu,
    IReadOnlyList<string> Facts,
    bool Breakdown);

/// <summary>
/// Safety triage for a driver's problem report (design screen 7). Keywords in the report and the live tracker data
/// pick one fixed instruction; the most dangerous match wins. Unknown → a plain "stop where safe if it feels unsafe".
/// </summary>
public static class IssueTriageRules
{
    public const decimal CoolantHotC = 105m;

    private static readonly string[] Fire = ["fire", "smoke", "aag", "dhuan", "dhuwan", "dhoowan", "burning", "jal"];
    private static readonly string[] Brakes = ["brake", "break", "breik", "brek"];
    private static readonly string[] Heat = ["overheat", "garam", "temperature", "temp", "hot", "sui upar", "boil", "pani nikal"];
    private static readonly string[] Tyre = ["tyre", "tire", "puncture", "panchar", "pancher", "flat", "wheel", "pahiya"];
    private static readonly string[] Steering = ["steering", "stearing"];
    private static readonly string[] Start = ["start nahi", "won't start", "wont start", "not starting", "battery", "self", "dead"];
    private static readonly string[] Ac = ["ac ", " ac", "a/c", "aircon", "cooling nahi", "thandi nahi"];

    public static TriageResult Triage(IssueReport report, VehicleLiveFacts live)
    {
        var t = $" {report.Text.ToLowerInvariant()} ";
        var facts = Facts(live);
        var hot = live.CoolantC is >= CoolantHotC;

        if (Has(t, Fire))
            return new("Critical", "Engine", "Stop now and get everyone out",
                "Stop where it is safe, switch off the engine and get everyone out of the vehicle. Do not open the bonnet if there is smoke or fire.",
                "Gaari foran mehfooz jagah roken, engine band karein aur sab log bahar nikal jayein. Dhuan ya aag ho to bonnet na kholein.",
                facts, true);

        if (Has(t, Brakes))
            return new("Critical", "Brake", "Slow down and stop safely",
                "Slow down gently, keep a long distance, and stop where it is safe. Do not continue driving until the brakes are checked.",
                "Aahista karein, aagay wali gaari se faasla rakhein aur mehfooz jagah ruk jayein. Brake check hone tak gaari na chalayein.",
                facts, true);

        if (hot || Has(t, Heat))
            return new(hot ? "Critical" : "High", "Engine", "Pull over safely and switch off the engine",
                "Pull over safely and switch off the engine. Do not open the radiator cap while it is hot.",
                "Gaari side pe roken aur engine band karein. Radiator cap garam mein na kholein.",
                facts, hot || report.VehicleStopped);

        if (Has(t, Steering))
            return new("Critical", "Other", "Stop safely",
                "Slow down and stop where it is safe. Do not drive with a steering problem.",
                "Aahista karke mehfooz jagah ruk jayein. Steering kharab ho to gaari na chalayein.",
                facts, true);

        if (Has(t, Tyre))
            return new("High", "Tire", "Stop safely with hazard lights on",
                "Turn on the hazard lights and stop away from traffic. Do not drive on a flat or damaged tyre.",
                "Hazard lights on karein aur traffic se hat kar ruk jayein. Panchar ya khrab tyre par gaari na chalayein.",
                facts, true);

        if (Has(t, Start))
            return new(report.PassengersOnBoard ? "High" : "Medium", "Battery", "Do not keep cranking",
                "Try to start at most three times, a minute apart. Then wait for help; cranking longer drains the battery.",
                "Zyada se zyada teen dafa, aik aik minute baad start karein. Phir madad ka intezar karein; zyada self maarne se battery khatam hoti hai.",
                facts, report.VehicleStopped);

        if (Has(t, Ac))
            return new("Low", "AC", "Safe to continue",
                "You can continue the trip. The workshop will look at the AC.",
                "Aap safar jari rakh sakte hain. Workshop AC check karegi.",
                facts, false);

        var severity = report.RoadsideHelp || report.VehicleStopped ? "High" : string.IsNullOrWhiteSpace(live.FaultCodesToday) ? "Medium" : "High";
        return new(severity, "Other", "Your manager has been told",
            "If the vehicle feels unsafe, stop where it is safe and wait. Your manager and the workshop have your report.",
            "Agar gaari mehfooz na lage to mehfooz jagah ruk kar intezar karein. Aap ki report manager aur workshop tak pohanch gayi hai.",
            facts, report.RoadsideHelp || report.VehicleStopped);
    }

    /// <summary>Request priority for the maintenance request the report creates.</summary>
    public static string Priority(string severity) => severity switch { "Critical" => "Critical", "High" => "High", "Low" => "Low", _ => "Medium" };

    /// <summary>The live facts worth showing to the driver, in plain words.</summary>
    public static IReadOnlyList<string> Facts(VehicleLiveFacts live)
    {
        var list = new List<string>();
        if (live.CoolantC is { } c)
            list.Add(c >= CoolantHotC ? $"Coolant {c:0} °C and high (normal 85–95 °C)" : $"Coolant {c:0} °C");
        if (!string.IsNullOrWhiteSpace(live.FaultCodesToday))
            list.Add(live.FaultDays30 > 1 ? $"Fault {live.FaultCodesToday} seen on {live.FaultDays30} days this month" : $"Fault {live.FaultCodesToday} today");
        if (live.SpeedKmh is { } s && live.LastUpdateUtc is not null)
            list.Add(s >= 3 ? $"Speed {s.ToString("0", CultureInfo.InvariantCulture)} km/h" : live.IgnitionOn == true ? "Stopped, engine on" : "Stopped");
        return list;
    }

    private static bool Has(string text, string[] words) => words.Any(w => text.Contains(w, StringComparison.Ordinal));
}
