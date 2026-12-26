using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// Clear-before-add parity with the Jimi family on Teltonika and Queclink: without
/// a clear step the predefined-numbers list in the tracker's flash keeps the old
/// owner's numbers when the vehicle moves between customers, and firmware SMS/call
/// events still reach them (same BWY-217 cross-tenant leak, different protocol).
/// </summary>
public class TrackerSimCommandCompilerTeltonikaQueclinkClearTests
{
    private static IReadOnlyList<SimNotificationRuleDto> NoRules() => Array.Empty<SimNotificationRuleDto>();

    // ── Teltonika ───────────────────────────────────────────────────────────────

    [Fact]
    public void Teltonika_ClearsAllFivePredefinedNumbers_BeforeAuthorize()
    {
        var plan = TrackerSimCommandCompiler.CompileProvisioningPlan(
            catalogKey: "teltonika_fmc650",
            protocolFamily: "teltonika",
            supportsDirectSms: true,
            supportsDirectVoiceCall: true,
            supportsPerEventToggle: true,
            supportsDeviceGeofence: false,
            maxAuthorizedNumbers: 5,
            authorizedPhones: ["+923001110001"],
            rules: NoRules());
        var payloads = plan.Select(c => c.Payload).ToList();

        payloads.Should().Contain("setparam 7000:;7001:;7002:;7003:;7004:");
        payloads.Should().Contain("setparam 7000:+923001110001");
        payloads.IndexOf("setparam 7000:;7001:;7002:;7003:;7004:")
            .Should().BeLessThan(payloads.IndexOf("setparam 7000:+923001110001"));
    }

    [Fact]
    public void Teltonika_NoPhones_StillEmitsClearStep()
    {
        var plan = TrackerSimCommandCompiler.CompileProvisioningPlan(
            catalogKey: "teltonika_fmc650",
            protocolFamily: "teltonika",
            supportsDirectSms: true,
            supportsDirectVoiceCall: true,
            supportsPerEventToggle: true,
            supportsDeviceGeofence: false,
            maxAuthorizedNumbers: 5,
            authorizedPhones: Array.Empty<string>(),
            rules: NoRules());
        var payloads = plan.Select(c => c.Payload).ToList();

        payloads.Should().Contain("setparam 7000:;7001:;7002:;7003:;7004:");
        payloads.Should().NotContain(p => p.StartsWith("setparam 7000:+"));
    }

    // ── Queclink ────────────────────────────────────────────────────────────────

    [Fact]
    public void Queclink_EmitsEmptyPhonebookBeforeAuthorize()
    {
        var plan = TrackerSimCommandCompiler.CompileProvisioningPlan(
            catalogKey: "queclink_gv300",
            protocolFamily: "queclink",
            supportsDirectSms: true,
            supportsDirectVoiceCall: true,
            supportsPerEventToggle: true,
            supportsDeviceGeofence: false,
            maxAuthorizedNumbers: 3,
            authorizedPhones: ["+923001110001"],
            rules: NoRules());
        var payloads = plan.Select(c => c.Payload).ToList();

        payloads.Should().Contain("AT+GTDIS=gv300,0,,,,,,FFFF$");
        var addIdx = payloads.FindIndex(p => p.StartsWith("AT+GTDIS=gv300,3,+923001110001"));
        payloads.IndexOf("AT+GTDIS=gv300,0,,,,,,FFFF$").Should().BeLessThan(addIdx);
    }

    [Fact]
    public void Queclink_NoPhones_StillEmitsClearStep_WhenSmsOrCallIsSupported()
    {
        var plan = TrackerSimCommandCompiler.CompileProvisioningPlan(
            catalogKey: "queclink_gv300",
            protocolFamily: "queclink",
            supportsDirectSms: true,
            supportsDirectVoiceCall: false,
            supportsPerEventToggle: true,
            supportsDeviceGeofence: false,
            maxAuthorizedNumbers: 3,
            authorizedPhones: Array.Empty<string>(),
            rules: NoRules());
        var payloads = plan.Select(c => c.Payload).ToList();

        payloads.Should().Contain("AT+GTDIS=gv300,0,,,,,,FFFF$");
        payloads.Should().NotContain(p => p.StartsWith("AT+GTDIS=gv300,1,+") || p.StartsWith("AT+GTDIS=gv300,3,+"));
    }
}
