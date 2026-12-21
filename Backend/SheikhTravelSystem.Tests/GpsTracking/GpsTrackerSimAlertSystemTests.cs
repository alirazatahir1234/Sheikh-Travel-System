using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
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
        payloads.Should().Contain("SOS,A,+923001234567,+923129876543,#");
        // SOSPERMIT,0,1# is required right after SOS,A: without it the device never SMSes
        // the SOS numbers, no matter what per-event modes are set.
        payloads.Should().Contain("SOSPERMIT,0,1#");
        payloads.IndexOf("SOSPERMIT,0,1#").Should().BeGreaterThan(payloads.IndexOf("SOS,A,+923001234567,+923129876543,#"));
        payloads.Should().Contain("CENTER,A,+923001234567#");
        payloads.Should().Contain("ACCALM,ON,1#");
        payloads.Should().Contain("SENALM,ON,1#"); // mode 1 (SMS), not mode 2 (SMS+Call)
        payloads.Should().Contain("POWERALM,ON,1#");
        payloads.Should().Contain("SPEED,ON,10,110,1#");
        payloads.Should().Contain("HARSHALM,ON,1#");
        payloads.Should().Contain("FENCE,ON,0,31.520400,74.358700,5,INOUT,1#");

        TrackerSimCommandCompiler.CompileTestSmsTrigger("jimi_vg03", "JimiGt06").Payload.Should().Be("URL#");
    }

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
    public void MigrationRegistry_IncludesGpsTrackerSimAlertSystemMigration()
    {
        var names = DatabaseMigrationRegistry.All.Select(m => m.Name).ToList();
        names.Should().Contain("GpsTrackerSimAlertSystemMigration");
        names.Last().Should().Be("FleetAssignmentRepairMigration");
    }
}
