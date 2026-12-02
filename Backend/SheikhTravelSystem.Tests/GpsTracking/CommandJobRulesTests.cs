using FluentAssertions;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;
using Xunit;

namespace SheikhTravelSystem.Tests.GpsTracking;

public class CommandScheduleRulesTests
{
    private static readonly TimeZoneInfo Karachi = TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi");
    private static readonly TimeZoneInfo Dubai = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dubai");
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    private static DateTime Utc(int y, int mo, int d, int h, int mi) => new(y, mo, d, h, mi, 0, DateTimeKind.Utc);

    [Fact]
    public void Every_day_at_03_00_means_03_00_in_the_company_s_timezone()
    {
        // 29 Nov 2026 12:00 UTC is 17:00 in Karachi; the next 03:00 there is 30 Nov 03:00 = 29 Nov 22:00 UTC.
        var next = CommandScheduleRules.NextRunUtc(
            ScheduleRecurrence.Daily, null, new TimeOnly(3, 0), [], Karachi, Utc(2026, 11, 29, 12, 0));

        next.Should().Be(Utc(2026, 11, 29, 22, 0));
        CommandScheduleRules.NextRunUtc(ScheduleRecurrence.Daily, null, new TimeOnly(3, 0), [], Dubai, Utc(2026, 11, 29, 12, 0))
            .Should().Be(Utc(2026, 11, 29, 23, 0));
    }

    [Fact]
    public void The_next_run_is_always_strictly_after_the_run_that_just_happened()
    {
        var ran = Utc(2026, 11, 29, 22, 0);

        CommandScheduleRules.NextRunUtc(ScheduleRecurrence.Daily, null, new TimeOnly(3, 0), [], Karachi, ran)
            .Should().Be(ran.AddDays(1));
    }

    [Fact]
    public void Weekly_runs_only_on_the_chosen_days()
    {
        // Sunday 29 Nov 2026 noon UTC; Monday and Friday at 09:00 Karachi → Monday 30 Nov 04:00 UTC.
        var days = new[] { DayOfWeek.Monday, DayOfWeek.Friday };
        var first = CommandScheduleRules.NextRunUtc(ScheduleRecurrence.Weekly, null, new TimeOnly(9, 0), days, Karachi, Utc(2026, 11, 29, 12, 0));
        var second = CommandScheduleRules.NextRunUtc(ScheduleRecurrence.Weekly, null, new TimeOnly(9, 0), days, Karachi, first!.Value);

        first.Should().Be(Utc(2026, 11, 30, 4, 0));
        second.Should().Be(Utc(2026, 12, 4, 4, 0));
        CommandScheduleRules.NextRunUtc(ScheduleRecurrence.Weekly, null, new TimeOnly(9, 0), [], Karachi, Utc(2026, 11, 29, 12, 0))
            .Should().BeNull("a weekly schedule needs at least one day");
    }

    [Fact]
    public void A_one_off_schedule_runs_once_and_never_in_the_past()
    {
        var at = new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Unspecified);

        CommandScheduleRules.NextRunUtc(ScheduleRecurrence.Once, at, null, [], Karachi, Utc(2026, 11, 29, 12, 0))
            .Should().Be(Utc(2026, 11, 30, 22, 0));
        CommandScheduleRules.NextRunUtc(ScheduleRecurrence.Once, at, null, [], Karachi, Utc(2026, 11, 30, 22, 0))
            .Should().BeNull("after it has run there is no next run");
    }

    [Fact]
    public void A_time_skipped_by_a_clock_change_moves_forward_an_hour()
    {
        // 29 Mar 2026: London skips 01:00–02:00.
        var next = CommandScheduleRules.NextRunUtc(
            ScheduleRecurrence.Daily, null, new TimeOnly(1, 30), [], London, Utc(2026, 3, 28, 12, 0));

        next.Should().Be(Utc(2026, 3, 29, 1, 30), "01:30 does not exist that night; 02:30 BST is 01:30 UTC");
    }

    [Theory]
    [InlineData("status", true)]
    [InlineData("positionSingle", true)]
    [InlineData("engineStop", false)]
    [InlineData("relayOn", false)]
    [InlineData("customSms", false)]
    [InlineData("nonsense", false)]
    public void Immobilise_relay_and_free_text_SMS_cannot_be_scheduled(string commandType, bool allowed)
        => CommandScheduleRules.AllowedCommand(commandType).Should().Be(allowed);

    [Fact]
    public void Days_and_times_round_trip()
    {
        CommandScheduleRules.FormatDays(CommandScheduleRules.ParseDays("5, 1,1,9,x")).Should().Be("1,5");
        CommandScheduleRules.FormatTime(CommandScheduleRules.ParseTime("3:00")).Should().Be("03:00");
        CommandScheduleRules.ParseTime("25:00").Should().BeNull();
        CommandScheduleRules.FormatLocalDateTime(CommandScheduleRules.ParseLocalDateTime("2026-12-01T03:00")).Should().Be("2026-12-01T03:00");
    }
}

