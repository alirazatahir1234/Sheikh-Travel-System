using System.Text;
using Dapper;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;
using Xunit;

namespace SheikhTravelSystem.Tests.Maintenance.LiveSql;

/// <summary>
/// The maintenance redesign on a real SQL Server (a throwaway database the fixture creates): the six stages with
/// their gates, closing the loop, approvals, trips in the slot, the old status endpoint, programs, counts, the
/// migration, and that no new repository method reads or changes another company's data.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class MaintenanceLifecycleLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private async Task<TenantSeed> CompanyAsync(string prefix)
    {
        var t = await fixture.CreateTenantAsync($"{prefix}-{Guid.NewGuid():N}"[..24], enableTravel: false);
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync("""
            IF NOT EXISTS (SELECT 1 FROM TenantBranding WHERE TenantId = @TenantId)
                INSERT INTO TenantBranding (TenantId, CurrencyCode, TimeZone) VALUES (@TenantId, N'PKR', N'Asia/Karachi');
            """, new { t.TenantId });
        return t;
    }

    private static async Task<int> InsertAsync(SqlConnection db, string table, object values)
    {
        // Fills any other NOT NULL column without a default, so the test only names what it cares about.
        var given = values.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(values), StringComparer.OrdinalIgnoreCase);
        var required = await db.QueryAsync<(string Name, string Type)>("""
            SELECT c.name, t.name FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID(@Table) AND c.is_nullable = 0 AND c.is_identity = 0 AND c.is_computed = 0
              AND c.default_object_id = 0
            """, new { Table = table });
        var p = new DynamicParameters();
        foreach (var (k, v) in given) p.Add(k, v);
        foreach (var (name, type) in required.Where(r => !given.ContainsKey(r.Name)))
            p.Add(name, type switch
            {
                "int" or "bigint" or "smallint" or "tinyint" => 1,
                "bit" => false,
                "decimal" or "numeric" or "float" or "money" => 0m,
                "date" or "datetime" or "datetime2" => DateTime.UtcNow,
                _ => $"t-{Guid.NewGuid():N}"[..12]
            });
        var cols = p.ParameterNames.ToList();
        return await db.ExecuteScalarAsync<int>(
            $"INSERT INTO {table} ({string.Join(", ", cols)}) OUTPUT INSERTED.Id VALUES ({string.Join(", ", cols.Select(c => "@" + c))})", p);
    }

    private sealed record Shop(int VehicleId, int ScheduleId, int WorkshopId, int TechnicianId, int PartId);

    private async Task<Shop> ShopAsync(TenantSeed t, decimal mileage = 16_410, int status = 1)
    {
        await using var db = fixture.OpenDb();
        var vehicleId = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (Name, RegistrationNumber, TenantId, BranchId, CurrentMileage, Status)
            OUTPUT INSERTED.Id VALUES (N'Corolla', @Plate, @TenantId, @BranchId, @Km, @Status);
            """, new { Plate = $"LEB-{Random.Shared.Next(1000, 9999)}", t.TenantId, t.BranchId, Km = mileage, Status = status });
        var scheduleId = await db.ExecuteScalarAsync<int>("""
            INSERT INTO VehicleMaintenanceSchedules (TenantId, VehicleId, ServiceTypeName, IntervalType, IntervalValue,
                LastServiceDate, LastServiceMileage, NextDueMileage, Priority, IsActive)
            OUTPUT INSERTED.Id VALUES (@TenantId, @VehicleId, N'Engine oil & filter', N'Mileage', 5000, DATEADD(MONTH, -5, SYSUTCDATETIME()), 11000, 16000, N'High', 1);
            """, new { t.TenantId, VehicleId = vehicleId });
        var workshopId = await InsertAsync(db, "Workshops", new { TenantId = t.TenantId, Name = "In-house bay 2", WorkshopType = "InHouse", IsActive = true });
        var technicianId = await InsertAsync(db, "Technicians", new { TenantId = t.TenantId, FullName = "Usman Ali", WorkshopId = workshopId, IsActive = true });
        var partId = await InsertAsync(db, "Parts", new { TenantId = t.TenantId, PartNumber = "90915-YZZE1", PartName = "Oil filter", UnitCost = 1100m, MinStockLevel = 4 });
        await db.ExecuteAsync("INSERT INTO PartInventory (TenantId, PartId, StockQuantity, Location) VALUES (@TenantId, @PartId, 18, N'Main store')",
            new { t.TenantId, PartId = partId });
        return new Shop(vehicleId, scheduleId, workshopId, technicianId, partId);
    }

    private static Stream Bytes(string text) => new MemoryStream(Encoding.UTF8.GetBytes(text));

    [TravelLiveSqlFact]
    public async Task A_work_order_goes_through_every_gate_and_closing_completes_the_loop()
    {
        var a = await CompanyAsync("mx-flow");
        var shop = await ShopAsync(a);
        using var s = fixture.Open(a);

        // A driver's request must be approved before it becomes a work order (audit #3).
        var requestId = await s.Ok(new CreateMaintenanceRequestCommand(new CreateMaintenanceRequestDto(
            shop.VehicleId, null, "Corrective", "High", "Brake", "Brake squeal on the Sialkot route", OdometerKm: 16_405)));
        var early = () => s.Send(new ConvertMaintenanceRequestCommand(requestId, new ConvertRequestToWorkOrderDto(null, null, null, null, null, null)));
        (await early.Should().ThrowAsync<ConflictException>()).Which.Message.Should().Contain("Approve the request");
        await s.Ok(new ApproveMaintenanceRequestCommand(requestId));

        // The due oil task becomes the work order; the request is linked to it (fixed in one visit).
        var woId = await s.Ok(new CreateWorkOrderForCommand("Schedule", shop.ScheduleId));
        (await s.Ok(new CreateWorkOrderForCommand("Schedule", shop.ScheduleId))).Should().Be(woId, "one open work order per task");
        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("""
                INSERT INTO WorkOrderLinks (TenantId, WorkOrderId, LinkType, RefId, Title) VALUES (@TenantId, @Wo, N'Request', @Req, N'MR · Brakes');
                UPDATE MaintenanceRequests SET Status = N'Converted', WorkOrderId = @Wo WHERE Id = @Req AND TenantId = @TenantId;
                """, new { a.TenantId, Wo = woId, Req = requestId });

        async Task<ApiResponse<WorkOrderBoardDto>> Advance() => await s.Send(new AdvanceWorkOrderCommand(woId));

        var blocked = await Advance();
        blocked.Success.Should().BeFalse();
        blocked.Code.Should().Be(LifecycleResponses.GateCode);
        blocked.Errors.Should().HaveCount(2);

        await s.Ok(new SaveWorkOrderPlanCommand(woId, new SaveWorkOrderPlanDto(EstimateLabour: 2_700, EstimateParts: 7_300)));
        (await s.Ok(new ApproveWorkOrderCommand(woId))).Stage.Should().Be(WorkOrderStages.Approved);

        (await Advance()).Errors.Should().BeEquivalentTo(["Choose a workshop.", "Book a time slot."]);
        var slot = DateTime.UtcNow.Date.AddDays(1).AddHours(4);
        await s.Ok(new SaveWorkOrderPlanCommand(woId, new SaveWorkOrderPlanDto(WorkshopId: shop.WorkshopId, SlotStart: slot, SlotEnd: slot.AddHours(2))));
        (await Advance()).Data!.Stage.Should().Be(WorkOrderStages.Scheduled);

        (await Advance()).Errors.Should().HaveCount(3);
        await s.Ok(new SaveWorkOrderPlanCommand(woId, new SaveWorkOrderPlanDto(TechnicianId: shop.TechnicianId, OdometerIn: 16_412)));
        await s.Ok(new UploadWorkOrderFileCommand(woId, "CheckIn", Bytes("photo"), "checkin.jpg", "image/jpeg", 5));
        (await Advance()).Data!.Stage.Should().Be(WorkOrderStages.InShop);
        await using (var db = fixture.OpenDb())
            (await db.ExecuteScalarAsync<int>("SELECT Status FROM Vehicles WHERE Id = @Id", new { Id = shop.VehicleId })).Should().Be(3, "blocked for assignments");

        await s.Ok(new AddWorkOrderLineCommand(woId, new AddWorkOrderLineDto("Part", null, 1, null, shop.PartId)));
        var board = await s.Ok(new AddWorkOrderLineCommand(woId, new AddWorkOrderLineDto("Labour", "Oil service", 1.5m, 1_800, null, "Usman")));
        board.Lines.Should().HaveCount(2);
        board.Lines.Single(l => l.Type == "Part").StockLeft.Should().Be(17);
        board.Total.Should().Be(1_100 + 2_700);
        board.CurrencyCode.Should().Be("PKR");

        (await Advance()).Errors.Should().ContainSingle().Which.Should().Be("Record the odometer out.");
        await s.Ok(new SaveWorkOrderPlanCommand(woId, new SaveWorkOrderPlanDto(OdometerOut: 16_420)));
        (await Advance()).Data!.Stage.Should().Be(WorkOrderStages.QaCheck);

        (await Advance()).Errors.Should().HaveCount(3);
        await s.Ok(new SaveWorkOrderPlanCommand(woId, new SaveWorkOrderPlanDto(RoadTestPassed: true, WorkChecked: true)));
        await s.Ok(new UploadWorkOrderFileCommand(woId, "Invoice", Bytes("%PDF-1.4"), "invoice.pdf", "application/pdf", 8));
        var closed = (await Advance()).Data!;
        closed.Stage.Should().Be(WorkOrderStages.Closed);
        closed.Steps.Should().OnlyContain(x => x.State == "Done");
        closed.Activity.Should().Contain(x => x.Action == "Moved to Closed");

        await using var check = fixture.OpenDb();
        var task = await check.QuerySingleAsync<(decimal LastKm, decimal NextKm)>(
            "SELECT LastServiceMileage, NextDueMileage FROM VehicleMaintenanceSchedules WHERE Id = @Id", new { Id = shop.ScheduleId });
        task.Should().Be((16_420m, 21_420m), "the task restarts from odometer out");
        var vehicle = await check.QuerySingleAsync<(int Status, decimal Km)>("SELECT Status, CurrentMileage FROM Vehicles WHERE Id = @Id", new { Id = shop.VehicleId });
        vehicle.Should().Be((1, 16_420m), "free again, odometer caught up");
        (await check.ExecuteScalarAsync<string>("SELECT Status FROM MaintenanceRequests WHERE Id = @Id", new { Id = requestId })).Should().Be("Completed");
        (await check.ExecuteScalarAsync<int>("SELECT SUM(StockQuantity) FROM PartInventory WHERE PartId = @Id", new { Id = shop.PartId })).Should().Be(17);
        var costs = await check.QuerySingleAsync<(decimal Labour, decimal Parts, string Currency)>(
            "SELECT LaborCost, PartsCost, CurrencyCode FROM WorkOrders WHERE Id = @Id", new { Id = woId });
        costs.Should().Be((2_700m, 1_100m, "PKR"));

        // A closed work order is final.
        (await s.Send(new AddWorkOrderLineCommand(woId, new AddWorkOrderLineDto("Labour", "More", 1, 10, null)))).Success.Should().BeFalse();
        (await s.Send(new MoveWorkOrderBackCommand(woId, null))).Success.Should().BeFalse();
    }

    [TravelLiveSqlFact]
    public async Task Above_the_approval_limit_a_different_person_gives_the_second_approval()
    {
        var a = await CompanyAsync("mx-approve");
        var shop = await ShopAsync(a);
        int secondUser;
        await using (var db = fixture.OpenDb())
            secondUser = await db.ExecuteScalarAsync<int>("""
                INSERT INTO Users (TenantId, FullName, Email, PasswordHash, Phone, Role, IsActive, BranchId)
                OUTPUT INSERTED.Id VALUES (@TenantId, N'Finance lead', @Email, N'x', N'0300', 1, 1, @BranchId);
                """, new { a.TenantId, Email = $"fin-{Guid.NewGuid():N}@e2e.local", a.BranchId });

        using var s = fixture.Open(a);
        await s.Ok(new SaveMaintenanceSettingsCommand(new SaveMaintenanceSettingsDto(25_000, null, false)));
        var woId = await s.Ok(new CreateWorkOrderForCommand("Schedule", shop.ScheduleId));
        await s.Ok(new SaveWorkOrderPlanCommand(woId, new SaveWorkOrderPlanDto(EstimateParts: 30_000)));

        var first = await s.Send(new ApproveWorkOrderCommand(woId));
        first.Success.Should().BeFalse();
        first.Message.Should().Contain("second approver");
        (await s.Send(new ApproveWorkOrderCommand(woId))).Message.Should().Contain("different person");

        using var other = fixture.Open(a.TenantId, secondUser);
        (await other.Ok(new ApproveWorkOrderCommand(woId))).Stage.Should().Be(WorkOrderStages.Approved);
        var board = await other.Ok(new GetWorkOrderBoardQuery(woId));
        board.ApprovedByName.Should().Contain("admin");
        board.SecondApprovedByName.Should().Be("Finance lead");
    }

    [TravelLiveSqlFact]
    public async Task Trips_in_the_slot_block_scheduling_until_confirmed()
    {
        var a = await CompanyAsync("mx-trips");
        var shop = await ShopAsync(a);
        var slot = DateTime.UtcNow.Date.AddDays(2).AddHours(4);
        await using (var db = fixture.OpenDb())
        {
            var customerId = await InsertAsync(db, "Customers", new { TenantId = a.TenantId, IsDeleted = false });
            await InsertAsync(db, "Trips", new
            {
                TenantId = a.TenantId, TripNumber = "TR-1", CustomerId = customerId, TripName = "Lahore → Sialkot", TripDate = slot.Date,
                PlannedStart = slot.AddMinutes(30), PlannedEnd = slot.AddHours(5), VehicleId = shop.VehicleId, Status = 4, IsDeleted = false
            });
        }

        using var s = fixture.Open(a);
        var woId = await s.Ok(new CreateWorkOrderForCommand("Schedule", shop.ScheduleId));
        await s.Ok(new SaveWorkOrderPlanCommand(woId, new SaveWorkOrderPlanDto(EstimateLabour: 1_000)));
        await s.Ok(new ApproveWorkOrderCommand(woId));
        var board = await s.Ok(new SaveWorkOrderPlanCommand(woId, new SaveWorkOrderPlanDto(WorkshopId: shop.WorkshopId, SlotStart: slot, SlotEnd: slot.AddHours(2))));
        board.TripsInSlot.Should().ContainSingle().Which.TripName.Should().Be("Lahore → Sialkot");
        board.MissingForNext.Should().ContainSingle().Which.Should().StartWith("1 trip uses this vehicle");

        await s.Ok(new SaveWorkOrderPlanCommand(woId, new SaveWorkOrderPlanDto(TripsAcknowledged: true)));
        (await s.Ok(new AdvanceWorkOrderCommand(woId))).Stage.Should().Be(WorkOrderStages.Scheduled);
    }

    [TravelLiveSqlFact]
    public async Task The_old_status_endpoint_moves_one_gated_stage_at_a_time()
    {
        var a = await CompanyAsync("mx-legacy");
        var shop = await ShopAsync(a);
        using var s = fixture.Open(a);
        var woId = await s.Ok(new CreateWorkOrderForCommand("Schedule", shop.ScheduleId));

        // The audit: PUT {status:"InProgress"} then {status:"Completed"} closed a work order with no data.
        var jump = await s.Send(new UpdateWorkOrderStatusCommand(woId, new UpdateWorkOrderStatusDto("InProgress", null)));
        jump.Success.Should().BeFalse();
        jump.Message.Should().Contain("one stage at a time");
        var gated = await s.Send(new UpdateWorkOrderStatusCommand(woId, new UpdateWorkOrderStatusDto("Approved", null)));
        gated.Success.Should().BeFalse();
        gated.Errors.Should().Contain("Add an estimate (labour or parts).");
        (await s.Ok(new UpdateWorkOrderStatusCommand(woId, new UpdateWorkOrderStatusDto("Cancelled", "Duplicate")))).Should().BeTrue();
        (await s.Ok(new GetWorkOrderBoardQuery(woId))).CancelReason.Should().Be("Duplicate");
    }

    [TravelLiveSqlFact]
    public async Task A_program_creates_the_vehicle_tasks_and_auto_draft_makes_one_work_order_per_due_task()
    {
        var a = await CompanyAsync("mx-program");
        var shop = await ShopAsync(a, mileage: 9_800);
        using var s = fixture.Open(a);

        var programId = await s.Ok(new CreateServiceProgramCommand(new SaveServiceProgramDto("Sedan city duty", "OEM Toyota/Honda",
        [
            new SaveServiceProgramTaskDto(null, "Engine oil & filter", 5_000, 6, 250, 500, 14, "Oil 4 L, filter", null),
            new SaveServiceProgramTaskDto(null, "Tyre rotation", 10_000, null, null, 800, null, null, null)
        ])));
        (await s.Ok(new AttachProgramVehiclesCommand(programId, [shop.VehicleId, 999_999]))).Should().Be(1, "only this company's vehicles");

        var detail = await s.Ok(new GetServiceProgramQuery(programId));
        detail.Tasks.Should().HaveCount(2);
        var row = detail.Vehicles.Should().ContainSingle().Subject;
        row.Status.Should().Be(ServiceTaskRules.Upcoming, "the oil task starts from the old row (11,000 km, 5 months ago), tyres from today");
        row.NextTask.Should().NotBeNull();

        await using (var db = fixture.OpenDb())
            await db.ExecuteAsync("UPDATE Vehicles SET CurrentMileage = 21000 WHERE Id = @Id", new { Id = shop.VehicleId });

        var service = s.Get<IMaintenanceServiceRepository>();
        var drafted = await service.AutoDraftDueWorkOrdersAsync(a.TenantId, DateTime.UtcNow);
        drafted.Should().BeGreaterThan(0);
        (await service.AutoDraftDueWorkOrdersAsync(a.TenantId, DateTime.UtcNow)).Should().Be(0, "never twice for the same task");

        (await s.Ok(new DetachProgramVehicleCommand(programId, shop.VehicleId))).Should().BeTrue();
        await using var check = fixture.OpenDb();
        (await check.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM VehicleMaintenanceSchedules WHERE VehicleId = @Id AND ProgramTaskId IS NOT NULL AND IsActive = 1
            """, new { Id = shop.VehicleId })).Should().Be(0);
    }

    [TravelLiveSqlFact]
    public async Task Counts_leave_out_draft_vehicles_and_the_dashboard_and_command_center_agree_on_overdue()
    {
        var a = await CompanyAsync("mx-counts");
        await ShopAsync(a);                       // oil overdue: 16,410 km vs due 16,000
        await ShopAsync(a, mileage: 100, status: 5); // a draft vehicle with an overdue-looking task
        using var s = fixture.Open(a);

        var dash = await s.Ok(new GetMaintenanceDashboardQuery());
        dash.Kpis.TotalVehicles.Should().Be(1);
        dash.Kpis.OverdueServices.Should().Be(1);

        var center = await s.Ok(new GetMaintenanceCommandCenterQuery());
        center.Kpis.TotalVehicles.Should().Be(1);
        center.Kpis.PmOverdue.Should().Be(1);
        center.Attention.Should().ContainSingle(x => x.Source == AttentionSources.PmDue).Which.Title.Should().Contain("overdue");
        center.CurrencyCode.Should().Be("PKR");
    }

    [TravelLiveSqlFact]
    public async Task The_migration_runs_again_and_maps_old_statuses()
    {
        var a = await CompanyAsync("mx-migrate");
        var shop = await ShopAsync(a);
        int inProgress, completed;
        await using (var db = fixture.OpenDb())
        {
            inProgress = await db.ExecuteScalarAsync<int>("""
                INSERT INTO WorkOrders (TenantId, WorkOrderNumber, VehicleId, Status, CreatedAt) OUTPUT INSERTED.Id
                VALUES (@TenantId, N'WO-OLD1', @VehicleId, N'WaitingParts', SYSUTCDATETIME())
                """, new { a.TenantId, shop.VehicleId });
            completed = await db.ExecuteScalarAsync<int>("""
                INSERT INTO WorkOrders (TenantId, WorkOrderNumber, VehicleId, Status, CompletedAt, CreatedAt) OUTPUT INSERTED.Id
                VALUES (@TenantId, N'WO-OLD2', @VehicleId, N'Completed', SYSUTCDATETIME(), SYSUTCDATETIME())
                """, new { a.TenantId, shop.VehicleId });
        }

        await MaintenanceLifecycleMigration.ApplyAsync(fixture.Factory, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        await MaintenanceLifecycleMigration.ApplyAsync(fixture.Factory, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

        await using var check = fixture.OpenDb();
        (await check.QuerySingleAsync<(string Status, bool Waiting, string Currency)>(
            "SELECT Status, WaitingParts, CurrencyCode FROM WorkOrders WHERE Id = @Id", new { Id = inProgress }))
            .Should().Be(("InShop", true, "PKR"));
        (await check.QuerySingleAsync<(string Status, bool HasClosedAt)>(
            "SELECT Status, CAST(CASE WHEN ClosedAt IS NULL THEN 0 ELSE 1 END AS BIT) FROM WorkOrders WHERE Id = @Id", new { Id = completed }))
            .Should().Be(("Closed", true));
    }

    [TravelLiveSqlFact]
    public async Task No_new_repository_method_reads_or_changes_another_companys_data()
    {
        var a = await CompanyAsync("mx-iso-a");
        var b = await CompanyAsync("mx-iso-b");
        var shop = await ShopAsync(a);
        int woId, programId, lineId, inspectionId;
        using (var s = fixture.Open(a))
        {
            woId = await s.Ok(new CreateWorkOrderForCommand("Schedule", shop.ScheduleId));
            var board = await s.Ok(new AddWorkOrderLineCommand(woId, new AddWorkOrderLineDto("Labour", "Check", 1, 500, null)));
            lineId = board.Lines.Single().Id;
            programId = await s.Ok(new CreateServiceProgramCommand(new SaveServiceProgramDto("A only",
                null, [new SaveServiceProgramTaskDto(null, "Oil", 5_000, null, null, null, null, null, null)])));
            await s.Ok(new AttachProgramVehiclesCommand(programId, [shop.VehicleId]));
            await s.Ok(new SaveMaintenanceSettingsCommand(new SaveMaintenanceSettingsDto(10_000, 250_000, true)));
        }
        await using (var db = fixture.OpenDb())
            inspectionId = await db.ExecuteScalarAsync<int>("""
                INSERT INTO Inspections (TenantId, VehicleId, Result, ResultsJson, InspectionDate) OUTPUT INSERTED.Id
                VALUES (@TenantId, @VehicleId, N'Fail', N'[{"key":"tyres","label":"Tyres & tread","status":"fail"}]', SYSUTCDATETIME())
                """, new { a.TenantId, shop.VehicleId });

        using var sb = fixture.Open(b);
        var life = sb.Get<IWorkOrderLifecycleRepository>();
        var svc = sb.Get<IMaintenanceServiceRepository>();
        var t = b.TenantId;

        (await life.GetBoardAsync(t, woId)).Should().BeNull();
        (await life.AdvanceAsync(t, woId, b.UserId)).Found.Should().BeFalse();
        (await life.MoveBackAsync(t, woId, null, b.UserId)).Found.Should().BeFalse();
        (await life.CancelAsync(t, woId, "x", b.UserId)).Found.Should().BeFalse();
        (await life.ApproveAsync(t, woId, b.UserId)).Found.Should().BeFalse();
        (await life.SavePlanAsync(t, woId, new SaveWorkOrderPlanDto(Notes: "hijack"), b.UserId)).Found.Should().BeFalse();
        (await life.AddLineAsync(t, woId, new AddWorkOrderLineDto("Part", null, 1, null, shop.PartId), b.UserId)).Found.Should().BeFalse();
        (await life.RemoveLineAsync(t, woId, lineId, b.UserId)).Found.Should().BeFalse();
        (await life.AddFileAsync(t, woId, "Other", Bytes("x"), "x.pdf", "application/pdf", b.UserId)).Found.Should().BeFalse();

        (await svc.CreateWorkOrderForAsync(t, "Schedule", shop.ScheduleId, b.UserId)).Should().BeNull();
        (await svc.CreateWorkOrderForAsync(t, "Inspection", inspectionId, b.UserId)).Should().BeNull();
        (await svc.GetProgramAsync(t, programId, DateTime.UtcNow)).Should().BeNull();
        (await svc.ListProgramsAsync(t, DateTime.UtcNow)).Should().BeEmpty();
        (await svc.UpdateProgramAsync(t, programId, new SaveServiceProgramDto("x", null, []))).Should().BeFalse();
        (await svc.AttachVehiclesAsync(t, programId, [shop.VehicleId])).Should().BeNull();
        (await svc.DetachVehicleAsync(t, programId, shop.VehicleId)).Should().BeFalse();
        (await svc.DeleteProgramAsync(t, programId)).Should().BeFalse();
        (await svc.AutoDraftDueWorkOrdersAsync(t, DateTime.UtcNow)).Should().Be(0);
        var settings = await svc.GetSettingsAsync(t);
        settings.ApprovalLimit.Should().BeNull();
        settings.MonthlyBudget.Should().BeNull();
        (await svc.TenantsWithAutoDraftAsync()).Should().Contain(a.TenantId).And.NotContain(t);

        var center = await svc.GetCommandCenterAsync(t, DateTime.UtcNow);
        center.Kpis.TotalVehicles.Should().Be(0);
        center.Attention.Should().BeEmpty();
        center.Pipeline.Sum(p => p.Count).Should().Be(0);

        // Nothing of A's changed.
        using var sa = fixture.Open(a);
        var aBoard = await sa.Ok(new GetWorkOrderBoardQuery(woId));
        aBoard.Stage.Should().Be(WorkOrderStages.Requested);
        aBoard.Notes.Should().NotBe("hijack");
        aBoard.Lines.Should().ContainSingle();
        (await sa.Ok(new GetServiceProgramQuery(programId))).Vehicles.Should().ContainSingle();
        (await sa.Ok(new GetMaintenanceCommandCenterQuery())).Attention.Should().Contain(x => x.Source == AttentionSources.Inspection);
    }
}
