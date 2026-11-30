using System.Data;
using System.Text.Json;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// Command center, settings and service programs (maintenance design screens 1 and 5). Every statement filters on
/// <c>TenantId = @TenantId</c>, except <see cref="TenantsWithAutoDraftAsync"/>, which is platform scope for the worker.
/// </summary>
public sealed class MaintenanceServiceRepository(IDbConnectionFactory dbFactory) : IMaintenanceServiceRepository
{
    // ── Command center ────────────────────────────────────────────────────────────────────────────

    public async Task<MaintenanceCommandCenterDto> GetCommandCenterAsync(int tenantId, DateTime nowUtc, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        var p = new { TenantId = tenantId };
        var currency = await c.ExecuteScalarAsync<string?>(new CommandDefinition(MaintenanceLifecycleSql.CompanyCurrency, p, cancellationToken: ct)) ?? "";
        var zone = await CompanyZoneAsync(c, tenantId, ct);
        var monthStart = MonthStartUtc(nowUtc, zone);

        var vehicles = (await c.QueryAsync<VehicleRow>(new CommandDefinition($"""
            SELECT v.Id, v.RegistrationNumber, v.Name, v.Make, v.Model, v.Year, v.Status, v.CurrentMileage, v.CurrentEngineHours
            FROM Vehicles v WHERE v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle}
            """, p, cancellationToken: ct))).ToDictionary(v => v.Id);

        var tasks = (await LoadTasksAsync(c, tenantId, null, ct)).Where(t => vehicles.ContainsKey(t.VehicleId)).ToList();

        var openOrders = (await c.QueryAsync<OpenOrderRow>(new CommandDefinition($"""
            SELECT wo.Id, wo.WorkOrderNumber, wo.VehicleId, wo.Status, wo.WaitingParts, wo.ServiceTypeName,
                   w.Name AS WorkshopName, wo.SlotEnd,
                   COALESCE(wo.ScheduleId, (SELECT TOP 1 l.RefId FROM WorkOrderLinks l WHERE l.WorkOrderId = wo.Id AND l.TenantId = @TenantId AND l.LinkType = N'Schedule')) AS ScheduleId
            FROM WorkOrders wo
            LEFT JOIN Workshops w ON w.Id = wo.WorkshopId AND w.TenantId = @TenantId
            WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN ({WorkOrderStages.SqlOpen})
            """, p, cancellationToken: ct))).ToList();

        var windowStart = nowUtc.AddDays(-30);
        var spans = (await c.QueryAsync<(int VehicleId, DateTime From, DateTime? To)>(new CommandDefinition("""
            SELECT wo.VehicleId, wo.InShopAt,
                   COALESCE(wo.ClosedAt, CASE WHEN wo.Status = N'Cancelled' THEN wo.UpdatedAt END)
            FROM WorkOrders wo
            WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.InShopAt IS NOT NULL
              AND (wo.ClosedAt IS NULL OR wo.ClosedAt >= @From)
            """, new { TenantId = tenantId, From = windowStart }, cancellationToken: ct)))
            .Where(s => vehicles.ContainsKey(s.VehicleId)).ToList();

        var requests = (await c.QueryAsync<RequestRow>(new CommandDefinition("""
            SELECT r.Id, r.RequestNumber, r.VehicleId, r.Priority, r.IssueCategory, r.Description, r.Status,
                   r.DriverId, d.FullName AS DriverName, r.CreatedAt
            FROM MaintenanceRequests r
            LEFT JOIN Drivers d ON d.Id = r.DriverId AND d.TenantId = @TenantId
            WHERE r.TenantId = @TenantId AND r.IsDeleted = 0 AND r.WorkOrderId IS NULL
              AND r.Status IN (N'Open', N'PendingApproval', N'Approved')
            """, p, cancellationToken: ct))).Where(r => vehicles.ContainsKey(r.VehicleId)).ToList();

        var inspections = (await c.QueryAsync<InspectionRow>(new CommandDefinition("""
            SELECT i.Id, i.VehicleId, i.Result, i.ResultsJson, i.PhotosJson, i.Comments, i.InspectionDate, d.FullName AS DriverName
            FROM Inspections i
            LEFT JOIN Drivers d ON d.Id = i.DriverId AND d.TenantId = @TenantId
            WHERE i.TenantId = @TenantId AND i.IsDeleted = 0 AND i.DefectsResolvedAt IS NULL
              AND i.Result IN (N'Fail', N'Warning') AND i.InspectionDate >= DATEADD(DAY, -30, SYSUTCDATETIME())
              AND NOT EXISTS (
                  SELECT 1 FROM WorkOrderLinks l INNER JOIN WorkOrders wo ON wo.Id = l.WorkOrderId AND wo.TenantId = @TenantId
                  WHERE l.TenantId = @TenantId AND l.LinkType = N'Inspection' AND l.RefId = i.Id AND wo.Status <> N'Cancelled')
            """, p, cancellationToken: ct))).Where(i => vehicles.ContainsKey(i.VehicleId)).ToList();

        var money = await c.QuerySingleAsync<(decimal Month, int ClosedCount, decimal Spend90, decimal Km90)>(new CommandDefinition("""
            SELECT
                (SELECT ISNULL(SUM(wo.LaborCost + wo.PartsCost), 0) FROM WorkOrders wo
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status = N'Closed' AND wo.ClosedAt >= @MonthStart)
              + (SELECT ISNULL(SUM(ISNULL(m.Cost,0) + ISNULL(m.LaborCost,0) + ISNULL(m.PartsCost,0)), 0) FROM Maintenance m
                    INNER JOIN Vehicles v ON v.Id = m.VehicleId AND v.TenantId = @TenantId
                    WHERE m.IsDeleted = 0 AND m.MaintenanceDate >= @MonthStart),
                (SELECT COUNT(*) FROM WorkOrders wo
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status = N'Closed' AND wo.ClosedAt >= @MonthStart),
                (SELECT ISNULL(SUM(wo.LaborCost + wo.PartsCost), 0) FROM WorkOrders wo
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status = N'Closed' AND wo.ClosedAt >= DATEADD(DAY, -90, @Now))
              + (SELECT ISNULL(SUM(ISNULL(m.Cost,0) + ISNULL(m.LaborCost,0) + ISNULL(m.PartsCost,0)), 0) FROM Maintenance m
                    INNER JOIN Vehicles v ON v.Id = m.VehicleId AND v.TenantId = @TenantId
                    WHERE m.IsDeleted = 0 AND m.MaintenanceDate >= DATEADD(DAY, -90, @Now)),
                (SELECT ISNULL(SUM(g.DistanceKm), 0) FROM GpsVehicleDailyStats g
                    WHERE g.TenantId = @TenantId AND g.StatDate >= CAST(DATEADD(DAY, -90, @Now) AS DATE))
            """, new { TenantId = tenantId, MonthStart = monthStart, Now = nowUtc }, cancellationToken: ct));

        var spendBySystem = (await c.QueryAsync<SpendBySystemDto>(new CommandDefinition("""
            SELECT TOP 5 COALESCE(NULLIF(LTRIM(RTRIM(wo.ServiceTypeName)), N''), N'Other') AS Name,
                   SUM(wo.LaborCost + wo.PartsCost) AS Amount
            FROM WorkOrders wo
            WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status = N'Closed' AND wo.ClosedAt >= @MonthStart
            GROUP BY COALESCE(NULLIF(LTRIM(RTRIM(wo.ServiceTypeName)), N''), N'Other')
            HAVING SUM(wo.LaborCost + wo.PartsCost) > 0
            ORDER BY Amount DESC
            """, new { TenantId = tenantId, MonthStart = monthStart }, cancellationToken: ct))).ToList();

        var budget = await c.ExecuteScalarAsync<decimal?>(new CommandDefinition(
            "SELECT MonthlyBudget FROM MaintenanceSettings WHERE TenantId = @TenantId", p, cancellationToken: ct));

        // ── assemble ──
        var today = nowUtc.Date;
        var openByTask = OpenWorkOrderPerTask(openOrders, tasks);
        var taskStates = tasks.Select(t =>
        {
            var v = vehicles[t.VehicleId];
            var due = new ServiceDue(t.NextDueDate, t.NextDueMileage, t.NextDueEngineHours);
            var status = ServiceTaskRules.Status(due, v.CurrentMileage, v.CurrentEngineHours, today, t.Interval());
            return (Task: t, Vehicle: v, Due: due, Status: status);
        }).ToList();

        var attention = new List<AttentionItemDto>();
        foreach (var s in taskStates.Where(s => s.Status != ServiceTaskRules.Upcoming))
        {
            openByTask.TryGetValue(s.Task.Id, out var woId);
            attention.Add(new AttentionItemDto(
                $"pm:{s.Task.Id}", AttentionSources.PmDue, s.Vehicle.Id, Plate(s.Vehicle), Model(s.Vehicle),
                s.Status == ServiceTaskRules.Overdue ? $"{s.Task.ServiceTypeName} overdue" : $"{s.Task.ServiceTypeName} due soon",
                DueDetail(s.Due, s.Vehicle.CurrentMileage, today),
                CommandCenterRules.PmSeverity(s.Status),
                s.Task.NextDueDate is { } d && d < nowUtc ? d : s.Task.UpdatedAt ?? s.Task.CreatedAt,
                woId is > 0 ? AttentionActions.Open : AttentionActions.Schedule, s.Task.Id, woId is > 0 ? woId : null));
        }

        foreach (var r in requests)
        {
            var v = vehicles[r.VehicleId];
            var fromDriver = r.DriverId is not null;
            attention.Add(new AttentionItemDto(
                $"req:{r.Id}", fromDriver ? AttentionSources.DriverReport : AttentionSources.Request, v.Id, Plate(v), Model(v),
                $"{r.IssueCategory}", Detail(r.Description, fromDriver ? r.DriverName : null, r.RequestNumber),
                AttentionSeverity.FromPriority(r.Priority), r.CreatedAt,
                r.Status == "Approved" ? AttentionActions.CreateWorkOrder : AttentionActions.Review, r.Id, null));
        }

        foreach (var i in inspections)
        {
            var v = vehicles[i.VehicleId];
            var defects = FailedItems(i.ResultsJson);
            var photos = PhotoCount(i.PhotosJson);
            attention.Add(new AttentionItemDto(
                $"insp:{i.Id}", AttentionSources.Inspection, v.Id, Plate(v), Model(v),
                defects.Count > 0 ? string.Join(", ", defects.Take(2)) + (defects.Count > 2 ? $" +{defects.Count - 2}" : "") : "Inspection defect",
                string.Join(" · ", new[] { i.DriverName, "inspection", photos > 0 ? (photos == 1 ? "1 photo" : $"{photos} photos") : null, i.Comments }
                    .Where(x => !string.IsNullOrWhiteSpace(x))),
                i.Result == "Fail" ? AttentionSeverity.High : AttentionSeverity.Medium, i.InspectionDate,
                AttentionActions.CreateWorkOrder, i.Id, null));
        }

        var inWorkshop = openOrders.Where(o => WorkOrderStages.IsInWorkshop(o.Status) && vehicles.ContainsKey(o.VehicleId))
            .Select(o => new WorkshopNowDto(o.Id, o.WorkOrderNumber, o.VehicleId, Plate(vehicles[o.VehicleId]), Model(vehicles[o.VehicleId]),
                o.ServiceTypeName, o.WorkshopName, o.Status, o.WaitingParts, o.SlotEnd))
            .OrderBy(o => o.SlotEnd ?? DateTime.MaxValue).ToList();

        var dueSoon = taskStates
            .Where(s => s.Status != ServiceTaskRules.Upcoming || (s.Due.Date is { } d && d <= today.AddDays(7)))
            .OrderByDescending(s => ServiceTaskRules.Rank(s.Status)).ThenBy(s => s.Due.Date ?? DateTime.MaxValue)
            .Take(8)
            .Select(s =>
            {
                openByTask.TryGetValue(s.Task.Id, out var woId);
                return new DueTaskDto(s.Task.Id, s.Vehicle.Id, Plate(s.Vehicle), s.Task.ServiceTypeName, s.Status,
                    ServiceTaskRules.DueText(s.Due, s.Vehicle.CurrentMileage, today), s.Due.Date, s.Due.Km, woId is > 0 ? woId : null);
            }).ToList();

        var outOfService = vehicles.Values.Where(v => v.Status == 3).ToList();
        var overdue = taskStates.Count(s => s.Status == ServiceTaskRules.Overdue);
        var kpis = new CommandCenterKpisDto(
            vehicles.Count,
            CommandCenterRules.UptimePct(vehicles.Count, spans, windowStart, nowUtc),
            outOfService.Count,
            outOfService.Count switch { 0 => null, 1 => Plate(outOfService[0]), _ => $"{Plate(outOfService[0])} +{outOfService.Count - 1}" },
            CommandCenterRules.PmCompliancePct(taskStates.Count, overdue),
            overdue,
            taskStates.Count(s => s.Status == ServiceTaskRules.DueSoon),
            openOrders.Count,
            openOrders.Count(o => o.WaitingParts),
            money.Month,
            budget,
            CommandCenterRules.CostPerKm(money.Spend90, money.Km90));

        var pipeline = WorkOrderStages.Open
            .Select(s => new PipelineStageDto(s, WorkOrderStages.Label(s), openOrders.Count(o => o.Status == s)))
            .ToList();

        return new MaintenanceCommandCenterDto(currency, kpis, CommandCenterRules.Rank(attention), inWorkshop, dueSoon,
            spendBySystem, pipeline, money.ClosedCount, money.Month);
    }