public class CommandAutomationRulesTests
{
    private static AutomationCondition Condition(
        string[] types, int? geofence = null, string? start = null, string? end = null)
        => new(types, geofence,
            start is null ? null : TimeOnly.Parse(start), end is null ? null : TimeOnly.Parse(end), null, 24);

    [Theory]
    [InlineData("23:30", true)]
    [InlineData("02:10", true)]
    [InlineData("04:59", true)]
    [InlineData("05:00", false)]
    [InlineData("12:00", false)]
    [InlineData("22:59", false)]
    public void A_night_window_crosses_midnight(string local, bool inside)
        => CommandAutomationRules.InWindow(TimeOnly.Parse(local), new TimeOnly(23, 0), new TimeOnly(5, 0)).Should().Be(inside);

    [Fact]
    public void No_window_means_all_day()
    {
        CommandAutomationRules.InWindow(new TimeOnly(12, 0), null, null).Should().BeTrue();
        CommandAutomationRules.InWindow(new TimeOnly(12, 0), new TimeOnly(8, 0), new TimeOnly(8, 0)).Should().BeTrue();
    }

    [Fact]
    public void A_geofence_exit_at_night_from_the_depot_matches_and_nothing_else_does()
    {
        var rule = Condition(["geofence_exit"], geofence: 7, start: "23:00", end: "05:00");

        CommandAutomationRules.MatchesAlert(rule, "geofence_exit", 7, new TimeOnly(2, 10)).Should().BeTrue();
        CommandAutomationRules.MatchesAlert(rule, "GEOFENCE_EXIT", 7, new TimeOnly(2, 10)).Should().BeTrue();
        CommandAutomationRules.MatchesAlert(rule, "geofence_exit", 8, new TimeOnly(2, 10)).Should().BeFalse("another geofence");
        CommandAutomationRules.MatchesAlert(rule, "geofence_exit", 7, new TimeOnly(14, 0)).Should().BeFalse("daytime");
        CommandAutomationRules.MatchesAlert(rule, "geofence_enter", 7, new TimeOnly(2, 10)).Should().BeFalse("another alert");
    }

    [Fact]
    public void Locate_every_2_minutes_for_30_minutes_is_16_sends()
    {
        var first = new DateTime(2026, 11, 29, 21, 0, 0, DateTimeKind.Utc);

        var runs = CommandAutomationRules.PlannedRuns(first, 2, 30);

        runs.Should().HaveCount(16);
        runs[0].Should().Be(first);
        runs[^1].Should().Be(first.AddMinutes(30));
        CommandAutomationRules.PlannedRuns(first, null, null).Should().Equal(first);
    }

    [Fact]
    public void Repeats_are_capped_so_a_tracker_is_never_flooded()
        => CommandAutomationRules.PlannedRuns(DateTime.UtcNow, 1, 24 * 60).Should().HaveCount(CommandAutomationRules.MaxRunsPerTrigger);

    [Fact]
    public void Offline_for_six_hours_waits_six_hours_after_the_tracker_went_offline()
    {
        var wentOffline = new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);

