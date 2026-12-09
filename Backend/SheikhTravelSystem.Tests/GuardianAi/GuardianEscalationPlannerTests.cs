using FluentAssertions;
using SheikhTravelSystem.Application.Features.GuardianAi.DTOs;
using SheikhTravelSystem.Infrastructure.Services.GuardianAi;

namespace SheikhTravelSystem.Tests.GuardianAi;

public class GuardianEscalationPlannerTests
{
    private readonly GuardianEscalationPlanner _planner = new();

    [Fact]
    public void BuildEscalationPlan_LowRisk_ReturnsNoSteps()
    {
        var steps = _planner.BuildEscalationPlan(25, "+923001234567", "owner@example.com", []);
        steps.Should().BeEmpty();
    }

    [Fact]
    public void BuildEscalationPlan_MediumRisk_PlansLevel1PushOnly()
    {
        var steps = _planner.BuildEscalationPlan(50, "+923001234567", "owner@example.com", []);
        steps.Should().ContainSingle(s => s.EscalationLevel == 1 && s.Channel == "Push");
    }

    [Fact]
    public void BuildEscalationPlan_HighRisk_PlansLevels1And2()
    {
        var steps = _planner.BuildEscalationPlan(75, "+923001234567", "owner@example.com", []);
        steps.Should().Contain(s => s.EscalationLevel == 1 && s.Channel == "Push");
        steps.Should().Contain(s => s.EscalationLevel == 2 && s.Channel == "Sms");
        steps.Should().Contain(s => s.EscalationLevel == 2 && s.Channel == "WhatsApp");
        steps.Should().NotContain(s => s.EscalationLevel >= 3);
    }

    [Fact]
    public void BuildEscalationPlan_CriticalRisk_PlansAllFiveLevelsIncludingEmergencyContacts()
    {
        var contacts = new List<EmergencyContactDto>
        {
            new(1, 1, 10, "Ali Raza", "Brother", "+923009998877", "+923009998877", null, 1, true, true, true, true)
        };

        var steps = _planner.BuildEscalationPlan(95, "+923001234567", "owner@example.com", contacts);

        steps.Should().Contain(s => s.EscalationLevel == 1 && s.Channel == "Push");
        steps.Should().Contain(s => s.EscalationLevel == 2 && s.Channel == "Sms");
        steps.Should().Contain(s => s.EscalationLevel == 3 && s.Channel == "VoiceCall");
        steps.Should().Contain(s => s.EscalationLevel == 4 && s.Channel == "EmergencyContact" && s.Recipient == "+923009998877");
        steps.Should().Contain(s => s.EscalationLevel == 4 && s.Channel == "VoiceCall" && s.Recipient == "+923009998877");
        steps.Should().Contain(s => s.EscalationLevel == 5 && s.Channel == "Soc");
    }
}
