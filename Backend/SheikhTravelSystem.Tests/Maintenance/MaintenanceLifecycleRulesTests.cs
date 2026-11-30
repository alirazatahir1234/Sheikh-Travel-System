using FluentAssertions;
using SheikhTravelSystem.Application.Features.MaintenanceModule;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;
using Xunit;

namespace SheikhTravelSystem.Tests.Maintenance;

/// <summary>The maintenance redesign's pure rules: stages and their gates, edits, task due dates, the queue and KPIs.</summary>
public class MaintenanceLifecycleRulesTests
{
    private static readonly DateTime Today = new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);

    private static WorkOrderGateFacts Facts(
        decimal estimate = 0, string? approved = null, string? second = null, decimal? limit = null,
        int? workshop = null, DateTime? slotStart = null, DateTime? slotEnd = null, int trips = 0, bool tripsAck = false,
        int? technician = null, decimal? odoIn = null, int photos = 0, int lines = 0, decimal? odoOut = null,
        bool waitingParts = false, bool roadTest = false, bool checkedWork = false, int invoices = 0)
        => new("PKR", estimate, approved, second, limit, workshop, slotStart, slotEnd, trips, tripsAck, technician, odoIn, photos,
            lines, odoOut, waitingParts, roadTest, checkedWork, invoices);

    // ── stages ──

    [Fact]
    public void Stages_run_in_order_and_closed_and_cancelled_are_final()
    {
        WorkOrderStages.Next(WorkOrderStages.Requested).Should().Be(WorkOrderStages.Approved);
        WorkOrderStages.Next(WorkOrderStages.QaCheck).Should().Be(WorkOrderStages.Closed);
        WorkOrderStages.Next(WorkOrderStages.Closed).Should().BeNull();
        WorkOrderStages.Next(WorkOrderStages.Cancelled).Should().BeNull();
        WorkOrderStages.Previous(WorkOrderStages.Requested).Should().BeNull();
        WorkOrderStages.Previous(WorkOrderStages.InShop).Should().Be(WorkOrderStages.Scheduled);
        WorkOrderStages.Previous(WorkOrderStages.Closed).Should().BeNull("a closed work order is final");
    }

    [Theory]
    [InlineData("Draft", "Requested")]
    [InlineData("Open", "Requested")]
    [InlineData("Assigned", "Scheduled")]
    [InlineData("InProgress", "InShop")]
    [InlineData("WaitingParts", "InShop")]
    [InlineData("Completed", "QaCheck")]
    [InlineData("Closed", "Closed")]
    [InlineData("Cancelled", "Cancelled")]
    [InlineData("InShop", "InShop")]
    public void Old_status_names_map_to_stages(string legacy, string stage)
        => WorkOrderStages.FromLegacy(legacy).Should().Be(stage);

    [Fact]
    public void Unknown_status_maps_to_nothing() => WorkOrderStages.FromLegacy("Teleported").Should().BeNull();

    [Fact]
    public void Only_one_step_moves_are_allowed()
    {
        WorkOrderGateRules.IsOneStepForward(WorkOrderStages.Requested, WorkOrderStages.Approved).Should().BeTrue();
        WorkOrderGateRules.IsOneStepForward(WorkOrderStages.Requested, WorkOrderStages.InShop).Should().BeFalse("the audit: Open → InProgress skipped approval and scheduling");
        WorkOrderGateRules.IsOneStepForward(WorkOrderStages.InShop, WorkOrderStages.Closed).Should().BeFalse("the audit: InProgress → Completed skipped QA");
        WorkOrderGateRules.IsOneStepBack(WorkOrderStages.QaCheck, WorkOrderStages.InShop).Should().BeTrue();
    }

    // ── gates ──

    [Fact]
    public void Approval_needs_an_estimate_and_an_approver()
    {
        WorkOrderGateRules.MissingFor(WorkOrderStages.Approved, Facts())
            .Should().BeEquivalentTo(["Add an estimate (labour or parts).", "An approver must approve the estimate."]);
        WorkOrderGateRules.MissingFor(WorkOrderStages.Approved, Facts(estimate: 19_000, approved: "Ops manager")).Should().BeEmpty();
    }

    [Fact]
    public void Above_the_limit_a_second_approver_is_needed()
    {
        var f = Facts(estimate: 30_000, approved: "Ops manager", limit: 25_000);
        WorkOrderGateRules.MissingFor(WorkOrderStages.Approved, f).Should().ContainSingle()
            .Which.Should().Contain("PKR 25,000").And.Contain("second approver");
        WorkOrderGateRules.MissingFor(WorkOrderStages.Approved, f with { SecondApprovedBy = "Finance" }).Should().BeEmpty();
        WorkOrderGateRules.NeedsSecondApproval(25_000, 25_000).Should().BeFalse("at the limit is within the limit");
        WorkOrderGateRules.NeedsSecondApproval(99_000, null).Should().BeFalse("no limit set = one approval");
    }

    [Fact]
    public void Scheduling_needs_a_workshop_a_slot_and_the_trips_handled()
    {
        var start = Today.AddHours(9);
        WorkOrderGateRules.MissingFor(WorkOrderStages.Scheduled, Facts()).Should().HaveCount(2);
        WorkOrderGateRules.MissingFor(WorkOrderStages.Scheduled, Facts(workshop: 3, slotStart: start, slotEnd: start))
            .Should().ContainSingle().Which.Should().Contain("end after it starts");
        WorkOrderGateRules.MissingFor(WorkOrderStages.Scheduled, Facts(workshop: 3, slotStart: start, slotEnd: start.AddHours(2), trips: 2))
            .Should().ContainSingle().Which.Should().StartWith("2 trips");
        WorkOrderGateRules.MissingFor(WorkOrderStages.Scheduled, Facts(workshop: 3, slotStart: start, slotEnd: start.AddHours(2), trips: 2, tripsAck: true))
            .Should().BeEmpty();
    }

    [Fact]
    public void Check_in_needs_a_technician_odometer_and_a_photo()
    {
        WorkOrderGateRules.MissingFor(WorkOrderStages.InShop, Facts()).Should().HaveCount(3);
        WorkOrderGateRules.MissingFor(WorkOrderStages.InShop, Facts(technician: 4, odoIn: 16_412, photos: 1)).Should().BeEmpty();
    }

    [Fact]
    public void QA_needs_lines_an_odometer_out_not_below_in_and_no_parts_awaited()
    {
        WorkOrderGateRules.MissingFor(WorkOrderStages.QaCheck, Facts(odoIn: 16_412)).Should().HaveCount(2);
        WorkOrderGateRules.MissingFor(WorkOrderStages.QaCheck, Facts(odoIn: 16_412, lines: 2, odoOut: 16_400))
            .Should().ContainSingle().Which.Should().Contain("cannot be lower");
        WorkOrderGateRules.MissingFor(WorkOrderStages.QaCheck, Facts(odoIn: 16_412, lines: 2, odoOut: 16_420, waitingParts: true))
            .Should().ContainSingle().Which.Should().Contain("Parts are still awaited");
        WorkOrderGateRules.MissingFor(WorkOrderStages.QaCheck, Facts(odoIn: 16_412, lines: 2, odoOut: 16_420)).Should().BeEmpty();
    }

    [Fact]
    public void Closing_needs_road_test_checklist_and_invoice()
    {
        WorkOrderGateRules.MissingFor(WorkOrderStages.Closed, Facts()).Should().HaveCount(3);
        WorkOrderGateRules.MissingFor(WorkOrderStages.Closed, Facts(roadTest: true, checkedWork: true, invoices: 1)).Should().BeEmpty();
    }

    // ── edits ──

    [Fact]
    public void The_estimate_is_fixed_once_approved_and_a_closed_order_is_final()
    {
        WorkOrderEditRules.Problem(WorkOrderStages.Requested, new SaveWorkOrderPlanDto(EstimateLabour: 2_700)).Should().BeNull();
        WorkOrderEditRules.Problem(WorkOrderStages.Approved, new SaveWorkOrderPlanDto(EstimateLabour: 2_700)).Should().Contain("Move the work order back");
        WorkOrderEditRules.Problem(WorkOrderStages.Closed, new SaveWorkOrderPlanDto(Notes: "x")).Should().Contain("closed");
        WorkOrderEditRules.Problem(WorkOrderStages.Cancelled, new SaveWorkOrderPlanDto(Notes: "x")).Should().Contain("closed");
    }

    [Fact]
    public void Fields_belong_to_their_stage()
    {
        WorkOrderEditRules.Problem(WorkOrderStages.InShop, new SaveWorkOrderPlanDto(WorkshopId: 2)).Should().Contain("already in the shop");
        WorkOrderEditRules.Problem(WorkOrderStages.Scheduled, new SaveWorkOrderPlanDto(OdometerOut: 1)).Should().Contain("Odometer out");
        WorkOrderEditRules.Problem(WorkOrderStages.QaCheck, new SaveWorkOrderPlanDto(OdometerIn: 1)).Should().Contain("Odometer in");
        WorkOrderEditRules.Problem(WorkOrderStages.Scheduled, new SaveWorkOrderPlanDto(WaitingParts: true)).Should().Contain("in the shop");
        WorkOrderEditRules.Problem(WorkOrderStages.InShop, new SaveWorkOrderPlanDto(RoadTestPassed: true)).Should().Contain("QA");
        WorkOrderEditRules.Problem(WorkOrderStages.QaCheck, new SaveWorkOrderPlanDto(RoadTestPassed: true, WorkChecked: true, OdometerOut: 16_420)).Should().BeNull();
        WorkOrderEditRules.Problem(WorkOrderStages.Requested, new SaveWorkOrderPlanDto(Priority: "Whenever")).Should().Contain("Priority");
    }

    // ── preventive tasks ──

    [Fact]
    public void A_task_is_due_on_whichever_comes_first()
    {
        var interval = new ServiceInterval(EveryKm: 5_000, EveryMonths: 6, EveryEngineHours: 250);
        var due = ServiceTaskRules.NextDue(interval, Today, 11_000, 400);
        due.Km.Should().Be(16_000);
        due.Date.Should().Be(Today.AddMonths(6));
        due.EngineHours.Should().Be(650);

        ServiceTaskRules.Status(due, 16_410, 410, Today, interval).Should().Be(ServiceTaskRules.Overdue, "km passed although months have not");
        ServiceTaskRules.Status(due, 15_600, 410, Today, interval).Should().Be(ServiceTaskRules.DueSoon);
        ServiceTaskRules.Status(due, 12_000, 410, Today.AddMonths(6).AddDays(1), interval).Should().Be(ServiceTaskRules.Overdue, "time passed although km have not");
        ServiceTaskRules.Status(due, 12_000, 640, Today, interval).Should().Be(ServiceTaskRules.DueSoon, "engine hours within 50");
        ServiceTaskRules.Status(due, 12_000, 410, Today, interval).Should().Be(ServiceTaskRules.Upcoming);
    }

    [Fact]
    public void A_task_uses_its_own_due_soon_margin()
    {
        var interval = new ServiceInterval(EveryKm: 10_000, EveryMonths: null, EveryEngineHours: null, DueSoonKm: 800);
        var due = ServiceTaskRules.NextDue(interval, Today, 10_100, null);
        ServiceTaskRules.Status(due, 19_350, null, Today, interval).Should().Be(ServiceTaskRules.DueSoon, "within the task's 800 km of 20,100 (the default 500 km would still say Upcoming)");
        ServiceTaskRules.Status(due, 19_250, null, Today, interval).Should().Be(ServiceTaskRules.Upcoming, "more than 800 km to go");
    }

    [Fact]
    public void A_dimension_without_a_last_value_is_not_guessed()
    {
        var due = ServiceTaskRules.NextDue(new ServiceInterval(5_000, null, 250), null, null, null);
        due.Should().Be(new ServiceDue(null, null, null));
    }

    [Theory]
    [InlineData("Mileage", 5000, 5000.0, null, null, null)]
    [InlineData("Months", 6, null, 6, null, null)]
    [InlineData("EngineHours", 250, null, null, 250.0, null)]
    [InlineData("Days", 90, null, null, null, 90)]
    public void Old_single_interval_rows_still_work(string type, int value, double? km, int? months, double? hours, int? days)
    {
        var i = ServiceInterval.FromLegacy(type, value);
        i.EveryKm.Should().Be((decimal?)km);
        i.EveryMonths.Should().Be(months);
        i.EveryEngineHours.Should().Be((decimal?)hours);
        i.EveryDays.Should().Be(days);
    }

    [Fact]
    public void Due_text_reads_like_the_design()
    {
        ServiceTaskRules.DueText(new ServiceDue(null, 16_000, null), 16_410, Today).Should().Be("Overdue 410 km");
        ServiceTaskRules.DueText(new ServiceDue(null, 11_673, null), 11_033, Today).Should().Be("in 640 km");
        ServiceTaskRules.DueText(new ServiceDue(Today.AddDays(3), null, null), 0, Today).Should().Be("in 3 days");
        ServiceTaskRules.DueText(new ServiceDue(Today.AddDays(-1), null, null), 0, Today).Should().Be("Overdue 1 day");
    }

    [Fact]
    public void Schedule_list_status_now_checks_every_dimension()
    {
        // An old mileage row with a date that has passed used to stay "Upcoming" because only the mileage was checked.
        MaintenanceScheduleHelper.ComputeStatus("Mileage", Today.AddDays(-1), 20_000, null, 10_000, null, Today)
            .Should().Be(MaintenanceScheduleHelper.StatusUpcoming, "the old helper is unchanged");
        ServiceTaskRules.Status(new ServiceDue(Today.AddDays(-1), 20_000, null), 10_000, null, Today)
            .Should().Be(ServiceTaskRules.Overdue);
    }

    // ── command center ──

    [Fact]
    public void Queue_ranks_by_risk_then_age()
    {
        AttentionItemDto Item(string key, string sev, int hoursAgo) =>
            new(key, AttentionSources.PmDue, 1, "LEB-8825", null, "t", null, sev, Today.AddHours(-hoursAgo), AttentionActions.Schedule, 1, null);
        var ranked = CommandCenterRules.Rank([Item("a", "Low", 100), Item("b", "Critical", 1), Item("c", "High", 5), Item("d", "High", 50)]);
        ranked.Select(r => r.Key).Should().Equal("b", "d", "c", "a");
    }

    [Fact]
    public void Request_priority_becomes_queue_severity()
    {
        AttentionSeverity.FromPriority("Critical").Should().Be(AttentionSeverity.Critical);
        AttentionSeverity.FromPriority("high").Should().Be(AttentionSeverity.High);
        AttentionSeverity.FromPriority(null).Should().Be(AttentionSeverity.Medium);
        CommandCenterRules.PmSeverity(ServiceTaskRules.Overdue).Should().Be(AttentionSeverity.Medium);
        CommandCenterRules.PmSeverity(ServiceTaskRules.DueSoon).Should().Be(AttentionSeverity.Low);
    }

    [Fact]
    public void Uptime_counts_workshop_time_once_per_vehicle()
    {
        var start = Today.AddDays(-30);
        // 2 vehicles × 30 days; vehicle 1 in the shop for 3 days with two overlapping work orders.
        var pct = CommandCenterRules.UptimePct(2,
            [(1, start.AddDays(10), start.AddDays(12)), (1, start.AddDays(11), start.AddDays(13))], start, Today);
        pct.Should().Be(95.0m);
        CommandCenterRules.UptimePct(0, [], start, Today).Should().BeNull();
        CommandCenterRules.UptimePct(1, [(1, start.AddDays(-5), null)], start, Today).Should().Be(0m, "still in the shop");
    }

    [Fact]
    public void Compliance_and_cost_per_km_have_no_fake_numbers()
    {
        CommandCenterRules.PmCompliancePct(0, 0).Should().BeNull();
        CommandCenterRules.PmCompliancePct(16, 2).Should().Be(88m);
        CommandCenterRules.CostPerKm(184_000, 0).Should().BeNull();
        CommandCenterRules.CostPerKm(184_000, 27_000).Should().Be(6.81m);
    }

    // ── alerts ──

    [Fact]
    public void One_alert_per_document_by_threshold()
    {
        MaintenanceAlertRules.ForDocument("Fitness", Today.AddDays(40), Today).Should().BeNull();
        MaintenanceAlertRules.ForDocument("Fitness", Today.AddDays(30), Today)!.Title.Should().Be("Fitness expires within 30 days");
        MaintenanceAlertRules.ForDocument("Fitness", Today.AddDays(10), Today)!.Title.Should().Be("Fitness expires within 15 days");
        MaintenanceAlertRules.ForDocument("Fitness", Today.AddDays(3), Today)!.Severity.Should().Be("Critical");
        MaintenanceAlertRules.ForDocument("Fitness", Today, Today)!.Title.Should().Be("Fitness expires within 7 days");
        MaintenanceAlertRules.ForDocument("Fitness", Today.AddDays(-1), Today)!.Title.Should().Be("Fitness expired");
    }
}
