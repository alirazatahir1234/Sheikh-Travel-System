using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.API.Controllers;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class GpsTrackerSimAlertSystemTests
{
    [Fact]
    public void Catalog_ContainsAllFourteenRequiredVehicleEvents()
    {
        var expected = new[]
        {
            "ignition_on", "ignition_off", "geofence_enter", "geofence_exit",
            "collision", "harsh_cornering", "harsh_braking", "harsh_acceleration",
            "speed_exceeded", "power_cut", "device_tamper", "low_battery",
            "vehicle_movement", "sos"
        };

        SimAlertEventCatalog.All.Select(e => e.EventType).Should().BeEquivalentTo(expected);
    }

    [Theory]
    [InlineData("03001234567", "+923001234567", "Jazz")]
    [InlineData("03121234567", "+923121234567", "Zong")]
    [InlineData("03331234567", "+923331234567", "Ufone")]
    [InlineData("+923451234567", "+923451234567", "Telenor")]
    public void NormalizePhoneAndDetectCarrier_RecognizesPakistaniSimNetworks(
        string rawPhone, string expectedPhone, string expectedOperator)
    {
        var normalized = SimAlertEventCatalog.NormalizeCustomerPhone(rawPhone);
        normalized.Should().Be(expectedPhone);
        SimAlertEventCatalog.DetectPakistaniOperator(normalized).Should().Be(expectedOperator);
    }

    [Fact]
    public void BuildGoogleMapsUrl_AndRenderTemplate_ProducesOneClickLocationSms()
    {
        var mapsUrl = SimAlertEventCatalog.BuildGoogleMapsUrl(31.5204, 74.3587);
        mapsUrl.Should().Be("https://maps.google.com/?q=31.5204,74.3587");

        var rendered = SimAlertEventCatalog.RenderTemplate(
            "SheikhGo Vehicle Alert [{{priority}}]\nVehicle: {{vehicleName}} ({{plateNumber}})\nView Location: {{mapsUrl}}",
            new Dictionary<string, string>
            {
                ["priority"] = "Critical",
                ["vehicleName"] = "Toyota Corolla",
                ["plateNumber"] = "ABC-123",
                ["mapsUrl"] = mapsUrl
            });

        rendered.Should().Contain("Toyota Corolla (ABC-123)");
        rendered.Should().Contain("https://maps.google.com/?q=31.5204,74.3587");
    }

    [Fact]
    public void CommandCompiler_JimiVg03_CompilesDirectSimSmsWithoutAssumingVoiceCallHardware()
    {
        var rules = SimAlertEventCatalog.All.Select(d => new SimNotificationRuleDto(
            Id: 0,
            VehicleId: null,
            EventType: d.EventType,
            EventLabel: d.Label,
            EventSummary: d.DefaultSummary,
            Priority: d.DefaultPriority,
            IsEnabled: true,
            TrackerSimSmsEnabled: true,
            ServerSmsFallbackEnabled: d.DefaultServerSmsFallback,
            AutoCallMode: d.SupportsAutoCall ? "TrackerThenServerFallback" : "Off",
            PushEnabled: true,
            GeofenceEvaluationMode: "HybridBoth",
            CooldownSeconds: d.DefaultCooldownSeconds,
            SpeedThresholdKmh: d.EventType == "speed_exceeded" ? 110 : null,
            Language: "en",
            SupportsAutoCall: d.SupportsAutoCall)).ToList();

        var commands = TrackerSimCommandCompiler.CompileProvisioningPlan(
            catalogKey: "jimi_vg03",
            protocolFamily: "JimiGt06",
            supportsDirectSms: true,
            supportsDirectVoiceCall: false, // VG03 lacks confirmed voice auto-dial
            supportsPerEventToggle: true,
            supportsDeviceGeofence: true,
            maxAuthorizedNumbers: 3,
            authorizedPhones: ["03001234567", "03129876543"],
            rules: rules,
            deviceGeofences: [new TrackerGeofenceSpec("Lahore HQ", 31.5204, 74.3587, 500)]);

        var payloads = commands.Select(c => c.Payload).ToList();

        // SOS slots: clear all three, then write the ERP list (an empty SOS,A slot keeps its old number).
        payloads.Should().Contain("SOS,D,1,2,3#");
        payloads.Should().Contain("SOS,A,+923001234567,+923129876543,#");
        payloads.IndexOf("SOS,D,1,2,3#").Should().BeLessThan(payloads.IndexOf("SOS,A,+923001234567,+923129876543,#"));
        // SOSPERMIT,0,1# is the EV26R factory default (alarms to ALL SOS numbers); sent after SOS,A
        // so an earlier SOSPERMIT,x,0 cannot leave SOS2/SOS3 without alerts.
        payloads.Should().Contain("SOSPERMIT,0,1#");
        payloads.IndexOf("SOSPERMIT,0,1#").Should().BeGreaterThan(payloads.IndexOf("SOS,A,+923001234567,+923129876543,#"));
        payloads.Should().Contain("CENTER,A,+923001234567#");

        // EV26R manual syntax — what the BWY-217 tracker accepted in the field rehearsal.
        payloads.Should().Contain("ACCALM,ON,1,10,0#");          // both ignition edges, 10 s detection
        payloads.Should().Contain("COLLIDE,ON,1,480,10,90,5#");  // crash alarm, mode 1 (SMS), manual defaults
        payloads.Should().Contain("SENALM,ON,0#");               // parked vibration: GPRS only, kept for towing
        payloads.Should().Contain("MOVING,ON,200,1#");
        payloads.Should().Contain("POWERALM,ON,1#");
        payloads.Should().Contain("SPEED,ON,10,110,1#");
        payloads.Should().Contain("PULLALM,ON,1#");
        payloads.Should().Contain("SPEEDCHECK,ON,1,4,30,50#");
        payloads.Should().Contain("SWERVE,ON,1,30,60,3#");
        payloads.Should().Contain("BATALM,ON,1#");
        payloads.Should().Contain("FENCE,ON,0,31.520400,74.358700,5,,1#"); // empty trigger = either way

        // The tracker answered "invalid command!" to these; "INOUT" is not a FENCE trigger value.
        payloads.Should().NotContain(p => p.StartsWith("DISALM", StringComparison.Ordinal));
        payloads.Should().NotContain(p => p.StartsWith("HARSHALM", StringComparison.Ordinal));
        payloads.Should().NotContain(p => p.Contains("INOUT", StringComparison.Ordinal));
        payloads.Should().NotContain("SENALM,ON,1#"); // collision is no longer the parked vibration alarm

        TrackerSimCommandCompiler.CompileTestSmsTrigger("jimi_vg03", "JimiGt06").Payload.Should().Be("URL#");
    }

    [Theory]
    [InlineData(true, true, "ACCALM,ON,1,10,0#")]   // any ACC change
    [InlineData(true, false, "ACCALM,ON,1,10,2#")]  // ACC ON only
    [InlineData(false, true, "ACCALM,ON,1,10,1#")]  // ACC OFF only
    [InlineData(false, false, "ACCALM,OFF#")]
    public void CommandCompiler_Ev26r_IgnitionAlarm_AlertsOnlyOnTheEnabledEdges(bool onEnabled, bool offEnabled, string expected)
    {
        var rules = Rules(r => r.EventType switch
        {
            "ignition_on" => r with { IsEnabled = onEnabled },
            "ignition_off" => r with { IsEnabled = offEnabled },
            _ => r,
        });

        Payloads("jimi_ev26r", supportsVoice: false, rules).Should().Contain(expected);
    }

    [Fact]
    public void CommandCompiler_Ev26r_CollisionIsSmsOnly_WhileCallCapableAlarmsUseMode2()
    {
        // A call-capable tracker and rules that ask for SMS + Call everywhere.
        var rules = Rules(r => r with { AutoCallMode = "TrackerSim" });

        var payloads = Payloads("jimi_ev26r", supportsVoice: true, rules);

        payloads.Should().Contain("COLLIDE,ON,1,480,10,90,5#"); // COLLIDE takes modes 0/1 only
        payloads.Should().Contain("POWERALM,ON,2#");             // 2 = SMS + GPRS + Call
        payloads.Should().Contain("PULLALM,ON,2#");
        payloads.Should().Contain("MOVING,ON,200,2#");
        payloads.Should().Contain("SPEED,ON,10,100,1#");         // SPEED takes 0/1 only
        payloads.Should().Contain("SENALM,ON,0#");
    }

    [Fact]
    public void CommandCompiler_Ev26r_TowingOff_TurnsParkedVibrationAlarmOff()
    {
        var rules = Rules(r => r.EventType == "vehicle_movement" ? r with { IsEnabled = false } : r);

        var payloads = Payloads("jimi_vg03", supportsVoice: false, rules);

        payloads.Should().Contain("MOVING,OFF#");
        payloads.Should().Contain("SENALM,OFF#");
        payloads.Should().NotContain(p => p.StartsWith("SENALM,ON", StringComparison.Ordinal));
    }

    [Fact]
    public void CommandCompiler_Ev26r_HarshAlarmsOff_SendsOffCommands()
    {
        var rules = Rules(r => r.EventType.StartsWith("harsh_", StringComparison.Ordinal) ? r with { IsEnabled = false } : r);

        var payloads = Payloads("jimi_vg03", supportsVoice: false, rules);

        payloads.Should().Contain("SPEEDCHECK,OFF#");
        payloads.Should().Contain("SWERVE,OFF#");
    }

    [Fact]
    public void CommandCompiler_WithoutContacts_StillWipesTheTrackersSosNumbers()
    {
        // fix/sim-alerts-sos-stale-slots: when ERP contacts drop to 0 the device's
        // SOS/CENTER slots are no longer trusted (previous owner / test setup).
        // Clear them so firmware ACC SMS stops reaching stale numbers.
        var commands = TrackerSimCommandCompiler.CompileProvisioningPlan(
            catalogKey: "jimi_vg03",
            protocolFamily: "JimiGt06",
            supportsDirectSms: true,
            supportsDirectVoiceCall: false,
            supportsPerEventToggle: true,
            supportsDeviceGeofence: false,
            maxAuthorizedNumbers: 3,
            authorizedPhones: [],
            rules: Rules(r => r));

        var payloads = commands.Select(c => c.Payload).ToList();
        payloads.Should().Contain("SOS,D,1,2,3#");
        payloads.Should().Contain("CENTER,D#");
        payloads.Should().NotContain(p => p.StartsWith("SOS,A,"));
        payloads.Should().NotContain(p => p.StartsWith("CENTER,A,"));
    }

    [Fact]
    public void CommandCompiler_OtherGt06Models_AlsoClearStaleSlotsBeforeProgramming()
    {
        // fix/sim-alerts-sos-stale-slots: non-EV26R Jimi variants (VG03, VL103M, VL802,
        // GT06N) had no clear step, so a tracker moved between customers kept its old
        // owner's numbers and SMSed them on every ignition change. Clear SOS + CENTER
        // before programming for every Jimi family member, not just EV26R.
        var payloads = Payloads("jimi_vl103m", supportsVoice: false, Rules(r => r));

        payloads.Should().Contain("DISALM,ON,1#");
        payloads.Should().Contain("HARSHALM,ON,1#");
        payloads.Should().Contain("SENALM,ON,1#");
        payloads.Should().Contain("SOS,D,1,2,3#");
        payloads.Should().Contain("CENTER,D#");
        payloads.Should().NotContain("SOSPERMIT,0,1#"); // EV26R-only.
        TrackerSimCommandCompiler.UsesEv26rCommandSet("jimi_vl103m").Should().BeFalse();
        TrackerSimCommandCompiler.UsesEv26rCommandSet("JIMI_EV26R").Should().BeTrue();
    }

    [Theory]
    [InlineData("OK!", TrackerCommandReplyClassifier.Accepted)]
    [InlineData("OK! SOS1:+920000000001 SOS2: SOS3:", TrackerCommandReplyClassifier.Accepted)]
    [InlineData("OK Center Number:+920000000001", TrackerCommandReplyClassifier.Accepted)]
    [InlineData("SENALM set OK! Setting successful.", TrackerCommandReplyClassifier.Accepted)]
    [InlineData("OK! Moving Switch:ON; Radius:200m; Alarm type:1", TrackerCommandReplyClassifier.Accepted)]
    [InlineData("invalid command!", TrackerCommandReplyClassifier.Rejected)]
    [InlineData("Last position! Lat:N22.52257,Lon:E113.89811,Course:170", TrackerCommandReplyClassifier.Info)]
    [InlineData("<12-18 14:33>http://maps.google.com/maps?q=N22.576626,E113.943088", TrackerCommandReplyClassifier.Info)]
    [InlineData("", TrackerCommandReplyClassifier.Info)]
    public void ReplyClassifier_ReadsJimiReplies(string reply, string expected)
        => TrackerCommandReplyClassifier.Classify(reply).Should().Be(expected);

    private static List<SimNotificationRuleDto> Rules(Func<SimNotificationRuleDto, SimNotificationRuleDto> adjust)
        => SimAlertEventCatalog.All.Select(d => adjust(new SimNotificationRuleDto(
            Id: 0,
            VehicleId: null,
            EventType: d.EventType,
            EventLabel: d.Label,
            EventSummary: d.DefaultSummary,
            Priority: d.DefaultPriority,
            IsEnabled: true,
            TrackerSimSmsEnabled: true,
            ServerSmsFallbackEnabled: false,
            AutoCallMode: "Off",
            PushEnabled: true,
            GeofenceEvaluationMode: "ServerSide",
            CooldownSeconds: d.DefaultCooldownSeconds,
            SpeedThresholdKmh: d.EventType == "speed_exceeded" ? 100 : null,
            Language: "en",
            SupportsAutoCall: d.SupportsAutoCall))).ToList();

    private static List<string> Payloads(string catalogKey, bool supportsVoice, IReadOnlyList<SimNotificationRuleDto> rules)
        => TrackerSimCommandCompiler.CompileProvisioningPlan(
            catalogKey: catalogKey,
            protocolFamily: "JimiGt06",
            supportsDirectSms: true,
            supportsDirectVoiceCall: supportsVoice,
            supportsPerEventToggle: true,
            supportsDeviceGeofence: false,
            maxAuthorizedNumbers: 3,
            authorizedPhones: ["03001234567"],
            rules: rules).Select(c => c.Payload).ToList();

    [Fact]
    public void CommandCompiler_VoiceCapableGt06_UsesMode2ForSmsAndAutoCall()
    {
        var rules = SimAlertEventCatalog.All.Select(d => new SimNotificationRuleDto(
            0, null, d.EventType, d.Label, d.DefaultSummary, d.DefaultPriority,
            IsEnabled: true,
            TrackerSimSmsEnabled: true,
            ServerSmsFallbackEnabled: true,
            AutoCallMode: d.EventType is "collision" or "power_cut" ? "TrackerSim" : "Off",
            PushEnabled: true,
            GeofenceEvaluationMode: "ServerSide",
            CooldownSeconds: 60,
            SpeedThresholdKmh: 100,
            Language: "en",
            SupportsAutoCall: d.SupportsAutoCall)).ToList();

        var commands = TrackerSimCommandCompiler.CompileProvisioningPlan(
            catalogKey: "concox_gt06n",
            protocolFamily: "JimiGt06",
            supportsDirectSms: true,
            supportsDirectVoiceCall: true,
            supportsPerEventToggle: true,
            supportsDeviceGeofence: true,
            maxAuthorizedNumbers: 3,
            authorizedPhones: ["+923001112233"],
            rules: rules);

        var payloads = commands.Select(c => c.Payload).ToList();
        payloads.Should().Contain("SENALM,ON,2#");
        payloads.Should().Contain("POWERALM,ON,2#");
    }

    [Fact]
    public void Controller_EnforcesGpsModuleAndPermissions_AndWebhookIsExplicitlyKeyChecked()
    {
        var ctrl = typeof(GpsSimAlertsController);
        ctrl.GetCustomAttributes<AuthorizeAttribute>().Should().NotBeEmpty();
        ctrl.GetCustomAttributes<RequireModuleAttribute>()
            .Should().Contain(a => a.ModuleCode == TenantModuleCatalog.GpsModuleCode);
        ctrl.GetCustomAttributes<RequirePermissionAttribute>()
            .Should().Contain(a => a.Policy == GpsPermissions.AlertView);

        var provision = ctrl.GetMethod(nameof(GpsSimAlertsController.ProvisionTrackerSim));
        provision.Should().NotBeNull();
        provision!.GetCustomAttributes<RequirePermissionAttribute>()
            .Should().Contain(a => a.Policy == GpsPermissions.CommandSend);

        var webhook = ctrl.GetMethod(nameof(GpsSimAlertsController.ReceiveTraccarEventWebhook));
        webhook.Should().NotBeNull();
        webhook!.GetCustomAttributes<AllowAnonymousAttribute>().Should().NotBeEmpty();
    }

    [Fact]
    public void Controller_CommandReplies_IsAnAuthorizedReadOnlyGet()
    {
        var method = typeof(GpsSimAlertsController).GetMethod(nameof(GpsSimAlertsController.GetTrackerCommandReplies));
        method.Should().NotBeNull();
        method!.GetCustomAttribute<HttpGetAttribute>()!.Template
            .Should().Be("devices/{gpsDeviceId:int}/command-replies");
        method.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();
    }

    [Fact]
    public void CommandReplies_Sql_IsScopedToTheCallersTenant()
    {
        // GpsAlertEvents has no TenantId column: the device is resolved inside the caller's
        // tenant first, and the reply rows are joined back to Vehicles on the same tenant.
        var source = File.ReadAllText(Path.Combine(
            FindBackendRoot(), "SheikhTravelSystem.Infrastructure/Services/Gps/GpsSimAlertService.cs"));
        var start = source.IndexOf("GetTrackerCommandRepliesAsync(", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0);
        var end = source.IndexOf("public async Task", start, StringComparison.Ordinal);
        var sql = source[start..end].Split("\"\"\"").Where((_, i) => i % 2 == 1).ToList();

        sql.Should().HaveCount(2);
        sql[0].Should().Contain("FROM dbo.GpsDevices d").And.Contain("d.TenantId = @TenantId").And.Contain("d.IsDeleted = 0");
        sql[1].Should().Contain("JOIN dbo.Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId")
            .And.Contain("e.EventType = N'command_result'");
    }

    private static string FindBackendRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var backend = Path.Combine(dir.FullName, "Backend");
            if (Directory.Exists(Path.Combine(backend, "SheikhTravelSystem.Infrastructure")))
                return backend;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not locate Backend/ root.");
    }

    [Fact]
    public void MigrationRegistry_IncludesGpsTrackerSimAlertSystemMigration()
    {
        var names = DatabaseMigrationRegistry.All.Select(m => m.Name).ToList();
        names.Should().Contain("GpsTrackerSimAlertSystemMigration");
        names.Last().Should().Be("FleetAssignmentRepairMigration");
    }
}
