using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class GpsCommandPolicyTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);
    private static readonly CommandCenterSettings Defaults = CommandCenterSettings.Default;

    [Fact]
    public void Cutoff_allowed_when_fresh_fix_and_below_limit()
    {
        var d = GpsCommandPolicy.EvaluateCutoff(Now.AddMinutes(-1), 4m, Now, Defaults);
        Assert.True(d.Allowed);
        Assert.Null(d.Reason);
    }

    [Fact]
    public void Cutoff_armed_when_at_or_above_limit()
    {
        var d = GpsCommandPolicy.EvaluateCutoff(Now.AddSeconds(-20), 10m, Now, Defaults);
        Assert.Equal(CutoffOutcome.Arm, d.Outcome);
        Assert.Contains("Moving at 10 km/h", d.Reason);
    }

    [Fact]
    public void Cutoff_armed_when_position_is_stale_even_if_speed_was_zero()
    {
        var d = GpsCommandPolicy.EvaluateCutoff(Now.AddMinutes(-11), 0m, Now, Defaults);
        Assert.Equal(CutoffOutcome.Arm, d.Outcome);
        Assert.Contains("11 min old", d.Reason);
    }

    [Fact]
    public void Cutoff_armed_when_no_position()
    {
        var d = GpsCommandPolicy.EvaluateCutoff(null, null, Now, Defaults);
        Assert.Equal(CutoffOutcome.Arm, d.Outcome);
    }

    [Fact]
    public void Cutoff_uses_company_speed_limit()
    {
        var strict = Defaults with { EngineCutoffMaxSpeedKmh = 5m };
        Assert.False(GpsCommandPolicy.EvaluateCutoff(Now, 6m, Now, strict).Allowed);
        Assert.True(GpsCommandPolicy.EvaluateCutoff(Now, 6m, Now, Defaults).Allowed);
    }

    [Theory]
    [InlineData("engineStop", CommandRisk.Critical)]
    [InlineData("relayOn", CommandRisk.Critical)]
    [InlineData("engineResume", CommandRisk.Caution)]
    [InlineData("restart", CommandRisk.Caution)]
    [InlineData("positionSingle", CommandRisk.Safe)]
    [InlineData("status", CommandRisk.Safe)]
    public void Risk_levels(string type, CommandRisk expected)
        => Assert.Equal(expected, GpsCommandPolicy.RiskOf(type));

    [Fact]
    public void Critical_commands_are_not_allowed_in_bulk()
    {
        Assert.False(GpsCommandPolicy.AllowedInBulk("engineStop"));
        Assert.True(GpsCommandPolicy.AllowedInBulk("positionSingle"));
    }

    [Theory]
    [InlineData("engineStop", 10)]
    [InlineData("engineResume", 30)]
    [InlineData("heartbeat", 720)]
    [InlineData("positionSingle", 5)]
    public void Expiry_minutes(string type, int expected)
        => Assert.Equal(expected, GpsCommandPolicy.ExpiryMinutes(type, Defaults));

    [Fact]
    public void Relay_counts_as_engine_safety_only_when_wired_as_immobiliser()
    {
        Assert.True(GpsCommandPolicy.IsEngineSafetyCommand("engineStop", null));
        Assert.False(GpsCommandPolicy.IsEngineSafetyCommand("positionSingle", null));
    }

    [Fact]
    public void Normalized_clamps_unsafe_values()
    {
        var s = new CommandCenterSettings(EngineCutoffMaxSpeedKmh: 500m, MaxPositionAgeMinutes: 0).Normalized();
        Assert.Equal(50m, s.EngineCutoffMaxSpeedKmh);
        Assert.Equal(1, s.MaxPositionAgeMinutes);
    }
}
