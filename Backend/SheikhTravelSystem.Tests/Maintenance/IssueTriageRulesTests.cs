using FluentAssertions;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Triage;
using Xunit;

namespace SheikhTravelSystem.Tests.Maintenance;

/// <summary>Safety advice comes from fixed rules: the words of the report and the live tracker data.</summary>
public class IssueTriageRulesTests
{
    private static readonly VehicleLiveFacts NoData = new(null, null, null, null, null, 0);
    private static TriageResult T(string text, VehicleLiveFacts? live = null, bool stopped = false, bool passengers = false, bool roadside = false)
        => IssueTriageRules.Triage(new IssueReport(text, stopped, passengers, roadside), live ?? NoData);

    [Fact]
    public void Urdu_overheating_report_with_hot_coolant_says_pull_over_and_engine_off()
    {
        var live = new VehicleLiveFacts(64, true, DateTime.UtcNow, 108, "P0128", 3);
        var r = T("Gaari garam ho rahi hai, temperature ki sui upar ja rahi hai aur AC band ho gaya.", live);
        r.Severity.Should().Be("Critical");
        r.AdviceTitle.Should().Be("Pull over safely and switch off the engine");
        r.AdviceUrdu.Should().Contain("Radiator cap garam mein na kholein");
        r.Facts.Should().Contain(f => f.StartsWith("Coolant 108 °C")).And.Contain("Fault P0128 seen on 3 days this month").And.Contain("Speed 64 km/h");
        r.Breakdown.Should().BeTrue();
    }

    [Fact]
    public void Hot_coolant_alone_wins_over_a_harmless_report()
    {
        T("AC thandi nahi", new VehicleLiveFacts(40, true, DateTime.UtcNow, 110, null, 0)).Severity.Should().Be("Critical");
        T("AC thandi nahi").Severity.Should().Be("Low", "without hot coolant an AC issue is not urgent");
    }

    [Theory]
    [InlineData("engine se dhuan nikal raha hai", "Critical", "Stop now and get everyone out")]
    [InlineData("brake kaam nahi kar rahe", "Critical", "Slow down and stop safely")]
    [InlineData("tyre panchar ho gaya", "High", "Stop safely with hazard lights on")]
    [InlineData("steering bhaari hai", "Critical", "Stop safely")]
    [InlineData("gaari start nahi ho rahi", "Medium", "Do not keep cranking")]
    public void Each_danger_has_its_fixed_instruction(string text, string severity, string title)
    {
        var r = T(text);
        r.Severity.Should().Be(severity);
        r.AdviceTitle.Should().Be(title);
        r.AdviceUrdu.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void The_most_dangerous_match_wins()
        => T("brake fail and smoke from the engine").AdviceTitle.Should().Be("Stop now and get everyone out");

    [Fact]
    public void Unknown_reports_get_a_plain_instruction_and_roadside_help_is_a_breakdown()
    {
        var r = T("ajeeb awaaz aa rahi hai");
        r.Severity.Should().Be("Medium");
        r.Breakdown.Should().BeFalse();
        var help = T("ajeeb awaaz aa rahi hai", roadside: true);
        help.Severity.Should().Be("High");
        help.Breakdown.Should().BeTrue();
        T("gaari start nahi ho rahi", passengers: true).Severity.Should().Be("High", "passengers waiting");
    }

    [Fact]
    public void Stale_or_missing_live_data_is_not_shown()
        => IssueTriageRules.Facts(NoData).Should().BeEmpty();
}
