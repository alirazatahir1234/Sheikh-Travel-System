using Dapper;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter;
using SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs;
using SheikhTravelSystem.Infrastructure.Services.Gps;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;
using Xunit;

namespace SheikhTravelSystem.Tests.GpsTracking.LiveSql;

/// <summary>
/// Command Center schedules and automations on a real SQL Server (the throwaway database of the
/// live fixture): tenant isolation of every new repository method, claim-once for two workers,
/// one alert planning its runs once, critical commands waiting for approval, and announcements.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class CommandJobsLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private async Task<TenantSeed> NewCompanyAsync(string prefix)
        => await fixture.CreateTenantAsync($"{prefix}-{Guid.NewGuid():N}"[..24], enableTravel: false);

    private ICommandJobsRepository Repo(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ICommandJobsRepository>();

    /// <summary>A vehicle with a tracker (not linked to Traccar, so nothing leaves the test).</summary>
    private async Task<(int VehicleId, int DeviceId)> VehicleWithTrackerAsync(TenantSeed company, bool supportsCutoff = false)
    {
        using var db = fixture.OpenDb();
        var vehicleId = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (Name, RegistrationNumber, TenantId, BranchId)
            OUTPUT INSERTED.Id VALUES (N'Test car', @Plate, @TenantId, @BranchId);
            """, new { Plate = $"T-{Guid.NewGuid():N}"[..10], company.TenantId, company.BranchId });
        var deviceId = await db.ExecuteScalarAsync<int>("""
            INSERT INTO GpsDevices (UniqueId, Name, TenantId, VehicleId, IsDeleted, IsActive, SupportsEngineCutoff)
            OUTPUT INSERTED.Id VALUES (@UniqueId, N'Tracker', @TenantId, @VehicleId, 0, 1, @Cutoff);
            """, new { UniqueId = $"86{Random.Shared.NextInt64(1_000_000_000_000, 9_999_999_999_999)}", company.TenantId, VehicleId = vehicleId, Cutoff = supportsCutoff });
        return (vehicleId, deviceId);
    }

    private static CommandScheduleRecord Schedule(IReadOnlyList<int> devices) => new(
        "Nightly health", "status", null, ScheduleTarget.Devices,
        System.Text.Json.JsonSerializer.Serialize(devices), null, ScheduleRecurrence.Daily, null, new TimeOnly(3, 0), null, "Asia/Karachi");

    private static CommandAutomationRecord Automation(string command, string alertTypes = "geofence_exit", int? every = null, int? @for = null) => new(
        "Night exit", AutomationTrigger.Alert, alertTypes, null, null, null, null, 0, null, command, every, @for, false);

    [TravelLiveSqlFact]
    public async Task The_migration_creates_the_tables_seeds_the_permissions_and_starts_the_alert_cursor_at_the_newest_alert()
    {
        using var db = fixture.OpenDb();
        var tables = (await db.QueryAsync<string>("""
            SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_NAME IN (N'GpsCommandSchedules', N'GpsCommandAutomations', N'GpsCommandAutomationRuns',
                                 N'GpsCommandJobCursors', N'GpsCommandAnnouncements')
            """)).ToList();
        tables.Should().HaveCount(5);

        var permissions = (await db.QueryAsync<string>(
            "SELECT PermissionCode FROM Permissions WHERE PermissionCode IN (N'Gps.CommandSchedule', N'Gps.CommandAutomate')")).ToList();
        permissions.Should().BeEquivalentTo([GpsPermissions.CommandSchedule, GpsPermissions.CommandAutomate]);

        (await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM GpsCommandJobCursors WHERE Name IN (N'alerts', N'announce')"))
            .Should().Be(2);
    }

    [TravelLiveSqlFact]
    public async Task One_company_never_sees_or_changes_another_company_s_schedules_automations_or_runs()
    {
        var a = await NewCompanyAsync("cj-iso-a");
        var b = await NewCompanyAsync("cj-iso-b");
        var (_, deviceA) = await VehicleWithTrackerAsync(a);
        var (_, deviceB) = await VehicleWithTrackerAsync(b);
        using var scope = fixture.Provider.CreateScope();
        var repo = Repo(scope);

        var scheduleA = await repo.InsertScheduleAsync(a.TenantId, Schedule([deviceA]), DateTime.UtcNow.AddHours(1), a.UserId);
        var automationA = await repo.InsertAutomationAsync(a.TenantId, Automation("positionSingle"), a.UserId);

        (await repo.ListSchedulesAsync(b.TenantId)).Should().NotContain(s => s.Id == scheduleA);
        (await repo.GetScheduleAsync(b.TenantId, scheduleA)).Should().BeNull();
        (await repo.UpdateScheduleAsync(b.TenantId, scheduleA, Schedule([deviceB]), DateTime.UtcNow)).Should().BeFalse();
        (await repo.SetScheduleEnabledAsync(b.TenantId, scheduleA, false, null)).Should().BeFalse();
        (await repo.DeleteScheduleAsync(b.TenantId, scheduleA)).Should().BeFalse();

        (await repo.ListAutomationsAsync(b.TenantId)).Should().NotContain(x => x.Id == automationA);
        (await repo.GetAutomationAsync(b.TenantId, automationA)).Should().BeNull();
        (await repo.UpdateAutomationAsync(b.TenantId, automationA, Automation("status"))).Should().BeFalse();
        (await repo.SetAutomationEnabledAsync(b.TenantId, automationA, false)).Should().BeFalse();
        (await repo.DeleteAutomationAsync(b.TenantId, automationA)).Should().BeFalse();
        (await repo.ListAutomationRunsAsync(b.TenantId, automationA, 10)).Should().BeEmpty();

        // Another company's tracker, branch or geofence is not accepted as one's own.
        (await repo.FilterTenantDevicesAsync(b.TenantId, [deviceA, deviceB])).Should().Equal(deviceB);
        (await repo.BranchBelongsToTenantAsync(b.TenantId, a.BranchId)).Should().BeFalse();
        (await repo.ResolveScheduleDevicesAsync(b.TenantId, ScheduleTarget.Devices, [deviceA], null)).Should().BeEmpty();
        (await repo.ResolveScheduleDevicesAsync(b.TenantId, ScheduleTarget.Branch, [], a.BranchId)).Should().BeEmpty();
        (await repo.GetOverdueRentalsAsync(b.TenantId, 0, DateTime.UtcNow, null)).Should().BeEmpty();

        // A run can only be planned for the automation's own company.
        (await repo.PlanRunsAsync([new PlannedAutomationRun(b.TenantId, automationA, "alert:1", 0, 1, deviceB, DateTime.UtcNow, null)]))
            .Should().Be(0);

        // And the owner still has everything.
        (await repo.GetScheduleAsync(a.TenantId, scheduleA)).Should().NotBeNull();
        (await repo.GetAutomationAsync(a.TenantId, automationA)).Should().NotBeNull();
    }

    [TravelLiveSqlFact]
    public async Task Two_workers_never_run_the_same_schedule_twice()
    {
        var a = await NewCompanyAsync("cj-claim");
        var (_, device) = await VehicleWithTrackerAsync(a);
        using var scope = fixture.Provider.CreateScope();
        var repo = Repo(scope);
        var due = DateTime.UtcNow.AddMinutes(-1);
        due = new DateTime(due.Ticks - due.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        var id = await repo.InsertScheduleAsync(a.TenantId, Schedule([device]), due, a.UserId);

        var next = due.AddDays(1);
        var claims = await Task.WhenAll(
            repo.ClaimScheduleRunAsync(a.TenantId, id, due, next, DateTime.UtcNow),
            repo.ClaimScheduleRunAsync(a.TenantId, id, due, next, DateTime.UtcNow));

        claims.Count(c => c).Should().Be(1);
        (await repo.GetScheduleAsync(a.TenantId, id))!.NextRunUtc.Should().Be(next);
    }

    [TravelLiveSqlFact]
    public async Task A_due_schedule_queues_its_command_for_each_tracker_once()
    {
        var a = await NewCompanyAsync("cj-run");
        var (_, device1) = await VehicleWithTrackerAsync(a);
        var (_, device2) = await VehicleWithTrackerAsync(a);
        using var scope = fixture.Provider.CreateScope();
        var repo = Repo(scope);
        var processor = scope.ServiceProvider.GetRequiredService<CommandJobsProcessor>();
        var id = await repo.InsertScheduleAsync(a.TenantId, Schedule([device1, device2]), DateTime.UtcNow.AddSeconds(-5), a.UserId);

        await processor.RunDueSchedulesAsync(DateTime.UtcNow, CancellationToken.None);
        await processor.RunDueSchedulesAsync(DateTime.UtcNow, CancellationToken.None);

        using var db = fixture.OpenDb();
        var jobs = (await db.QueryAsync<(int GpsDeviceId, string Status, string Source, string RequestedBy)>("""
            SELECT GpsDeviceId, Status, Source, RequestedBy FROM GpsDeviceCommands WHERE TenantId = @TenantId
            """, new { a.TenantId })).ToList();
        jobs.Should().HaveCount(2, "one per tracker, and the second pass found nothing due");
        jobs.Should().OnlyContain(j => j.Source == "schedule" && j.RequestedBy == $"schedule:{id}");
        var schedule = await repo.GetScheduleAsync(a.TenantId, id);
        schedule!.NextRunUtc.Should().BeAfter(DateTime.UtcNow);
        schedule.LastResult.Should().Be("2 of 2 trackers queued.");
    }

    [TravelLiveSqlFact]
    public async Task An_alert_plans_its_runs_once_and_a_critical_command_waits_for_approval()
    {
        var a = await NewCompanyAsync("cj-alert");
        var (vehicle, device) = await VehicleWithTrackerAsync(a, supportsCutoff: true);
        using var scope = fixture.Provider.CreateScope();
        var repo = Repo(scope);
        var processor = scope.ServiceProvider.GetRequiredService<CommandJobsProcessor>();

        var locate = await repo.InsertAutomationAsync(a.TenantId, Automation("positionSingle", "power_cut", every: 2, @for: 4), a.UserId);
        var immobilise = await repo.InsertAutomationAsync(a.TenantId, Automation("engineStop", "power_cut"), a.UserId);

        // Everything before this alert is history.
        await processor.PlanFromAlertsAsync(DateTime.UtcNow, CancellationToken.None);
        long alertId;
        using (var db = fixture.OpenDb())
        {
            alertId = await db.ExecuteScalarAsync<long>("""
                INSERT INTO GpsAlertEvents (VehicleId, EventType, Severity, Status, Latitude, Longitude, Speed, Message, Timestamp, CreatedAt, IsDeleted)
                OUTPUT INSERTED.Id VALUES (@VehicleId, N'power_cut', N'critical', N'active', 31.5, 74.3, 0, N'Power cut', SYSUTCDATETIME(), SYSUTCDATETIME(), 0);
                """, new { VehicleId = vehicle });
        }

        var planned = await processor.PlanFromAlertsAsync(DateTime.UtcNow, CancellationToken.None);
        planned.Should().Be(4, "locate now, +2 and +4 minutes, and one immobilise");

        // Replaying the same alert (cursor moved back) plans nothing new.
        using (var db = fixture.OpenDb())
            await db.ExecuteAsync("UPDATE GpsCommandJobCursors SET Value = @V WHERE Name = N'alerts'", new { V = alertId - 1 });
        (await processor.PlanFromAlertsAsync(DateTime.UtcNow, CancellationToken.None)).Should().Be(0);

        var sent = await processor.SendDueRunsAsync(DateTime.UtcNow, CancellationToken.None);
        sent.Should().Be(2, "the locate now and the immobilise are due; the repeats are later");

        using (var db = fixture.OpenDb())
        {
            var commands = (await db.QueryAsync<(string CommandType, string Status, string RequestedBy)>(
                "SELECT CommandType, Status, RequestedBy FROM GpsDeviceCommands WHERE TenantId = @TenantId AND GpsDeviceId = @Device",
                new { a.TenantId, Device = device })).ToList();
            commands.Should().ContainSingle(c => c.CommandType == "engineStop")
                .Which.Status.Should().Be(GpsCommandStatuses.PendingApproval, "a machine never stops a vehicle on its own");
            commands.Should().ContainSingle(c => c.CommandType == "positionSingle")
                .Which.RequestedBy.Should().Be($"automation:{locate}");
        }

        var runs = await repo.ListAutomationRunsAsync(a.TenantId, locate, 10);
        runs.Should().HaveCount(3);
        runs.Count(r => r.Status == AutomationRunStatus.Queued).Should().Be(1);
        runs.Count(r => r.Status == AutomationRunStatus.Due).Should().Be(2);
        (await repo.ListAutomationRunsAsync(a.TenantId, immobilise, 10)).Single().Status.Should().Be(AutomationRunStatus.Queued);
    }

    [TravelLiveSqlFact]
    public async Task A_finished_command_is_announced_to_its_requester_once()
    {
        var a = await NewCompanyAsync("cj-announce");
        var (_, device) = await VehicleWithTrackerAsync(a);
        using var scope = fixture.Provider.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<CommandJobsProcessor>();

        int commandId;
        using (var db = fixture.OpenDb())
        {
            commandId = await db.ExecuteScalarAsync<int>("""
                INSERT INTO GpsDeviceCommands (GpsDeviceId, CommandType, CommandKey, Status, TenantId, RequestedBy, RequestedAt, CreatedAt, UpdatedAt, IsDeleted)
                OUTPUT INSERTED.Id VALUES (@Device, N'positionSingle', N'positionSingle', N'expired', @TenantId, @User, SYSUTCDATETIME(), SYSUTCDATETIME(), SYSUTCDATETIME(), 0);
                """, new { Device = device, a.TenantId, User = a.UserId.ToString() });
        }

        await processor.AnnounceChangesAsync(DateTime.UtcNow, CancellationToken.None);
        using (var db = fixture.OpenDb())
            await db.ExecuteAsync("UPDATE GpsDeviceCommands SET UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id", new { Id = commandId });
        await processor.AnnounceChangesAsync(DateTime.UtcNow, CancellationToken.None);

        var calls = fixture.Notifications.Invocations
            .Where(i => i.Method.Name == nameof(INotificationService.CreateAndDispatchAsync))
            .Select(i => (NotificationCreateOptions)i.Arguments[0])
            .Where(o => o.TenantId == a.TenantId && o.ReferenceId == commandId)
            .ToList();
        calls.Should().HaveCount(2, "the bell and the push, once — not again on the second pass");
        calls.Should().OnlyContain(o => o.UserId == a.UserId && o.TemplateKey == CommandAnnouncementRules.KeyExpired
                                        && o.Module == CommandAnnouncementRules.Module);
    }
}
