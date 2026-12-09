using FluentAssertions;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianAlertingPolicyTests
{
    private static readonly IReadOnlyList<GuardianOwnerRecipient> Owner =
        [new GuardianOwnerRecipient(7, "+923001112222", "owner@fleet.pk")];

    [Fact]
    public void BuildInitialSteps_LowRisk_SendsNothing()
        => GuardianAlertingPolicy.BuildInitialSteps(30, Owner).Should().BeEmpty();

    [Fact]
    public void BuildInitialSteps_MediumRisk_PushToOwnerUserOnly()
    {
        var steps = GuardianAlertingPolicy.BuildInitialSteps(45, Owner);

        steps.Should().ContainSingle();
        steps[0].Should().Be(new GuardianDeliveryStep(1, "Push", "owner@fleet.pk", 7));
    }

    [Fact]
    public void BuildInitialSteps_HighRisk_AddsSmsAndWhatsApp_NoCall()
    {
        var steps = GuardianAlertingPolicy.BuildInitialSteps(70, Owner);

        steps.Select(s => s.Channel).Should().Equal("Push", "Sms", "WhatsApp");
        steps.Should().OnlyContain(s => s.EscalationLevel <= 2);
    }

    [Fact]
    public void BuildInitialSteps_Critical_CallsPrimaryOwnerOnce_AndNeverQueuesLevel4Or5()
    {
        var owners = new List<GuardianOwnerRecipient>
        {
            new(7, "+923001112222", "a@fleet.pk"),
            new(8, "+923004445555", "b@fleet.pk")
        };

        var steps = GuardianAlertingPolicy.BuildInitialSteps(90, owners);

        steps.Where(s => s.Channel == "VoiceCall").Should().ContainSingle()
            .Which.Recipient.Should().Be("+923001112222");
        steps.Where(s => s.Channel == "Push").Select(s => s.RecipientUserId).Should().Equal(7, 8);
        steps.Should().OnlyContain(s => s.EscalationLevel <= 3);
    }

    [Fact]
    public void BuildInitialSteps_NoOwners_SendsNothing()
        => GuardianAlertingPolicy.BuildInitialSteps(95, []).Should().BeEmpty();

    [Theory]
    [InlineData(90, "Active", 6, true)]
    [InlineData(90, "Active", 4, false)]    // owner still has time
    [InlineData(90, "Acknowledged", 10, false)]
    [InlineData(70, "Active", 10, false)]   // not critical
    [InlineData(90, "Active", 60 * 7, false)] // too old (outage)
    public void ShouldEscalateUnanswered_FollowsFiveMinuteRule(int score, string status, int ageMinutes, bool expected)
    {
        var now = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        GuardianAlertingPolicy.ShouldEscalateUnanswered(score, status, now.AddMinutes(-ageMinutes), now)
            .Should().Be(expected);
    }

    [Theory]
    [InlineData(75, "Active", 11, true)]
    [InlineData(75, "Active", 9, false)]
    [InlineData(75, "Acknowledged", 15, false)]
    [InlineData(55, "Active", 15, false)]
    [InlineData(90, "Active", 15, false)]
    public void ShouldFollowUpHighRisk_FollowsTenMinuteRule(int score, string status, int ageMinutes, bool expected)
    {
        var now = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        GuardianAlertingPolicy.ShouldFollowUpHighRisk(score, status, now.AddMinutes(-ageMinutes), now)
            .Should().Be(expected);
    }

    [Fact]
    public void BuildUnansweredSteps_NotifiesContactsByChoiceIncludingVoice_ThenSocAndOperators()
    {
        var contacts = new List<EmergencyContactDto>
        {
            new(1, 5, 10, "Brother", "Family", "+923111111111", null, null, 1, true, true, true, true),
            new(2, 5, 10, "Inactive", null, "+923222222222", null, null, 2, true, true, true, false)
        };
        var operators = new List<GuardianSocOperatorRecipient>
        {
            new(10, "SOC Lead", "+923009990000", "soc@sheikhgo.com")
        };

        var steps = GuardianAlertingPolicy.BuildUnansweredSteps(contacts, operators);

        steps.Select(s => (s.EscalationLevel, s.Channel, s.Recipient)).Should().Equal(
            (4, "EmergencyContact", "+923111111111"),
            (4, "WhatsApp", "+923111111111"),
            (4, "VoiceCall", "+923111111111"),
            (5, "Soc", "sheikhgo-soc"),
            (5, "Sms", "+923009990000"),
            (5, "VoiceCall", "+923009990000"));
    }

    [Theory]
    [InlineData(23, 22, 6, true)]
    [InlineData(2, 22, 6, true)]
    [InlineData(6, 22, 6, false)]
    [InlineData(14, 13, 15, true)]
    [InlineData(16, 13, 15, false)]
    [InlineData(14, null, null, false)]
    public void IsInQuietHours_HandlesOvernightAndDaytimeSpans(int hour, int? start, int? end, bool expected)
        => GuardianAlertingPolicy.IsInQuietHours(hour, start, end).Should().Be(expected);

    [Fact]
    public void ApplyPreferences_EnforcesQuietHoursOptOutsAndVoiceConsent_WithoutMutingLevel4And5()
    {
        var steps = new List<GuardianDeliveryStep>
        {
            new(1, "Push", "owner@fleet.pk", 7),
            new(2, "Sms", "+923001112222", null),
            new(2, "WhatsApp", "+923001112222", null),
            new(3, "VoiceCall", "+923001112222", null),
            new(4, "EmergencyContact", "+923111111111", null),
            new(5, "Soc", "sheikhgo-soc", null)
        };

        var pref = new GuardianNotificationPreferenceDto(
            1, 5, 7, null,
            AllowPush: true, AllowSms: false, AllowWhatsApp: true, AllowVoiceCall: true,
            QuietHoursStartHour: 22, QuietHoursEndHour: 6, BypassQuietHoursForCritical: true,
            PreferredLanguage: "en", VoiceCallConsentGranted: false, VoiceCallConsentAt: null, VoiceCallConsentSource: null);

        // During quiet hours for High risk (75): owner steps muted, levels 4-5 stay active.
        var quietHigh = GuardianAlertingPolicy.ApplyPreferences(steps, pref, riskScore: 75, localHour: 23);
        quietHigh.Select(s => s.EscalationLevel).Should().Equal(4, 5);

        // During quiet hours for Critical risk (95): critical bypasses quiet hours, SMS opted out, Voice blocked without consent.
        var quietCritical = GuardianAlertingPolicy.ApplyPreferences(steps, pref, riskScore: 95, localHour: 23);
        quietCritical.Select(s => s.Channel).Should().Equal("Push", "WhatsApp", "EmergencyContact", "Soc");

        // With voice consent granted: VoiceCall is allowed.
        var consented = pref with { VoiceCallConsentGranted = true };
        var allowedCritical = GuardianAlertingPolicy.ApplyPreferences(steps, consented, riskScore: 95, localHour: 12);
        allowedCritical.Select(s => s.Channel).Should().Equal("Push", "WhatsApp", "VoiceCall", "EmergencyContact", "Soc");
    }

    [Fact]
    public void HasExitedParkingZone_DetectsMovementOutsideRadius()
    {
        // Lahore Gulberg anchor; ~0.002 deg lat ≈ 222m north
        GuardianAlertingPolicy.HasExitedParkingZone(31.5204, 74.3587, 100, 31.5207, 74.3587).Should().BeFalse();
        GuardianAlertingPolicy.HasExitedParkingZone(31.5204, 74.3587, 100, 31.5224, 74.3587).Should().BeTrue();
        GuardianAlertingPolicy.HasExitedParkingZone(null, null, 100, 31.5224, 74.3587).Should().BeFalse();
    }

    [Fact]
    public void EvaluateEngineStopAtDispatch_MovingVehicle_IsBlocked()
    {
        var now = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        GuardianAlertingPolicy.EvaluateEngineStopAtDispatch(now.AddSeconds(-30), now.AddSeconds(-10), 35m, now)
            .Should().StartWith("Safety block");
    }

    [Fact]
    public void EvaluateEngineStopAtDispatch_StaleQueuedCommand_Expires()
    {
        var now = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        GuardianAlertingPolicy.EvaluateEngineStopAtDispatch(now.AddMinutes(-10), now.AddSeconds(-10), 0m, now)
            .Should().StartWith("Expired");
    }

    [Fact]
    public void EvaluateEngineStopAtDispatch_NoFreshTelemetry_IsBlocked()
    {
        var now = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        GuardianAlertingPolicy.EvaluateEngineStopAtDispatch(now.AddSeconds(-30), now.AddMinutes(-20), 0m, now)
            .Should().StartWith("Safety block");
    }

    [Fact]
    public void EvaluateEngineStopAtDispatch_StationaryAndFresh_IsAllowed()
    {
        var now = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        GuardianAlertingPolicy.EvaluateEngineStopAtDispatch(now.AddSeconds(-30), now.AddSeconds(-20), 0m, now)
            .Should().BeNull();
    }

    [Fact]
    public void LocalHour_UsesTenantZone_NotUtc()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("PKT", TimeSpan.FromHours(5), "PKT", "PKT");
        GuardianAlertingPolicy.LocalHour(new DateTime(2026, 12, 6, 20, 0, 0, DateTimeKind.Utc), zone)
            .Should().Be(1);
    }

    [Fact]
    public void BuildAlertMessage_SupportsEnglishAndLocalizedLanguages()
    {
        GuardianAlertingPolicy.BuildAlertMessage("High", "LEA-123", "Hiace", "High Risk: Main Power Disconnection")
            .Should().Contain("LEA-123").And.Contain("High risk");
        GuardianAlertingPolicy.BuildAlertMessage("Critical", "LEA-123", "Hiace", "Tamper", "ur-Latn")
            .Should().Contain("LEA-123").And.Contain("khatra");
        GuardianAlertingPolicy.BuildAlertMessage("Critical", "LEA-123", "Hiace", "Tamper", "ur")
            .Should().Contain("LEA-123").And.Contain("شیخ گو گارڈین");
    }

    [Fact]
    public void EvaluateEngineStopAtDispatch_ParkedIgnitionOffWithin15Min_IsAllowed()
    {
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        GuardianAlertingPolicy.EvaluateEngineStopAtDispatch(now.AddSeconds(-30), now.AddMinutes(-10), 0m, now, ignitionOn: false)
            .Should().BeNull();
        GuardianAlertingPolicy.EvaluateEngineStopAtDispatch(now.AddSeconds(-30), now.AddMinutes(-10), 0m, now, ignitionOn: true)
            .Should().StartWith("Safety block");
    }

    [Fact]
    public void ApplyPackageTier_GatesVoiceContactsAndSocByTier()
    {
        var allSteps = new List<GuardianDeliveryStep>
        {
            new(1, "Push", "owner@fleet.pk", 7),
            new(2, "Sms", "+923001112222", null),
            new(2, "WhatsApp", "+923001112222", null),
            new(3, "VoiceCall", "+923001112222", null),
            new(4, "EmergencyContact", "+923111111111", null),
            new(5, "Soc", "sheikhgo-soc", null)
        };

        var basic = SheikhTravelSystem.Application.Features.GuardianAi.GuardianPackageCatalog.Find("guardian_basic")!;
        var advanced = SheikhTravelSystem.Application.Features.GuardianAi.GuardianPackageCatalog.Find("guardian_advanced")!;
        var enterprise = SheikhTravelSystem.Application.Features.GuardianAi.GuardianPackageCatalog.Find("guardian_enterprise")!;

        GuardianAlertingPolicy.ApplyPackageTier(allSteps, basic).Select(s => s.Channel).Should().Equal("Push", "Sms");
        GuardianAlertingPolicy.ApplyPackageTier(allSteps, advanced).Select(s => s.Channel).Should().Equal("Push", "Sms", "WhatsApp", "VoiceCall", "EmergencyContact");
        GuardianAlertingPolicy.ApplyPackageTier(allSteps, enterprise).Should().HaveCount(6);
    }

    [Fact]
    public void EvaluateAutoArmState_HandlesScheduledIgnitionOffAndGeofence()
    {
        var now = new DateTime(2026, 12, 8, 23, 0, 0, DateTimeKind.Utc);
        GuardianAlertingPolicy.EvaluateAutoArmState("Scheduled", false, isWithinAuthorizedHours: false, null, null, null, false, now)
            .Should().BeTrue();
        GuardianAlertingPolicy.EvaluateAutoArmState("Scheduled", true, isWithinAuthorizedHours: true, null, null, null, false, now)
            .Should().BeFalse();
        GuardianAlertingPolicy.EvaluateAutoArmState("IgnitionOff", false, true, ignitionOn: false, speedKmh: 0m, now.AddMinutes(-8), false, now)
            .Should().BeTrue();
        GuardianAlertingPolicy.EvaluateAutoArmState("Geofence", false, true, ignitionOn: false, speedKmh: 0m, now, isInsideWatchedGeofence: true, now)
            .Should().BeTrue();
    }
}
