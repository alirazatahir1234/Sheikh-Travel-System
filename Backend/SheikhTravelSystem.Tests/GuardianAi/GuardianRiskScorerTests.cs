using FluentAssertions;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianRiskScorerTests
{
    private readonly GuardianRiskScorer _scorer = new();

    [Fact]
    public void Evaluate_LowRiskSingleEvent_ReturnsProtectedLow()
    {
        var result = _scorer.Evaluate(
            eventType: "low_backup_battery",
            baseRulePoints: 20,
            isArmed: false,
            isWithinAuthorizedHours: true,
            recentDistinctEventTypesLast30Min: []);

        result.RiskScore.Should().Be(20);
        result.RiskLevel.Should().Be("Low");
        result.SecurityStatus.Should().Be("Protected");
    }

    [Fact]
    public void Evaluate_ArmedAndAfterHours_EscalatesToHigh()
    {
        var result = _scorer.Evaluate(
            eventType: "unauthorized_ignition",
            baseRulePoints: 40,
            isArmed: true,
            isWithinAuthorizedHours: false,
            recentDistinctEventTypesLast30Min: []);

        // 40 + 15 (armed) + 15 (outside hours) = 70
        result.RiskScore.Should().Be(70);
        result.RiskLevel.Should().Be("High");
        result.SecurityStatus.Should().Be("Warning");
    }

    [Fact]
    public void Evaluate_CorrelatedEvents_EscalatesToCriticalAndCapsAt100()
    {
        var result = _scorer.Evaluate(
            eventType: "power_disconnection",
            baseRulePoints: 55,
            isArmed: true,
            isWithinAuthorizedHours: false,
            recentDistinctEventTypesLast30Min: ["unauthorized_ignition", "night_movement", "geofence_exit"]);

        // 55 + 15 + 15 + 30 = 115 -> clamped to 100
        result.RiskScore.Should().Be(100);
        result.RiskLevel.Should().Be("Critical");
        result.SecurityStatus.Should().Be("Critical");
    }

    [Theory]
    [InlineData(10, 8, 18, true)]
    [InlineData(22, 8, 18, false)]
    [InlineData(23, 22, 6, true)]
    [InlineData(3, 22, 6, true)]
    [InlineData(12, 22, 6, false)]
    [InlineData(15, null, null, true)]
    public void IsWithinAuthorizedHours_HandlesDaytimeAndOvernightWindows(
        int hour, int? start, int? end, bool expected)
    {
        _scorer.IsWithinAuthorizedHours(hour, start, end).Should().Be(expected);
    }
}
