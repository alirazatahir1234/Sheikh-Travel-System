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

    [Fact]
    public void BuildUnansweredSteps_NotifiesContactsByChoice_ThenSoc()
    {
        var contacts = new List<EmergencyContactDto>
        {
            new(1, 5, 10, "Brother", "Family", "+923111111111", null, null, 1, true, true, false, true),
            new(2, 5, 10, "Inactive", null, "+923222222222", null, null, 2, true, true, false, false)
        };

        var steps = GuardianAlertingPolicy.BuildUnansweredSteps(contacts);

        steps.Select(s => (s.EscalationLevel, s.Channel, s.Recipient)).Should().Equal(
            (4, "EmergencyContact", "+923111111111"),
            (4, "WhatsApp", "+923111111111"),
            (5, "Soc", "sheikhgo-soc"));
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
        // 20:00 UTC is 01:00 the next day in Pakistan (UTC+5): outside 06–22 authorized hours.
        var zone = TimeZoneInfo.CreateCustomTimeZone("PKT", TimeSpan.FromHours(5), "PKT", "PKT");
        GuardianAlertingPolicy.LocalHour(new DateTime(2026, 12, 6, 20, 0, 0, DateTimeKind.Utc), zone)
            .Should().Be(1);
    }

    [Fact]
    public void BuildAlertMessage_NamesVehicleAndAction()
        => GuardianAlertingPolicy.BuildAlertMessage("High", "LEA-123", "Hiace", "High Risk: Main Power Disconnection")
            .Should().Contain("LEA-123").And.Contain("High risk");
}
