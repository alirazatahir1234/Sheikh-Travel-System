using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Services.Ai;
using SheikhTravelSystem.Infrastructure.Services.Gps;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// The rules that decide whether an alert reaches SMS at all: the channel rule, the zone's chips,
/// one SMS per number, and which tracker alerts are announced.
/// </summary>
public class AlertSmsRulesTests
{
    private const string GeofenceRule = "[\"InApp\",\"Browser\",\"Push\",\"Sms\",\"Email\",\"WhatsApp\"]";

    private static readonly string[] BellPushSms =
        [NotificationChannels.InApp, NotificationChannels.Browser, NotificationChannels.Push, NotificationChannels.Sms];

    // ─── Channel rule ───────────────────────────────────────────────────────

    [Fact]
    public void GeofenceAlertAtPriority3_KeepsTheSmsTheZoneAskedFor()
        => NotificationDecisionEngine.ParseChannels(GeofenceRule, BellPushSms, priority: 3)
            .Should().Contain(NotificationChannels.Sms);

    [Fact]
    public void Priority2_LosesSms_WhichIsWhyGeofenceCrossingsNeverSentOne()
        => NotificationDecisionEngine.ParseChannels(GeofenceRule, BellPushSms, priority: 2)
            .Should().NotContain(NotificationChannels.Sms)
            .And.Contain(NotificationChannels.InApp);

    [Fact]
    public void GeofenceRule_DoesNotTakeAwayAZonesEmailOrWhatsApp()
        => NotificationDecisionEngine.ParseChannels(
                GeofenceRule, [NotificationChannels.Email, NotificationChannels.WhatsApp, NotificationChannels.Sms], priority: 3)
            .Should().BeEquivalentTo(NotificationChannels.Email, NotificationChannels.WhatsApp, NotificationChannels.Sms);

    [Fact]
    public void ARuleWithoutSms_RemovesItEvenWhenTheAlertAsksForIt()
        => NotificationDecisionEngine.ParseChannels("[\"InApp\",\"Browser\",\"Push\"]", BellPushSms, priority: 3)
            .Should().NotContain(NotificationChannels.Sms, "this is what the overspeed and offline rules did before the migration");

    [Fact]
    public void AnAlertThatDoesNotAskForSms_NeverGetsOne()
        => NotificationDecisionEngine.ParseChannels(
                "[\"InApp\",\"Browser\",\"Push\",\"Sms\"]",
                [NotificationChannels.InApp, NotificationChannels.Browser, NotificationChannels.Push], priority: 4)
            .Should().NotContain(NotificationChannels.Sms);

    // ─── Zone chips ─────────────────────────────────────────────────────────

    [Fact]
    public void AZoneWithNoChips_GetsTheAlertDefaultsPlusSms()
        => GeofenceNotifyChannels.ResolveDelivery(
                [], [NotificationChannels.InApp, NotificationChannels.Browser, NotificationChannels.Push])
            .Should().Equal(NotificationChannels.InApp, NotificationChannels.Browser, NotificationChannels.Push, NotificationChannels.Sms);

    [Fact]
    public void AZoneWithChipsButNoSmsChip_StaysWithoutSms()
        => GeofenceNotifyChannels.ResolveDelivery(
                [GeofenceNotifyChannels.InApp, GeofenceNotifyChannels.Push],
                [NotificationChannels.InApp, NotificationChannels.Browser, NotificationChannels.Push])
            .Should().NotContain(NotificationChannels.Sms);

    [Fact]
    public void AZoneWithTheSmsChip_SendsSms()
        => GeofenceNotifyChannels.ResolveDelivery([GeofenceNotifyChannels.InApp, GeofenceNotifyChannels.Sms], [])
            .Should().Equal(NotificationChannels.InApp, NotificationChannels.Browser, NotificationChannels.Sms);

    // ─── One SMS per number ─────────────────────────────────────────────────

    [Fact]
    public void TheSameNumberTypedTwoWays_GetsOneSms()
    {
        var ledger = new SmsNumberLedger();
        ledger.Has("0301 2345678").Should().BeFalse();

        ledger.Add("0301 2345678");

        ledger.Has("+923012345678").Should().BeTrue();
        ledger.Has("923012345678").Should().BeTrue();
        ledger.Has("0302 2345678").Should().BeFalse("another number is another person");
    }

