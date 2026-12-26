using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// Clear-before-add for every Jimi variant (VG03, VL103M, VL802, GT06N, EV26R):
/// without a SOS,D sweep, numbers programmed by a previous owner keep receiving
/// firmware ACC SMS when the tracker moves to another customer (BWY-217 bug).
/// </summary>
public class TrackerSimCommandCompilerSosClearTests
{
    private static IReadOnlyList<SimNotificationRuleDto> NoRules() => Array.Empty<SimNotificationRuleDto>();

    [Theory]
    [InlineData("jimi_vg03")]
    [InlineData("jimi_vl103m")]
    [InlineData("jimi_vl802")]
    [InlineData("jimi_ev26r")]
    [InlineData("gt06n")]
    public void EveryJimiVariant_EmitsSosClearAndCenterClear_EvenWithOnePhone(string catalogKey)
    {
        var plan = TrackerSimCommandCompiler.CompileProvisioningPlan(
            catalogKey, "JimiGt06", true, true, true, false, 3,
            ["+923001110001"], NoRules());
        var payloads = plan.Select(c => c.Payload).ToList();

        payloads.Should().Contain("SOS,D,1,2,3#");
        payloads.Should().Contain("CENTER,D#");
        payloads.IndexOf("SOS,D,1,2,3#").Should().BeLessThan(payloads.IndexOf("SOS,A,+923001110001,,#"));
        payloads.IndexOf("CENTER,D#").Should().BeLessThan(payloads.IndexOf("CENTER,A,+923001110001#"));
    }

    [Fact]
    public void NoPhones_StillEmitsClearSteps_SoStaleSlotsAreWipedWhenCustomerRemovesAll()
    {
        var plan = TrackerSimCommandCompiler.CompileProvisioningPlan(
            "jimi_vg03", "JimiGt06", true, true, true, false, 3,
            Array.Empty<string>(), NoRules());
        var payloads = plan.Select(c => c.Payload).ToList();

        payloads.Should().Contain("SOS,D,1,2,3#");
        payloads.Should().Contain("CENTER,D#");
        payloads.Should().NotContain(p => p.StartsWith("SOS,A,"));
        payloads.Should().NotContain(p => p.StartsWith("CENTER,A,"));
    }

    [Fact]
    public void ClearIsFirst_BeforeAnyAddOrAlarmConfig()
    {
        var plan = TrackerSimCommandCompiler.CompileProvisioningPlan(
            "jimi_ev26r", "JimiGt06", true, true, true, false, 3,
            ["+923001110001", "+923001110002"], NoRules());
        var payloads = plan.Select(c => c.Payload).ToList();

        var sosClearIdx = payloads.IndexOf("SOS,D,1,2,3#");
        var centerClearIdx = payloads.IndexOf("CENTER,D#");
        var sosAddIdx = payloads.FindIndex(p => p.StartsWith("SOS,A,"));
        var centerAddIdx = payloads.FindIndex(p => p.StartsWith("CENTER,A,"));

        sosClearIdx.Should().BeGreaterOrEqualTo(0);
        centerClearIdx.Should().BeGreaterOrEqualTo(0);
        sosAddIdx.Should().BeGreaterThan(sosClearIdx);
        centerAddIdx.Should().BeGreaterThan(centerClearIdx);
    }
}