    public async Task<int?> CreateWorkOrderForAsync(int tenantId, string linkType, int refId, int? actorUserId, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        DriverAssignmentOps.OpenConnection(c);
        using var tx = c.BeginTransaction();
        try
        {
            var (id, _) = await CreateWorkOrderForAsync(c, tx, tenantId, linkType, refId, actorUserId, ct);
            tx.Commit();
            return id;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    private static async Task<(int? Id, bool Created)> CreateWorkOrderForAsync(IDbConnection c, IDbTransaction tx, int tenantId, string linkType, int refId, int? actorUserId, CancellationToken ct)
    {
        var existing = await c.ExecuteScalarAsync<int?>(new CommandDefinition($"""
            SELECT TOP 1 wo.Id FROM WorkOrders wo WITH (UPDLOCK, HOLDLOCK)
            WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN ({WorkOrderStages.SqlOpen})
              AND (EXISTS (SELECT 1 FROM WorkOrderLinks l WHERE l.WorkOrderId = wo.Id AND l.TenantId = @TenantId AND l.LinkType = @LinkType AND l.RefId = @RefId)
                   OR (@LinkType = N'Schedule' AND wo.ScheduleId = @RefId))
            ORDER BY wo.Id
            """, new { TenantId = tenantId, LinkType = linkType, RefId = refId }, tx, cancellationToken: ct));
        if (existing is not null) return (existing, false);

        string title, serviceType, maintenanceType, priority;
        string? detail, notes;
        int vehicleId;
        int? scheduleId = null;

        if (linkType == "Schedule")
        {
            var s = await c.FirstOrNullAsync<(int VehicleId, string ServiceTypeName, string Priority)>(new CommandDefinition($"""
                SELECT s.VehicleId, s.ServiceTypeName, s.Priority FROM VehicleMaintenanceSchedules s
                INNER JOIN Vehicles v ON v.Id = s.VehicleId AND v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle}
                WHERE s.Id = @RefId AND s.TenantId = @TenantId AND s.IsDeleted = 0 AND s.IsActive = 1
                """, new { TenantId = tenantId, RefId = refId }, tx, cancellationToken: ct));
            if (s is null) return (null, false);
            vehicleId = s.Value.VehicleId;
            scheduleId = refId;
            title = s.Value.ServiceTypeName;
            serviceType = s.Value.ServiceTypeName;
            maintenanceType = "Preventive";
            priority = string.IsNullOrWhiteSpace(s.Value.Priority) ? "Medium" : s.Value.Priority;
            detail = "Preventive task due";
            notes = null;
        }
        else if (linkType == "Inspection")
        {
            var i = await c.FirstOrNullAsync<(int VehicleId, string Result, string? ResultsJson, string? Comments)>(new CommandDefinition($"""
                SELECT i.VehicleId, i.Result, i.ResultsJson, i.Comments FROM Inspections i
                INNER JOIN Vehicles v ON v.Id = i.VehicleId AND v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle}
                WHERE i.Id = @RefId AND i.TenantId = @TenantId AND i.IsDeleted = 0
                """, new { TenantId = tenantId, RefId = refId }, tx, cancellationToken: ct));
            if (i is null) return (null, false);
            vehicleId = i.Value.VehicleId;
            var defects = FailedItems(i.Value.ResultsJson);
            title = defects.Count > 0 ? string.Join(", ", defects) : "Inspection defects";
            serviceType = "Inspection defects";
            maintenanceType = "Corrective";
            priority = i.Value.Result == "Fail" ? "High" : "Medium";
            detail = i.Value.Comments;
            notes = title.Length > 0 ? $"From inspection: {title}" : null;
        }
        else return (null, false);

        var currency = await c.ExecuteScalarAsync<string?>(new CommandDefinition(MaintenanceLifecycleSql.CompanyCurrency, new { TenantId = tenantId }, tx, cancellationToken: ct));
        var id = await c.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO WorkOrders (TenantId, WorkOrderNumber, VehicleId, ScheduleId, ServiceTypeName, MaintenanceType, Priority, Notes, Status, CurrencyCode, CreatedBy, CreatedAt)
            VALUES (@TenantId, N'WO-PENDING', @VehicleId, @ScheduleId, @ServiceType, @MaintenanceType, @Priority, @Notes, N'Requested', @Currency, @CreatedBy, SYSUTCDATETIME());
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new { TenantId = tenantId, VehicleId = vehicleId, ScheduleId = scheduleId, ServiceType = Cut(serviceType, 150), MaintenanceType = maintenanceType,
                Priority = priority, Notes = Cut(notes, 2000), Currency = currency, CreatedBy = actorUserId?.ToString() ?? "system" }, tx, cancellationToken: ct));
        await c.ExecuteAsync(new CommandDefinition("UPDATE WorkOrders SET WorkOrderNumber = @No WHERE Id = @Id AND TenantId = @TenantId",
            new { No = $"WO-{id:D5}", Id = id, TenantId = tenantId }, tx, cancellationToken: ct));
        await c.ExecuteAsync(new CommandDefinition("""
            INSERT INTO WorkOrderLinks (TenantId, WorkOrderId, LinkType, RefId, Title, Detail) VALUES (@TenantId, @Id, @LinkType, @RefId, @Title, @Detail)
            """, new { TenantId = tenantId, Id = id, LinkType = linkType, RefId = refId, Title = Cut(title, 300), Detail = Cut(detail, 500) }, tx, cancellationToken: ct));
        var actor = actorUserId is null ? "System" : await c.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT FullName FROM Users WHERE Id = @UserId AND TenantId = @TenantId", new { UserId = actorUserId, TenantId = tenantId }, tx, cancellationToken: ct)) ?? $"User {actorUserId}";
        await c.ExecuteAsync(new CommandDefinition("""
            INSERT INTO WorkOrderActivity (TenantId, WorkOrderId, ActorUserId, ActorName, Action, Detail) VALUES (@TenantId, @Id, @UserId, @Actor, @Action, @Detail)
            """, new { TenantId = tenantId, Id = id, UserId = actorUserId, Actor = Cut(actor, 150), Action = linkType == "Schedule" ? "Created for a due task" : "Created from an inspection", Detail = Cut(title, 1000) },
            tx, cancellationToken: ct));
        return (id, true);
    }

