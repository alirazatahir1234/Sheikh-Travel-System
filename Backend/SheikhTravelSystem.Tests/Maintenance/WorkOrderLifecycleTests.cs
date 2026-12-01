using FluentAssertions;
using SheikhTravelSystem.Application.Features.MaintenanceModule;

namespace SheikhTravelSystem.Tests.Maintenance;

/// <summary>SG-25: a work order cannot skip approval, check-in, check-out or QA.</summary>
public class WorkOrderLifecycleTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);

    private static WorkOrderGateSnapshot Wo(
        string status = "Open",
        int? workshopId = null,
        DateTime? start = null,
        DateTime? approvedAt = null,
        decimal? odoIn = null,
        decimal? odoOut = null,
        int lines = 0,
        bool roadTest = false,
        bool invoice = false,
        decimal labor = 0m) =>
        new(status, workshopId, start, approvedAt, odoIn, odoOut, labor, 0m, lines, roadTest, invoice);

    [Fact]
    public void Scheduling_needs_approval_workshop_and_slot()
    {
        WorkOrderLifecycle.MissingFor(Wo(), "Assigned").Should().BeEquivalentTo(
            "Approve the estimate", "Choose a workshop", "Book a start time");

        WorkOrderLifecycle.MissingFor(Wo(workshopId: 2, start: Now, approvedAt: Now), "Assigned").Should().BeEmpty();
    }

    [Theory]
    [InlineData("InProgress")]
    [InlineData("WaitingParts")]
    public void Starting_work_needs_odometer_in(string target)
    {
        WorkOrderLifecycle.MissingFor(Wo("Assigned", workshopId: 2, start: Now, approvedAt: Now), target)
            .Should().ContainSingle().Which.Should().Be("Record the odometer at check-in");

        WorkOrderLifecycle.MissingFor(Wo("Assigned", workshopId: 2, start: Now, approvedAt: Now, odoIn: 16_412m), target)
            .Should().BeEmpty();
    }

    [Fact]
    public void Starting_work_cannot_skip_approval_from_open()
    {
        WorkOrderLifecycle.MissingFor(Wo("Open", odoIn: 100m), "InProgress")
            .Should().Contain("Approve the estimate").And.Contain("Choose a workshop");
    }

    [Fact]
    public void Completing_needs_odometer_out_and_a_line()
    {
        var missing = WorkOrderLifecycle.MissingFor(Wo("InProgress", 2, Now, Now, odoIn: 16_412m), "Completed");
        missing.Should().BeEquivalentTo("Record the odometer at check-out", "Post at least one labour or part line");
    }

    [Fact]
    public void Completing_rejects_odometer_going_backwards()
    {
        WorkOrderLifecycle.MissingFor(Wo("InProgress", 2, Now, Now, odoIn: 16_412m, odoOut: 16_000m, lines: 1), "Completed")
            .Should().ContainSingle().Which.Should().Be("Odometer out cannot be lower than odometer in");
    }

    [Fact]
    public void Completing_with_only_an_estimate_is_not_enough()
    {
        // The estimate is copied into LaborCost at creation; lines are what prove the work.
        WorkOrderLifecycle.MissingFor(Wo("InProgress", 2, Now, Now, 100m, 150m, lines: 0, labor: 5_000m), "Completed")
            .Should().ContainSingle().Which.Should().Be("Post at least one labour or part line");
    }

    [Fact]
    public void Completing_with_everything_in_place_passes()
    {
        WorkOrderLifecycle.MissingFor(Wo("InProgress", 2, Now, Now, 100m, 150m, lines: 2), "Completed").Should().BeEmpty();
    }

    [Fact]
    public void Closing_needs_completion_road_test_and_invoice()
    {
        WorkOrderLifecycle.MissingFor(Wo("InProgress"), "Closed").Should().BeEquivalentTo(
            "Complete the work first", "Confirm the road test passed", "Confirm the invoice or parts slip is attached");

        WorkOrderLifecycle.MissingFor(Wo("Completed", roadTest: true, invoice: true), "Closed").Should().BeEmpty();
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Open")]
    public void Cancelling_or_reopening_has_no_gate(string target)
    {
        WorkOrderLifecycle.MissingFor(Wo("Assigned"), target).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Draft", "Assigned")]
    [InlineData("Open", "Assigned")]
    [InlineData("Assigned", "InProgress")]
    [InlineData("InProgress", "Completed")]
    [InlineData("WaitingParts", "Completed")]
    [InlineData("Completed", "Closed")]
    [InlineData("Closed", null)]
    [InlineData("Cancelled", null)]
    public void Next_status_follows_the_pipeline(string status, string? expected)
    {
        WorkOrderLifecycle.NextStatus(status).Should().Be(expected);
    }
}