        CommandAutomationRules.FirstRunUtc(wentOffline, 6).Should().Be(wentOffline.AddHours(6));
        CommandAutomationRules.FirstRunUtc(wentOffline, null).Should().Be(wentOffline);
    }

    [Theory]
    [InlineData("engineStop", true, "NeedsApproval")]
    [InlineData("relayOn", true, "NeedsApproval")]
    [InlineData("relayOff", true, "NeedsApproval")]
    [InlineData("positionSingle", false, "Auto")]
    [InlineData("restart", false, "Auto")]
    public void Critical_commands_from_an_automation_always_wait_for_a_person(string commandType, bool needsApproval, string guard)
    {
        CommandAutomationRules.NeedsApproval(commandType).Should().Be(needsApproval);
        CommandAutomationRules.Guard(commandType).Should().Be(guard);
    }

    [Fact]
    public void A_rental_is_overdue_only_while_the_car_is_out_unpaid_past_the_grace_hours()
    {
        var end = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
        var now = end.AddHours(25);

        CommandAutomationRules.IsRentalOverdue(end, null, "PickedUp", "Unpaid", 24, now).Should().BeTrue();
        CommandAutomationRules.IsRentalOverdue(end, null, "PickedUp", "Partial", 24, now).Should().BeTrue();
        CommandAutomationRules.IsRentalOverdue(end, null, "PickedUp", "Paid", 24, now).Should().BeFalse("paid in full");
        CommandAutomationRules.IsRentalOverdue(end, now, "PickedUp", "Unpaid", 24, now).Should().BeFalse("returned");
        CommandAutomationRules.IsRentalOverdue(end, null, "Returned", "Unpaid", 24, now).Should().BeFalse();
        CommandAutomationRules.IsRentalOverdue(end, null, "PickedUp", "Unpaid", 24, end.AddHours(23)).Should().BeFalse("still in the grace hours");
    }

    [Fact]
    public void One_alert_or_rental_has_one_trigger_key()
    {
        CommandAutomationRules.TriggerKey(AutomationTrigger.Alert, 42).Should().Be("alert:42");
        CommandAutomationRules.TriggerKey(AutomationTrigger.RentalOverdue, 42).Should().Be("rental:42");
    }
}

public class CommandAnnouncementRulesTests
{
    private static ChangedCommandRow Command(string type, string status, string? requestedBy = "15", string? error = null)
        => new(9, 3, type, status, requestedBy, "Unpaid rental", error, 77, "LHR-2041", "console", DateTime.UtcNow);

    [Fact]
    public void A_command_waiting_for_approval_goes_to_the_approvers()
    {
        var notice = CommandAnnouncementRules.For(Command("engineStop", GpsCommandStatuses.PendingApproval)).Single();

        notice.Audience.Should().Be(AnnouncementAudience.Approvers);
        notice.Title.Should().Be("Approval needed: Immobilise LHR-2041");
        notice.Message.Should().Contain("Unpaid rental");
        notice.TemplateKey.Should().Be(CommandAnnouncementRules.KeyApproval);
    }

    [Fact]
    public void An_armed_immobilise_warns_the_driver()
    {
        var notice = CommandAnnouncementRules.For(Command("engineStop", GpsCommandStatuses.Armed)).Single();

        notice.Audience.Should().Be(AnnouncementAudience.Driver);
        notice.Message.Should().Contain("will be immobilised when it stops");
        CommandAnnouncementRules.For(Command("positionSingle", GpsCommandStatuses.Armed)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(GpsCommandStatuses.Acknowledged, "Done: Request location LHR-2041")]
    [InlineData(GpsCommandStatuses.Failed, "Failed: Request location LHR-2041")]
    [InlineData(GpsCommandStatuses.Expired, "Expired: Request location LHR-2041")]
    public void The_requester_hears_how_it_ended(string status, string title)
    {
        var notice = CommandAnnouncementRules.For(Command("positionSingle", status)).Single();

        notice.Audience.Should().Be(AnnouncementAudience.Requester);
        notice.Title.Should().Be(title);
    }

    [Fact]
    public void Sending_and_pending_are_not_announced()
    {
        CommandAnnouncementRules.For(Command("status", GpsCommandStatuses.Pending)).Should().BeEmpty();
        CommandAnnouncementRules.For(Command("status", GpsCommandStatuses.Sent)).Should().BeEmpty();
    }

    [Fact]
    public void Machines_are_never_a_requester_to_notify()
    {
        CommandAnnouncementRules.RequesterUserId("15").Should().Be(15);
        CommandAnnouncementRules.RequesterUserId("automation:4").Should().BeNull();
        CommandAnnouncementRules.RequesterUserId("schedule:2").Should().BeNull();
        CommandAnnouncementRules.RequesterUserId(null).Should().BeNull();
        CommandAnnouncementRules.For(Command("engineStop", GpsCommandStatuses.PendingApproval, "automation:4"))
            .Single().Message.Should().StartWith("An automation asked");
    }
}
