using FluentAssertions;
using MediatR;
using Moq;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Infrastructure.Services.Ai.Tools;

namespace SheikhTravelSystem.Tests.AI;

/// <summary>Tappable choices and guided-task progress on an AI chat turn (tracker onboarding).</summary>
public class AiGuidedFlowTests
{
    private const int Tenant = 7;

    [Fact]
    public void Collector_reports_nothing_until_a_tool_speaks()
    {
        var guided = new AiTurnGuidedFlow();

        guided.Choices.Should().BeNull();
        guided.GuidedTask.Should().BeNull();
    }

    [Fact]
    public void Collector_drops_blank_and_duplicate_choices_and_caps_the_list()
    {
        var guided = new AiTurnGuidedFlow();
        var many = Enumerable.Range(1, 30).Select(i => new AiChoiceDto($"Vehicle {i}", null, $"Use vehicle: V{i} (ID {i})"));

        guided.SetChoices(new[]
        {
            new AiChoiceDto("", null, "Use vehicle: blank label"),
            new AiChoiceDto("No value", null, " "),
            new AiChoiceDto("Vehicle 1", null, "USE VEHICLE: V1 (ID 1)")
        }.Concat(many));

        guided.Choices.Should().NotBeNull();
        guided.Choices!.Should().HaveCount(AiTurnGuidedFlow.MaxChoices);
        guided.Choices!.Select(c => c.Value).Should().OnlyHaveUniqueItems();
        guided.Choices![0].Value.Should().Be("USE VEHICLE: V1 (ID 1)");
    }

    [Fact]
    public void Collector_keeps_only_the_last_tools_choices()
    {
        var guided = new AiTurnGuidedFlow();

        guided.SetChoices([new AiChoiceDto("Sheikh Travel", null, "Select company: Sheikh Travel (ID 1)")]);
        guided.SetChoices(TrackerOnboardingFlow.ModelChoices());

        guided.Choices!.Select(c => c.Value).Should().NotContain("Select company: Sheikh Travel (ID 1)");
        guided.Choices!.Should().HaveCount(4);
    }

    [Fact]
    public void Tracker_flow_marks_earlier_steps_done_and_later_steps_upcoming()
    {
        var task = TrackerOnboardingFlow.At(
            TrackerOnboardingFlow.Driver,
            new Dictionary<string, string> { [TrackerOnboardingFlow.Vehicle] = "BWY 217" });

        task.Key.Should().Be(TrackerOnboardingFlow.TaskKey);
        task.Steps.Select(s => s.Key).Should().Equal("company", "vehicle", "driver", "tracker");
        task.Steps.Select(s => s.State).Should().Equal(
            AiTaskStepStates.Done, AiTaskStepStates.Done, AiTaskStepStates.Current, AiTaskStepStates.Upcoming);
        task.Steps.Single(s => s.Key == "vehicle").Value.Should().Be("BWY 217");
        task.Steps.Count(s => s.State == AiTaskStepStates.Current).Should().Be(1);
    }

    [Fact]
    public void Tracker_flow_without_a_current_step_is_finished()
    {
        var task = TrackerOnboardingFlow.At(null);

        task.Steps.Should().OnlyContain(s => s.State == AiTaskStepStates.Done);
    }

    [Fact]
    public void Listed_rows_leave_room_for_the_register_and_skip_options()
    {
        (TrackerOnboardingFlow.MaxListedRows + 2).Should().BeLessThanOrEqualTo(AiTurnGuidedFlow.MaxChoices);
    }

    [Fact]
    public async Task Register_tracker_offers_model_choices_when_the_model_is_missing()
    {
        var guided = new AiTurnGuidedFlow();
        var mediator = new Mock<IMediator>();
        var tool = new RegisterTrackerTool(
            mediator.Object,
            Mock.Of<IDbConnectionFactory>(),
            Mock.Of<IAiVehicleResolver>(),
            new AiTurnVehicleTracker(),
            new AiTurnSuggestedPrompts(),
            guided);

        var result = await tool.ExecuteAsync(
            new AiToolExecutionContext(Tenant, 1, IsPlatformSuperAdmin: true),
            new Dictionary<string, object?>
            {
                ["companyId"] = 1L,
                ["imei"] = "862292058090598",
                ["name"] = "T1",
                ["category"] = "car"
            });

        result.Success.Should().BeFalse();
        guided.Choices!.Select(c => c.Value).Should().Contain("Model: teltonika_fmb920");
        guided.GuidedTask!.Steps.Single(s => s.State == AiTaskStepStates.Current).Key.Should().Be("tracker");
        mediator.VerifyNoOtherCalls();
    }
}