    [Fact]
    public void ANumberThatCannotBeUsed_IsNeverCountedAsSent()
    {
        var ledger = new SmsNumberLedger();
        ledger.Add("12345");
        ledger.Add(null);

        ledger.Has("12345").Should().BeFalse();
        ledger.Has(null).Should().BeFalse();
    }

    [Fact]
    public void OwnerPhone_IsRecognisedAsARecipientsProfilePhone()
    {
        SmsNumberLedger.Same("03012345678", "+92 301 2345678").Should().BeTrue();
        SmsNumberLedger.Same("03012345678", "03022345678").Should().BeFalse();
        SmsNumberLedger.Same(null, "03012345678").Should().BeFalse();
        SmsNumberLedger.Same("abc", "abc").Should().BeFalse("two unusable numbers are not a match");
    }

    // ─── Which tracker alerts are announced ─────────────────────────────────

    [Theory]
    [InlineData("power_cut", 4)]
    [InlineData("tow", 4)]
    [InlineData("tamper", 4)]
    [InlineData("low_battery", 3)]
    [InlineData("low_fuel", 3)]
    [InlineData("harsh_acceleration", 3)]
    [InlineData("alarm", 3)]
    public void SecurityAndWarningAlerts_GoBySms_AtAPriorityThatKeepsIt(string eventType, int priority)
    {
        VehicleAlertCatalog.TryGet(eventType, out var profile).Should().BeTrue();
        profile.Sms.Should().BeTrue();
        profile.Priority.Should().Be(priority).And.BeGreaterOrEqualTo(3, "SMS is removed below priority 3");
        GpsAlertNotifyDispatch.Handles(eventType.ToUpperInvariant()).Should().BeTrue();
    }

    [Theory]
    [InlineData("gps_lost")]
    [InlineData("gps_unreliable")]
    [InlineData("online")]
    public void SignalQualityAlerts_ReachTheBellOnly(string eventType)
    {
        VehicleAlertCatalog.TryGet(eventType, out var profile).Should().BeTrue();
        profile.Sms.Should().BeFalse("these happen many times a day on a healthy vehicle");
    }

    [Theory]
    [InlineData("ignition_on")]
    [InlineData("geofence_exit")]
    [InlineData("sos")]
    [InlineData(null)]
    public void AlertsWithTheirOwnDispatch_AreNotAnnouncedASecondTime(string? eventType)
        => GpsAlertNotifyDispatch.Handles(eventType).Should().BeFalse();

    [Fact]
    public void AnOldLowFuelIsNotAnnounced_ButAnOldPowerCutStillIs()
    {
        var now = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        var threeHoursAgo = now.AddHours(-3);

        GpsAlertNotifyDispatch.IsFreshEnough("low_fuel", threeHoursAgo, now).Should().BeFalse();
        GpsAlertNotifyDispatch.IsFreshEnough("low_fuel", now.AddMinutes(-5), now).Should().BeTrue();
        GpsAlertNotifyDispatch.IsFreshEnough("power_cut", threeHoursAgo, now).Should().BeTrue();
        GpsAlertNotifyDispatch.IsFreshEnough("tow", threeHoursAgo, now).Should().BeTrue();
    }

    // ─── Per-user switches ──────────────────────────────────────────────────

    [Theory]
    [InlineData("speed_exceeded", "overspeed")]
    [InlineData("vehicle_offline", "offline")]
    [InlineData("Ignition_On", "ignition_on")]
    [InlineData("geofence_exit", "geofence_exit")]
    public void TheEnginesAlertName_IsLookedUpUnderThePrefsDrawersName(string engineName, string settingsName)
        => AlertNotificationAudit.SettingsNameFor(engineName).Should().Be(settingsName);

    [Theory]
    [InlineData("power_cut", NotificationType.PowerCut)]
    [InlineData("LOW_BATTERY", NotificationType.LowBattery)]
    [InlineData("tow", NotificationType.TripDelayed)]
    public void Tracker_alerts_carry_their_own_inbox_type(string eventType, NotificationType expected)
        => GpsAlertNotifyDispatch.TypeFor(eventType).Should().Be(expected);
}