    // ── Settings ──────────────────────────────────────────────────────────────────────────────────

    public async Task<MaintenanceSettingsDto> GetSettingsAsync(int tenantId, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        var currency = await c.ExecuteScalarAsync<string?>(new CommandDefinition(MaintenanceLifecycleSql.CompanyCurrency, new { TenantId = tenantId }, cancellationToken: ct)) ?? "";
        var s = await c.FirstOrNullAsync<(decimal? ApprovalLimit, decimal? MonthlyBudget, bool AutoDraftWorkOrders)>(new CommandDefinition(
            "SELECT ApprovalLimit, MonthlyBudget, AutoDraftWorkOrders FROM MaintenanceSettings WHERE TenantId = @TenantId",
            new { TenantId = tenantId }, cancellationToken: ct));
        return new MaintenanceSettingsDto(currency, s?.ApprovalLimit, s?.MonthlyBudget, s?.AutoDraftWorkOrders ?? false);
    }

    public async Task SaveSettingsAsync(int tenantId, SaveMaintenanceSettingsDto settings, int? actorUserId, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        await c.ExecuteAsync(new CommandDefinition("""
            MERGE MaintenanceSettings WITH (HOLDLOCK) AS t
            USING (SELECT @TenantId AS TenantId) AS s ON t.TenantId = s.TenantId
            WHEN MATCHED THEN UPDATE SET ApprovalLimit = @ApprovalLimit, MonthlyBudget = @MonthlyBudget,
                AutoDraftWorkOrders = @AutoDraft, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UpdatedBy
            WHEN NOT MATCHED THEN INSERT (TenantId, ApprovalLimit, MonthlyBudget, AutoDraftWorkOrders, UpdatedAt, UpdatedBy)
                VALUES (@TenantId, @ApprovalLimit, @MonthlyBudget, @AutoDraft, SYSUTCDATETIME(), @UpdatedBy);
            """, new
        {
            TenantId = tenantId,
            ApprovalLimit = settings.ApprovalLimit is > 0 ? settings.ApprovalLimit : null,
            MonthlyBudget = settings.MonthlyBudget is > 0 ? settings.MonthlyBudget : null,
            AutoDraft = settings.AutoDraftWorkOrders,
            UpdatedBy = actorUserId?.ToString() ?? "system"
        }, cancellationToken: ct));
    }

    // ── Service programs ──────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ServiceProgramSummaryDto>> ListProgramsAsync(int tenantId, DateTime nowUtc, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        var programs = (await c.QueryAsync<(int Id, string Name, string? Description, int TaskCount, int VehicleCount)>(new CommandDefinition("""
            SELECT p.Id, p.Name, p.Description,
                   (SELECT COUNT(*) FROM ServiceProgramTasks t WHERE t.ProgramId = p.Id AND t.TenantId = @TenantId AND t.IsDeleted = 0),
                   (SELECT COUNT(*) FROM ServiceProgramVehicles pv
                        INNER JOIN Vehicles v ON v.Id = pv.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                        WHERE pv.ProgramId = p.Id AND pv.TenantId = @TenantId)
            FROM ServicePrograms p
            WHERE p.TenantId = @TenantId AND p.IsDeleted = 0
            ORDER BY p.Name
            """, new { TenantId = tenantId }, cancellationToken: ct))).ToList();

        var states = await ProgramTaskStatesAsync(c, tenantId, null, nowUtc, ct);
        return programs.Select(p =>
        {
            var mine = states.Where(s => s.ProgramId == p.Id).ToList();
            return new ServiceProgramSummaryDto(p.Id, p.Name, p.Description, p.TaskCount, p.VehicleCount,
                CommandCenterRules.PmCompliancePct(mine.Count, mine.Count(s => s.Status == ServiceTaskRules.Overdue)),
                mine.Count(s => s.Status == ServiceTaskRules.DueSoon), mine.Count(s => s.Status == ServiceTaskRules.Overdue));
        }).ToList();
    }

    public async Task<ServiceProgramDetailDto?> GetProgramAsync(int tenantId, int programId, DateTime nowUtc, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        var program = await c.FirstOrNullAsync<(int Id, string Name, string? Description)>(new CommandDefinition(
            "SELECT Id, Name, Description FROM ServicePrograms WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { Id = programId, TenantId = tenantId }, cancellationToken: ct));
        if (program is null) return null;

        var tasks = (await c.QueryAsync<ServiceProgramTaskDto>(new CommandDefinition("""
            SELECT Id, Name, EveryKm, EveryMonths, EveryEngineHours, DueSoonKm, DueSoonDays, PartsKit, Note
            FROM ServiceProgramTasks WHERE ProgramId = @Id AND TenantId = @TenantId AND IsDeleted = 0
            ORDER BY SortOrder, Id
            """, new { Id = programId, TenantId = tenantId }, cancellationToken: ct))).ToList();

        var vehicles = (await c.QueryAsync<VehicleRow>(new CommandDefinition("""
            SELECT v.Id, v.RegistrationNumber, v.Name, v.Make, v.Model, v.Year, v.Status, v.CurrentMileage, v.CurrentEngineHours
            FROM ServiceProgramVehicles pv
            INNER JOIN Vehicles v ON v.Id = pv.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE pv.ProgramId = @Id AND pv.TenantId = @TenantId
            """, new { Id = programId, TenantId = tenantId }, cancellationToken: ct))).ToList();

        var states = await ProgramTaskStatesAsync(c, tenantId, programId, nowUtc, ct);
        var openOrders = (await c.QueryAsync<OpenOrderRow>(new CommandDefinition($"""
            SELECT wo.Id, wo.WorkOrderNumber, wo.VehicleId, wo.Status, wo.WaitingParts, wo.ServiceTypeName, NULL AS WorkshopName, wo.SlotEnd, COALESCE(wo.ScheduleId, (SELECT TOP 1 l.RefId FROM WorkOrderLinks l WHERE l.WorkOrderId = wo.Id AND l.TenantId = @TenantId AND l.LinkType = N'Schedule')) AS ScheduleId
            FROM WorkOrders wo WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN ({WorkOrderStages.SqlOpen})
            """, new { TenantId = tenantId }, cancellationToken: ct))).ToList();
        var openByTask = OpenWorkOrderPerTask(openOrders, states.Select(s => s.Task).ToList());

        var today = nowUtc.Date;
        var rows = vehicles.Select(v =>
        {
            var mine = states.Where(s => s.Task.VehicleId == v.Id)
                .OrderByDescending(s => ServiceTaskRules.Rank(s.Status)).ThenByDescending(s => s.ProgressPct).ToList();
            var top = mine.FirstOrDefault();
            if (top is null)
                return new ServiceProgramVehicleDto(v.Id, Plate(v), Model(v), null, ServiceTaskRules.Upcoming, "—", 0, null, null);
            openByTask.TryGetValue(top.Task.Id, out var woId);
            return new ServiceProgramVehicleDto(v.Id, Plate(v), Model(v), top.Task.ServiceTypeName, top.Status,
                ServiceTaskRules.DueText(top.Due, v.CurrentMileage, today), top.ProgressPct, top.Task.Id, woId is > 0 ? woId : null);
        }).OrderByDescending(r => ServiceTaskRules.Rank(r.Status)).ThenByDescending(r => r.ProgressPct).ToList();

        return new ServiceProgramDetailDto(program.Value.Id, program.Value.Name, program.Value.Description,
            CommandCenterRules.PmCompliancePct(states.Count, states.Count(s => s.Status == ServiceTaskRules.Overdue)), tasks, rows);
    }

    public async Task<int> CreateProgramAsync(int tenantId, SaveServiceProgramDto program, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        DriverAssignmentOps.OpenConnection(c);
        using var tx = c.BeginTransaction();
        try
        {
            var id = await c.ExecuteScalarAsync<int>(new CommandDefinition("""
                INSERT INTO ServicePrograms (TenantId, Name, Description) VALUES (@TenantId, @Name, @Description);
                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """, new { TenantId = tenantId, Name = program.Name.Trim(), Description = Cut(program.Description, 500) }, tx, cancellationToken: ct));
            await SaveTasksAsync(c, tx, tenantId, id, program.Tasks, ct);
            tx.Commit();
            return id;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public async Task<bool> UpdateProgramAsync(int tenantId, int programId, SaveServiceProgramDto program, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        DriverAssignmentOps.OpenConnection(c);
        using var tx = c.BeginTransaction();
        try
        {
            var updated = await c.ExecuteAsync(new CommandDefinition("""
                UPDATE ServicePrograms SET Name = @Name, Description = @Description, UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                """, new { Id = programId, TenantId = tenantId, Name = program.Name.Trim(), Description = Cut(program.Description, 500) }, tx, cancellationToken: ct));
            if (updated == 0) { tx.Rollback(); return false; }
            await SaveTasksAsync(c, tx, tenantId, programId, program.Tasks, ct);

            var vehicleIds = (await c.QueryAsync<int>(new CommandDefinition(
                "SELECT VehicleId FROM ServiceProgramVehicles WHERE ProgramId = @Id AND TenantId = @TenantId",
                new { Id = programId, TenantId = tenantId }, tx, cancellationToken: ct))).ToList();
            foreach (var vehicleId in vehicleIds)
                await SyncVehicleSchedulesAsync(c, tx, tenantId, programId, vehicleId, ct);

            tx.Commit();
            return true;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public async Task<bool> DeleteProgramAsync(int tenantId, int programId, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        DriverAssignmentOps.OpenConnection(c);
        using var tx = c.BeginTransaction();
        try
        {
            var deleted = await c.ExecuteAsync(new CommandDefinition(
                "UPDATE ServicePrograms SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = programId, TenantId = tenantId }, tx, cancellationToken: ct));
            if (deleted == 0) { tx.Rollback(); return false; }
            await DeactivateProgramSchedulesAsync(c, tx, tenantId, programId, null, ct);
            await c.ExecuteAsync(new CommandDefinition(
                "DELETE FROM ServiceProgramVehicles WHERE ProgramId = @Id AND TenantId = @TenantId",
                new { Id = programId, TenantId = tenantId }, tx, cancellationToken: ct));
            tx.Commit();
            return true;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public async Task<int?> AttachVehiclesAsync(int tenantId, int programId, IReadOnlyList<int> vehicleIds, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        DriverAssignmentOps.OpenConnection(c);
        using var tx = c.BeginTransaction();
        try
        {
            var exists = await c.ExecuteScalarAsync<int?>(new CommandDefinition(
                "SELECT 1 FROM ServicePrograms WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = programId, TenantId = tenantId }, tx, cancellationToken: ct));
            if (exists is null) { tx.Rollback(); return null; }

            var valid = (await c.QueryAsync<int>(new CommandDefinition($"""
                SELECT v.Id FROM Vehicles v WHERE v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle} AND v.Id IN @Ids
                """, new { TenantId = tenantId, Ids = vehicleIds.Distinct().ToArray() }, tx, cancellationToken: ct))).ToList();

            foreach (var vehicleId in valid)
            {
                var previous = await c.ExecuteScalarAsync<int?>(new CommandDefinition(
                    "SELECT ProgramId FROM ServiceProgramVehicles WHERE VehicleId = @VehicleId AND TenantId = @TenantId",
                    new { VehicleId = vehicleId, TenantId = tenantId }, tx, cancellationToken: ct));
                if (previous == programId) { await SyncVehicleSchedulesAsync(c, tx, tenantId, programId, vehicleId, ct); continue; }
                if (previous is int old)
                {
                    await DeactivateProgramSchedulesAsync(c, tx, tenantId, old, vehicleId, ct);
                    await c.ExecuteAsync(new CommandDefinition(
                        "DELETE FROM ServiceProgramVehicles WHERE VehicleId = @VehicleId AND TenantId = @TenantId",
                        new { VehicleId = vehicleId, TenantId = tenantId }, tx, cancellationToken: ct));
                }
                await c.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO ServiceProgramVehicles (TenantId, ProgramId, VehicleId) VALUES (@TenantId, @ProgramId, @VehicleId)",
                    new { TenantId = tenantId, ProgramId = programId, VehicleId = vehicleId }, tx, cancellationToken: ct));
                await SyncVehicleSchedulesAsync(c, tx, tenantId, programId, vehicleId, ct);
            }

            tx.Commit();
            return valid.Count;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public async Task<bool> DetachVehicleAsync(int tenantId, int programId, int vehicleId, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        DriverAssignmentOps.OpenConnection(c);
        using var tx = c.BeginTransaction();
        try
        {
            var removed = await c.ExecuteAsync(new CommandDefinition(
                "DELETE FROM ServiceProgramVehicles WHERE ProgramId = @ProgramId AND VehicleId = @VehicleId AND TenantId = @TenantId",
                new { ProgramId = programId, VehicleId = vehicleId, TenantId = tenantId }, tx, cancellationToken: ct));
            if (removed == 0) { tx.Rollback(); return false; }
            await DeactivateProgramSchedulesAsync(c, tx, tenantId, programId, vehicleId, ct);
            tx.Commit();
            return true;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    // ── Auto-draft (worker) ───────────────────────────────────────────────────────────────────────

    /// <summary>Platform scope: reads only which companies opted in; no tenant data is returned.</summary>
    public async Task<IReadOnlyList<int>> TenantsWithAutoDraftAsync(CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        return (await c.QueryAsync<int>(new CommandDefinition(
            "SELECT TenantId FROM MaintenanceSettings WHERE AutoDraftWorkOrders = 1", cancellationToken: ct))).ToList();
    }

    public async Task<int> AutoDraftDueWorkOrdersAsync(int tenantId, DateTime nowUtc, CancellationToken ct = default)
    {
        IReadOnlyList<int> due;
        using (var c = dbFactory.CreateConnection())
        {
            var states = await ProgramTaskStatesAsync(c, tenantId, null, nowUtc, ct);
            due = states.Where(s => s.Status != ServiceTaskRules.Upcoming).Select(s => s.Task.Id).ToList();
        }

        var created = 0;
        foreach (var scheduleId in due)
        {
            using var c = dbFactory.CreateConnection();
            DriverAssignmentOps.OpenConnection(c);
            using var tx = c.BeginTransaction();
            try
            {
                var (_, made) = await CreateWorkOrderForAsync(c, tx, tenantId, "Schedule", scheduleId, null, ct);
                tx.Commit();
                if (made) created++;
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }
        return created;
    }

    // ── Program internals ─────────────────────────────────────────────────────────────────────────

    private static async Task SaveTasksAsync(IDbConnection c, IDbTransaction tx, int tenantId, int programId, IReadOnlyList<SaveServiceProgramTaskDto> tasks, CancellationToken ct)
    {
        var keep = new List<int>();
        var order = 0;
        foreach (var t in tasks)
        {
            var args = new
            {
                TenantId = tenantId, ProgramId = programId, t.Id, Name = t.Name.Trim(),
                EveryKm = t.EveryKm is > 0 ? t.EveryKm : null, EveryMonths = t.EveryMonths is > 0 ? t.EveryMonths : null,
                EveryEngineHours = t.EveryEngineHours is > 0 ? t.EveryEngineHours : null,
                DueSoonKm = t.DueSoonKm is > 0 ? t.DueSoonKm : null, DueSoonDays = t.DueSoonDays is > 0 ? t.DueSoonDays : null,
                PartsKit = Cut(t.PartsKit, 300), Note = Cut(t.Note, 300), Sort = order++
            };
            int? id = null;
            if (t.Id is > 0)
            {
                var n = await c.ExecuteAsync(new CommandDefinition("""
                    UPDATE ServiceProgramTasks SET Name = @Name, EveryKm = @EveryKm, EveryMonths = @EveryMonths, EveryEngineHours = @EveryEngineHours,
                        DueSoonKm = @DueSoonKm, DueSoonDays = @DueSoonDays, PartsKit = @PartsKit, Note = @Note, SortOrder = @Sort
                    WHERE Id = @Id AND ProgramId = @ProgramId AND TenantId = @TenantId AND IsDeleted = 0
                    """, args, tx, cancellationToken: ct));
                if (n > 0) id = t.Id;
            }
            id ??= await c.ExecuteScalarAsync<int>(new CommandDefinition("""
                INSERT INTO ServiceProgramTasks (TenantId, ProgramId, Name, EveryKm, EveryMonths, EveryEngineHours, DueSoonKm, DueSoonDays, PartsKit, Note, SortOrder)
                VALUES (@TenantId, @ProgramId, @Name, @EveryKm, @EveryMonths, @EveryEngineHours, @DueSoonKm, @DueSoonDays, @PartsKit, @Note, @Sort);
                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """, args, tx, cancellationToken: ct));
            keep.Add(id.Value);
        }

        var removed = (await c.QueryAsync<int>(new CommandDefinition("""
            SELECT Id FROM ServiceProgramTasks WHERE ProgramId = @ProgramId AND TenantId = @TenantId AND IsDeleted = 0 AND Id NOT IN @Keep
            """, new { ProgramId = programId, TenantId = tenantId, Keep = keep.DefaultIfEmpty(0).ToArray() }, tx, cancellationToken: ct))).ToList();
        if (removed.Count > 0)
        {
            await c.ExecuteAsync(new CommandDefinition(
                "UPDATE ServiceProgramTasks SET IsDeleted = 1 WHERE Id IN @Ids AND TenantId = @TenantId",
                new { Ids = removed, TenantId = tenantId }, tx, cancellationToken: ct));
            await c.ExecuteAsync(new CommandDefinition(
                "UPDATE VehicleMaintenanceSchedules SET IsActive = 0, UpdatedAt = SYSUTCDATETIME() WHERE ProgramTaskId IN @Ids AND TenantId = @TenantId",
                new { Ids = removed, TenantId = tenantId }, tx, cancellationToken: ct));
        }
    }

    /// <summary>
    /// One active schedule row per program task for the vehicle. A new row starts from the vehicle's last service of
    /// the same name when there is one, else from today and the current odometer.
    /// </summary>
    private static async Task SyncVehicleSchedulesAsync(IDbConnection c, IDbTransaction tx, int tenantId, int programId, int vehicleId, CancellationToken ct)
    {
        var vehicle = await c.QuerySingleAsync<(decimal CurrentMileage, decimal CurrentEngineHours)>(new CommandDefinition(
            "SELECT CurrentMileage, CurrentEngineHours FROM Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId",
            new { VehicleId = vehicleId, TenantId = tenantId }, tx, cancellationToken: ct));
        var tasks = await c.QueryAsync<ProgramTaskRow>(new CommandDefinition("""
            SELECT Id, Name, EveryKm, EveryMonths, EveryEngineHours, DueSoonKm, DueSoonDays
            FROM ServiceProgramTasks WHERE ProgramId = @ProgramId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { ProgramId = programId, TenantId = tenantId }, tx, cancellationToken: ct));

        foreach (var t in tasks)
        {
            var interval = new ServiceInterval(t.EveryKm, t.EveryMonths, t.EveryEngineHours, t.DueSoonKm, t.DueSoonDays);
            if (interval.IsEmpty) continue;
            var (intervalType, intervalValue) = t.EveryKm is > 0 ? ("Mileage", (int)t.EveryKm.Value)
                : t.EveryMonths is > 0 ? ("Months", t.EveryMonths.Value) : ("EngineHours", (int)t.EveryEngineHours!.Value);

            var current = await c.FirstOrNullAsync<(int Id, DateTime? LastServiceDate, decimal? LastServiceMileage, decimal? LastServiceEngineHours)>(new CommandDefinition("""
                SELECT TOP 1 Id, LastServiceDate, LastServiceMileage, LastServiceEngineHours FROM VehicleMaintenanceSchedules
                WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND ProgramTaskId = @TaskId AND IsDeleted = 0
                ORDER BY Id DESC
                """, new { TenantId = tenantId, VehicleId = vehicleId, TaskId = t.Id }, tx, cancellationToken: ct));

            var start = current;
            if (start is null)
                start = await c.FirstOrNullAsync<(int Id, DateTime? LastServiceDate, decimal? LastServiceMileage, decimal? LastServiceEngineHours)>(new CommandDefinition("""
                    SELECT TOP 1 0 AS Id, LastServiceDate, LastServiceMileage, LastServiceEngineHours FROM VehicleMaintenanceSchedules
                    WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND ProgramTaskId IS NULL AND IsDeleted = 0
                      AND ServiceTypeName = @Name AND (LastServiceDate IS NOT NULL OR LastServiceMileage IS NOT NULL)
                    ORDER BY LastServiceDate DESC
                    """, new { TenantId = tenantId, VehicleId = vehicleId, t.Name }, tx, cancellationToken: ct));

            var lastDate = start?.LastServiceDate ?? DateTime.UtcNow;
            var lastKm = start?.LastServiceMileage ?? vehicle.CurrentMileage;
            var lastHours = start?.LastServiceEngineHours ?? vehicle.CurrentEngineHours;
            var due = ServiceTaskRules.NextDue(interval, lastDate, lastKm, lastHours);
            var args = new
            {
                TenantId = tenantId, VehicleId = vehicleId, TaskId = t.Id, t.Name, IntervalType = intervalType, IntervalValue = intervalValue,
                LastDate = lastDate, LastKm = lastKm, LastHours = lastHours, NextDate = due.Date, NextKm = due.Km, NextHours = due.EngineHours,
                t.EveryKm, t.EveryMonths, t.EveryEngineHours, t.DueSoonKm, t.DueSoonDays, Id = current?.Id ?? 0
            };

            if (current is not null)
                await c.ExecuteAsync(new CommandDefinition("""
                    UPDATE VehicleMaintenanceSchedules SET ServiceTypeName = @Name, IntervalType = @IntervalType, IntervalValue = @IntervalValue,
                        EveryKm = @EveryKm, EveryMonths = @EveryMonths, EveryEngineHours = @EveryEngineHours, DueSoonKm = @DueSoonKm, DueSoonDays = @DueSoonDays,
                        NextDueDate = @NextDate, NextDueMileage = @NextKm, NextDueEngineHours = @NextHours, IsActive = 1, UpdatedAt = SYSUTCDATETIME()
                    WHERE Id = @Id AND TenantId = @TenantId
                    """, args, tx, cancellationToken: ct));
            else
                await c.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO VehicleMaintenanceSchedules (TenantId, VehicleId, ServiceTypeName, IntervalType, IntervalValue,
                        LastServiceDate, LastServiceMileage, LastServiceEngineHours, NextDueDate, NextDueMileage, NextDueEngineHours,
                        Priority, IsActive, ProgramTaskId, EveryKm, EveryMonths, EveryEngineHours, DueSoonKm, DueSoonDays)
                    VALUES (@TenantId, @VehicleId, @Name, @IntervalType, @IntervalValue,
                        @LastDate, @LastKm, @LastHours, @NextDate, @NextKm, @NextHours,
                        N'Medium', 1, @TaskId, @EveryKm, @EveryMonths, @EveryEngineHours, @DueSoonKm, @DueSoonDays)
                    """, args, tx, cancellationToken: ct));
        }
    }

    private static Task DeactivateProgramSchedulesAsync(IDbConnection c, IDbTransaction tx, int tenantId, int programId, int? vehicleId, CancellationToken ct)
        => c.ExecuteAsync(new CommandDefinition("""
            UPDATE VehicleMaintenanceSchedules SET IsActive = 0, UpdatedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND (@VehicleId IS NULL OR VehicleId = @VehicleId)
              AND ProgramTaskId IN (SELECT Id FROM ServiceProgramTasks WHERE ProgramId = @ProgramId AND TenantId = @TenantId)
            """, new { TenantId = tenantId, ProgramId = programId, VehicleId = vehicleId }, tx, cancellationToken: ct));

    private sealed record ProgramTaskState(int ProgramId, TaskRow Task, ServiceDue Due, string Status, int ProgressPct);

    private static async Task<IReadOnlyList<ProgramTaskState>> ProgramTaskStatesAsync(IDbConnection c, int tenantId, int? programId, DateTime nowUtc, CancellationToken ct)
    {
        var rows = await c.QueryAsync<(int ProgramId, int ScheduleId, decimal CurrentMileage, decimal CurrentEngineHours)>(new CommandDefinition($"""
            SELECT pt.ProgramId, s.Id, v.CurrentMileage, v.CurrentEngineHours
            FROM VehicleMaintenanceSchedules s
            INNER JOIN ServiceProgramTasks pt ON pt.Id = s.ProgramTaskId AND pt.TenantId = @TenantId AND pt.IsDeleted = 0
            INNER JOIN ServiceProgramVehicles pv ON pv.ProgramId = pt.ProgramId AND pv.VehicleId = s.VehicleId AND pv.TenantId = @TenantId
            INNER JOIN Vehicles v ON v.Id = s.VehicleId AND v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle}
            WHERE s.TenantId = @TenantId AND s.IsDeleted = 0 AND s.IsActive = 1 AND (@ProgramId IS NULL OR pt.ProgramId = @ProgramId)
            """, new { TenantId = tenantId, ProgramId = programId }, cancellationToken: ct));
        var byId = rows.ToDictionary(r => r.ScheduleId);
        var tasks = (await LoadTasksAsync(c, tenantId, byId.Keys.ToArray(), ct)).Where(t => byId.ContainsKey(t.Id));
        var today = nowUtc.Date;
        return tasks.Select(t =>
        {
            var r = byId[t.Id];
            var due = new ServiceDue(t.NextDueDate, t.NextDueMileage, t.NextDueEngineHours);
            var status = ServiceTaskRules.Status(due, r.CurrentMileage, r.CurrentEngineHours, today, t.Interval());
            return new ProgramTaskState(r.ProgramId, t, due, status, Progress(t, r.CurrentMileage, r.CurrentEngineHours, today));
        }).ToList();
    }

    private static int Progress(TaskRow t, decimal km, decimal hours, DateTime today)
    {
        var pct = 0m;
        if (t.NextDueMileage is { } nk && t.LastServiceMileage is { } lk && nk > lk) pct = Math.Max(pct, (km - lk) / (nk - lk));
        if (t.NextDueEngineHours is { } nh && t.LastServiceEngineHours is { } lh && nh > lh) pct = Math.Max(pct, (hours - lh) / (nh - lh));
        if (t.NextDueDate is { } nd && t.LastServiceDate is { } ld && nd > ld)
            pct = Math.Max(pct, (decimal)((today - ld.Date).TotalDays / (nd.Date - ld.Date).TotalDays));
        return (int)Math.Clamp(Math.Round(pct * 100), 0, 100);
    }

    private static async Task<IReadOnlyList<TaskRow>> LoadTasksAsync(IDbConnection c, int tenantId, int[]? ids, CancellationToken ct)
        => (await c.QueryAsync<TaskRow>(new CommandDefinition($"""
            SELECT s.Id, s.VehicleId, s.ServiceTypeName, s.IntervalType, s.IntervalValue, s.EveryKm, s.EveryMonths, s.EveryEngineHours,
                   s.DueSoonKm, s.DueSoonDays, s.LastServiceDate, s.LastServiceMileage, s.LastServiceEngineHours,
                   s.NextDueDate, s.NextDueMileage, s.NextDueEngineHours, s.CreatedAt, s.UpdatedAt
            FROM VehicleMaintenanceSchedules s
            WHERE s.TenantId = @TenantId AND s.IsDeleted = 0 AND s.IsActive = 1 {(ids is null ? "" : "AND s.Id IN @Ids")}
            """, new { TenantId = tenantId, Ids = ids }, cancellationToken: ct))).ToList();

    private static Dictionary<int, int> OpenWorkOrderPerTask(IReadOnlyList<OpenOrderRow> openOrders, IReadOnlyList<TaskRow> tasks)
    {
        var map = new Dictionary<int, int>();
        foreach (var o in openOrders.Where(o => o.ScheduleId is not null))
            map.TryAdd(o.ScheduleId!.Value, o.Id);
        return map;
    }

    // ── Small helpers ─────────────────────────────────────────────────────────────────────────────

    private static async Task<TimeZoneInfo> CompanyZoneAsync(IDbConnection c, int tenantId, CancellationToken ct)
    {
        var id = await c.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT TOP 1 NULLIF(LTRIM(RTRIM(TimeZone)), N'') FROM TenantBranding WHERE TenantId = @TenantId", new { TenantId = tenantId }, cancellationToken: ct));
        if (!string.IsNullOrWhiteSpace(id))
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { }
        return TimeZoneInfo.Utc;
    }

    /// <summary>The first instant of the company's current calendar month, in UTC.</summary>
    internal static DateTime MonthStartUtc(DateTime nowUtc, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), zone);
        var first = new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(first, zone);
    }

    private static string DueDetail(ServiceDue due, decimal currentKm, DateTime today)
    {
        var bits = new List<string>();
        if (due.Km is { } km) bits.Add($"Due at {km:#,0} km · now {currentKm:#,0} km");
        if (due.Date is { } d) bits.Add($"due date {d:d MMM yyyy}");
        return bits.Count == 0 ? ServiceTaskRules.DueText(due, currentKm, today) : string.Join(" · ", bits);
    }

    private static string? Detail(string description, string? driverName, string requestNumber)
    {
        var text = description.Length > 120 ? description[..117] + "…" : description;
        return string.Join(" · ", new[] { driverName, requestNumber, text }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>Names of the checklist items marked fail/defect in an inspection's ResultsJson.</summary>
    internal static IReadOnlyList<string> FailedItems(string? resultsJson)
    {
        if (string.IsNullOrWhiteSpace(resultsJson)) return [];
        try
        {
            using var doc = JsonDocument.Parse(resultsJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return [];
            var list = new List<string>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var status = Prop(item, "status")?.ToLowerInvariant();
                if (status is not ("fail" or "failed" or "defect" or "bad" or "warning")) continue;
                var name = Prop(item, "label") ?? Prop(item, "name") ?? Prop(item, "key");
                if (!string.IsNullOrWhiteSpace(name)) list.Add(name.Trim());
            }
            return list;
        }
        catch (JsonException) { return []; }
    }

    private static string? Prop(JsonElement o, string name)
    {
        foreach (var p in o.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                return p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : p.Value.ToString();
        return null;
    }

    private static int PhotoCount(string? photosJson)
    {
        if (string.IsNullOrWhiteSpace(photosJson)) return 0;
        try
        {
            using var doc = JsonDocument.Parse(photosJson);
            return doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.GetArrayLength() : 0;
        }
        catch (JsonException) { return 0; }
    }

    private static string Plate(VehicleRow v) =>
        !string.IsNullOrWhiteSpace(v.RegistrationNumber) ? v.RegistrationNumber!.Trim() : v.Name ?? $"Vehicle {v.Id}";

    private static string? Model(VehicleRow v)
    {
        var text = string.Join(" ", new[] { v.Make, v.Model, v.Year?.ToString() }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return text.Length == 0 ? v.Name : text;
    }

    private static string? Cut(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length <= max ? t : t[..max];
    }

    // ── Rows ──────────────────────────────────────────────────────────────────────────────────────

    private sealed class VehicleRow
    {
        public int Id { get; init; }
        public string? RegistrationNumber { get; init; }
        public string? Name { get; init; }
        public string? Make { get; init; }
        public string? Model { get; init; }
        public int? Year { get; init; }
        public int Status { get; init; }
        public decimal CurrentMileage { get; init; }
        public decimal CurrentEngineHours { get; init; }
    }

    private sealed class TaskRow
    {
        public int Id { get; init; }
        public int VehicleId { get; init; }
        public string ServiceTypeName { get; init; } = "";
        public string IntervalType { get; init; } = "";
        public int IntervalValue { get; init; }
        public decimal? EveryKm { get; init; }
        public int? EveryMonths { get; init; }
        public decimal? EveryEngineHours { get; init; }
        public decimal? DueSoonKm { get; init; }
        public int? DueSoonDays { get; init; }
        public DateTime? LastServiceDate { get; init; }
        public decimal? LastServiceMileage { get; init; }
        public decimal? LastServiceEngineHours { get; init; }
        public DateTime? NextDueDate { get; init; }
        public decimal? NextDueMileage { get; init; }
        public decimal? NextDueEngineHours { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? UpdatedAt { get; init; }

        public ServiceInterval Interval() =>
            EveryKm is > 0 || EveryMonths is > 0 || EveryEngineHours is > 0
                ? new ServiceInterval(EveryKm, EveryMonths, EveryEngineHours, DueSoonKm, DueSoonDays)
                : ServiceInterval.FromLegacy(IntervalType, IntervalValue);
    }

    private sealed class ProgramTaskRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
        public decimal? EveryKm { get; init; }
        public int? EveryMonths { get; init; }
        public decimal? EveryEngineHours { get; init; }
        public decimal? DueSoonKm { get; init; }
        public int? DueSoonDays { get; init; }
    }

    private sealed class OpenOrderRow
    {
        public int Id { get; init; }
        public string WorkOrderNumber { get; init; } = "";
        public int VehicleId { get; init; }
        public string Status { get; init; } = "";
        public bool WaitingParts { get; init; }
        public string? ServiceTypeName { get; init; }
        public string? WorkshopName { get; init; }
        public DateTime? SlotEnd { get; init; }
        public int? ScheduleId { get; init; }
    }

    private sealed class RequestRow
    {
        public int Id { get; init; }
        public string RequestNumber { get; init; } = "";
        public int VehicleId { get; init; }
        public string? Priority { get; init; }
        public string IssueCategory { get; init; } = "";
        public string Description { get; init; } = "";
        public string Status { get; init; } = "";
        public int? DriverId { get; init; }
        public string? DriverName { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    private sealed class InspectionRow
    {
        public int Id { get; init; }
        public int VehicleId { get; init; }
        public string Result { get; init; } = "";
        public string? ResultsJson { get; init; }
        public string? PhotosJson { get; init; }
        public string? Comments { get; init; }
        public DateTime InspectionDate { get; init; }
        public string? DriverName { get; init; }
    }
}
