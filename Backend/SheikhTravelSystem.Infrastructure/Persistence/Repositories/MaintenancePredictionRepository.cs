using System.Data;
using System.Globalization;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// Facts for the rule-based predictions and the vehicle health screen. Every statement filters on
/// <c>TenantId = @TenantId</c> (GpsAlertEvents, which has no TenantId column, through its vehicle).
/// </summary>
public sealed class MaintenancePredictionRepository(IDbConnectionFactory dbFactory) : IMaintenancePredictionRepository
{
    public async Task<PredictionFactsBundle> LoadFactsAsync(int tenantId, int? vehicleId, DateTime nowUtc, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        var since = nowUtc.Date.AddDays(-PredictionRules.HorizonDays + 1);
        var p = new { TenantId = tenantId, VehicleId = vehicleId, Since = since, Since7 = nowUtc.Date.AddDays(-6), Since30 = nowUtc.AddDays(-30) };
        var one = vehicleId is null ? "" : " AND v.Id = @VehicleId";

        var currency = await c.ExecuteScalarAsync<string?>(new CommandDefinition(MaintenanceLifecycleSql.CompanyCurrency, p, cancellationToken: ct)) ?? "";

        var vehicles = (await c.QueryAsync<VehicleRow>(new CommandDefinition($"""
            SELECT v.Id, v.RegistrationNumber, v.Name, v.Make, v.Model, v.Year, v.CurrentMileage, v.CurrentEngineHours, mp.ResaleValue
            FROM Vehicles v
            LEFT JOIN VehicleMaintenanceProfile mp ON mp.VehicleId = v.Id AND mp.TenantId = @TenantId
            WHERE v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle}{one}
            """, p, cancellationToken: ct))).ToList();
        if (vehicles.Count == 0)
            return new PredictionFactsBundle(currency, [], new CompanyCostFacts(new Dictionary<string, decimal>(), new Dictionary<string, decimal>()), []);

        var ids = vehicles.Select(v => v.Id).ToArray();
        var q = new { TenantId = tenantId, Ids = ids, p.Since, p.Since7, p.Since30 };

        var signals = (await c.QueryAsync<SignalRow>(new CommandDefinition("""
            SELECT VehicleId, Day, Signal, MinValue, MaxValue, LastValue, Codes FROM VehicleSignalDaily
            WHERE TenantId = @TenantId AND VehicleId IN @Ids AND Day >= @Since
            """, q, cancellationToken: ct))).ToLookup(s => s.VehicleId);

        var driving = (await c.QueryAsync<(int VehicleId, DateTime Day, decimal Km, int Harsh)>(new CommandDefinition("""
            SELECT VehicleId, StatDate, DistanceKm, ISNULL(HarshBrakeCount, 0) FROM GpsVehicleDailyStats
            WHERE TenantId = @TenantId AND VehicleId IN @Ids AND StatDate >= @Since
            """, q, cancellationToken: ct))).ToLookup(d => d.VehicleId);

        var services = (await LoadServicesAsync(c, tenantId, ids, ct)).ToLookup(s => s.VehicleId);
        var tasks = (await LoadTasksAsync(c, tenantId, ids, nowUtc, ct)).ToLookup(t => t.VehicleId);

        var feedback = (await c.QueryAsync<(int VehicleId, string Component, int N)>(new CommandDefinition("""
            SELECT VehicleId, Component, COUNT(*) FROM MaintenancePredictionFeedback
            WHERE TenantId = @TenantId AND VehicleId IN @Ids AND Verdict = N'Inaccurate' AND CreatedAt >= @Since30
            GROUP BY VehicleId, Component
            """, q, cancellationToken: ct))).ToLookup(f => f.VehicleId);

        var harshByDriver = (await c.QueryAsync<(int VehicleId, string Driver, int N)>(new CommandDefinition("""
            SELECT ge.VehicleId, d.FullName, COUNT(*) FROM GpsAlertEvents ge
            INNER JOIN Vehicles v ON v.Id = ge.VehicleId AND v.TenantId = @TenantId
            INNER JOIN Drivers d ON d.Id = ge.DriverId AND d.TenantId = @TenantId
            WHERE ge.VehicleId IN @Ids AND ge.EventType = N'harsh_braking' AND ge.IsDeleted = 0 AND ge.Timestamp >= @Since30
            GROUP BY ge.VehicleId, d.FullName
            """, q, cancellationToken: ct))).ToLookup(h => h.VehicleId);

        var fleetKm = driving.SelectMany(g => g).Sum(d => d.Km);
        decimal? fleetHarsh = fleetKm >= 500 ? driving.SelectMany(g => g).Sum(d => d.Harsh) * 100m / fleetKm : null;
        if (fleetHarsh <= 0) fleetHarsh = null;

        var facts = vehicles.Select(v => new VehiclePredictionFacts(
            v.Id, Plate(v), Model(v), v.CurrentMileage,
            signals[v.Id].Select(s => new SignalDay(s.Day, s.Signal, s.MinValue, s.MaxValue, s.LastValue, s.Codes)).ToList(),
            driving[v.Id].OrderBy(d => d.Day).Select(d => new DailyDriving(d.Day, d.Km, d.Harsh)).ToList(),
            services[v.Id].Select(s => s.Event).ToList(),
            tasks[v.Id].Select(t => t.Task).ToList(),
            feedback[v.Id].ToDictionary(f => f.Component, f => f.N),
            harshByDriver[v.Id].Select(h => (h.Driver, h.N)).ToList(),
            v.ResaleValue,
            fleetHarsh)).ToList();

        var costs = await LoadCostsAsync(c, tenantId, nowUtc, ct);
        var coverage = await LoadCoverageAsync(c, tenantId, vehicleId, nowUtc, vehicles.Count, ct);
        return new PredictionFactsBundle(currency, facts, costs, coverage);
    }

    public async Task<VehicleHealthData?> LoadVehicleHealthAsync(int tenantId, int vehicleId, DateTime nowUtc, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        var p = new { TenantId = tenantId, VehicleId = vehicleId, Since90 = nowUtc.AddDays(-90), Since180 = nowUtc.AddDays(-180) };
        var head = await c.FirstOrNullAsync<(string? VehicleCode, string? BranchName, string? DriverName, decimal EngineHours, int Status, string? ProgramName)>(new CommandDefinition("""
            SELECT v.VehicleCode, b.Name, d.FullName, v.CurrentEngineHours, v.Status, sp.Name
            FROM Vehicles v
            LEFT JOIN Branches b ON b.Id = v.BranchId AND b.TenantId = @TenantId
            OUTER APPLY (SELECT TOP 1 ah.DriverId FROM AssignmentHistory ah
                         WHERE ah.VehicleId = v.Id AND ah.TenantId = @TenantId AND ah.IsDeleted = 0 AND ah.Status = N'Active' ORDER BY ah.StartAt DESC) a
            LEFT JOIN Drivers d ON d.Id = a.DriverId AND d.TenantId = @TenantId
            LEFT JOIN ServiceProgramVehicles pv ON pv.VehicleId = v.Id AND pv.TenantId = @TenantId
            LEFT JOIN ServicePrograms sp ON sp.Id = pv.ProgramId AND sp.TenantId = @TenantId AND sp.IsDeleted = 0
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            """, p, cancellationToken: ct));
        if (head is null) return null;

        var tasks = (await LoadTasksAsync(c, tenantId, [vehicleId], nowUtc, ct)).Select(t => t.Row).ToList();
        var services = (await LoadServicesAsync(c, tenantId, [vehicleId], ct)).ToList();

        var timeline = new List<TimelineItemDto>();
        foreach (var wo in services.Where(s => s.WorkOrderId is not null).GroupBy(s => s.WorkOrderId))
        {
            var f = wo.First();
            timeline.Add(new TimelineItemDto(f.Event.At, "WorkOrder", $"{f.Number} · {f.ServiceTypeName ?? "Service"}",
                string.Join(" · ", new[] { f.WorkshopName, f.Event.Km is { } km ? $"{km:#,0} km" : null, $"{wo.Sum(x => x.Event.Cost):#,0}" }.Where(x => !string.IsNullOrWhiteSpace(x))),
                f.WorkOrderId));
        }
        foreach (var m in services.Where(s => s.WorkOrderId is null))
            timeline.Add(new TimelineItemDto(m.Event.At, "WorkOrder", m.Event.Name, m.Event.Km is { } km ? $"{km:#,0} km" : null, null));

        var faults = await c.QueryAsync<(DateTime Day, string Codes)>(new CommandDefinition("""
            SELECT Day, Codes FROM VehicleSignalDaily
            WHERE TenantId = @TenantId AND VehicleId = @VehicleId AND Signal = N'FaultCodes' AND Codes IS NOT NULL AND Day >= @Since180
            """, p, cancellationToken: ct));
        foreach (var f in faults) timeline.Add(new TimelineItemDto(f.Day, "Fault", $"Fault {f.Codes}", "From the engine computer", null));

        var inspections = await c.QueryAsync<(DateTime At, string Result, string? ResultsJson, string? By)>(new CommandDefinition("""
            SELECT i.InspectionDate, i.Result, i.ResultsJson, COALESCE(d.FullName, i.InspectedBy) FROM Inspections i
            LEFT JOIN Drivers d ON d.Id = i.DriverId AND d.TenantId = @TenantId
            WHERE i.TenantId = @TenantId AND i.VehicleId = @VehicleId AND i.IsDeleted = 0 AND i.Result IN (N'Fail', N'Warning') AND i.InspectionDate >= @Since180
            """, p, cancellationToken: ct));
        foreach (var i in inspections)
        {
            var items = MaintenanceServiceRepository.FailedItems(i.ResultsJson);
            timeline.Add(new TimelineItemDto(i.At, "Inspection", $"Inspection defect: {(items.Count > 0 ? string.Join(", ", items) : i.Result)}", i.By, null));
        }

        var all = services.Sum(s => s.Event.Cost);
        var preventive = services.Where(s => s.Event.Kind == "Preventive").Sum(s => s.Event.Cost);
        var bySystem = services.GroupBy(s => Components.FromServiceName(s.Event.Name) ?? "Other")
            .Select(g => new SpendBySystemDto(g.Key, g.Sum(x => x.Event.Cost))).Where(s => s.Amount > 0)
            .OrderByDescending(s => s.Amount).Take(4).ToList();
        var cost = new CostSummaryDto(all, preventive, all - preventive, services.Where(s => s.Event.At >= p.Since90).Sum(s => s.Event.Cost), bySystem);

        var profile = await c.FirstOrNullAsync<(DateTime? WarrantyUntil, decimal? WarrantyKm, decimal? ResaleValue)>(new CommandDefinition(
            "SELECT WarrantyUntil, WarrantyKm, ResaleValue FROM VehicleMaintenanceProfile WHERE VehicleId = @VehicleId AND TenantId = @TenantId",
            p, cancellationToken: ct));

        var docs = (await c.QueryAsync<(string Name, DateTime? Expiry)>(new CommandDefinition("""
            SELECT d.DocumentType, d.ExpiryDate FROM ComplianceDocuments d
            WHERE d.TenantId = @TenantId AND d.EntityType = N'Vehicle' AND d.EntityId = @VehicleId AND d.IsDeleted = 0
            UNION ALL
            SELECT N'Insurance', v.InsuranceExpiryDate FROM Vehicles v
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.InsuranceExpiryDate IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM ComplianceDocuments d2 WHERE d2.TenantId = @TenantId AND d2.EntityType = N'Vehicle'
                              AND d2.EntityId = @VehicleId AND d2.IsDeleted = 0 AND d2.DocumentType = N'Insurance')
            """, p, cancellationToken: ct))).ToList();
        var compliance = docs.Select(d => new ComplianceItemDto(d.Name, d.Expiry,
            d.Expiry is null ? "Valid" : d.Expiry.Value.Date < nowUtc.Date ? "Expired" : d.Expiry.Value.Date <= nowUtc.Date.AddDays(30) ? "Expiring" : "Valid")).ToList();

        return new VehicleHealthData(head.Value.VehicleCode, head.Value.BranchName, head.Value.DriverName, head.Value.EngineHours, head.Value.Status,
            head.Value.ProgramName, tasks, timeline.OrderByDescending(t => t.At).Take(40).ToList(), cost,
            new VehicleProfileDto(profile?.WarrantyUntil, profile?.WarrantyKm, profile?.ResaleValue), compliance);
    }

    public async Task<bool> SaveFeedbackAsync(int tenantId, PredictionFeedbackDto feedback, int? userId, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        var n = await c.ExecuteAsync(new CommandDefinition("""
            INSERT INTO MaintenancePredictionFeedback (TenantId, VehicleId, Component, Verdict, Note, CreatedByUserId)
            SELECT @TenantId, v.Id, @Component, @Verdict, @Note, @UserId FROM Vehicles v
            WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            """, new { TenantId = tenantId, feedback.VehicleId, feedback.Component, feedback.Verdict, Note = Cut(feedback.Note, 500), UserId = userId },
            cancellationToken: ct));
        return n > 0;
    }

    public async Task<bool> SaveProfileAsync(int tenantId, int vehicleId, VehicleProfileDto profile, int? userId, CancellationToken ct = default)
    {
        using var c = dbFactory.CreateConnection();
        var exists = await c.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT 1 FROM Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0",
            new { VehicleId = vehicleId, TenantId = tenantId }, cancellationToken: ct));
        if (exists is null) return false;
        await c.ExecuteAsync(new CommandDefinition("""
            MERGE VehicleMaintenanceProfile WITH (HOLDLOCK) AS t
            USING (SELECT @VehicleId AS VehicleId) AS s ON t.VehicleId = s.VehicleId AND t.TenantId = @TenantId
            WHEN MATCHED THEN UPDATE SET ResaleValue = @ResaleValue, WarrantyUntil = @WarrantyUntil, WarrantyKm = @WarrantyKm,
                UpdatedAt = SYSUTCDATETIME(), UpdatedBy = @UpdatedBy
            WHEN NOT MATCHED THEN INSERT (VehicleId, TenantId, ResaleValue, WarrantyUntil, WarrantyKm, UpdatedAt, UpdatedBy)
                VALUES (@VehicleId, @TenantId, @ResaleValue, @WarrantyUntil, @WarrantyKm, SYSUTCDATETIME(), @UpdatedBy);
            """, new
        {
            VehicleId = vehicleId, TenantId = tenantId,
            ResaleValue = profile.ResaleValue is > 0 ? profile.ResaleValue : null,
            WarrantyUntil = profile.WarrantyUntil?.Date,
            WarrantyKm = profile.WarrantyKm is > 0 ? profile.WarrantyKm : null,
            UpdatedBy = userId?.ToString() ?? "system"
        }, cancellationToken: ct));
        return true;
    }

    // ── Loaders ───────────────────────────────────────────────────────────────────────────────────

    private sealed record ServiceRow(int VehicleId, int? WorkOrderId, string? Number, string? ServiceTypeName, string? WorkshopName, ServiceEvent Event);

    /// <summary>
    /// Closed work orders (one event per line, so "oil + pads" counts for both) and completed entries of the old
    /// maintenance log.
    /// </summary>
    private static async Task<IReadOnlyList<ServiceRow>> LoadServicesAsync(IDbConnection c, int tenantId, int[] ids, CancellationToken ct)
    {
        var rows = await c.QueryAsync<(int VehicleId, int Id, string Number, string? ServiceTypeName, string? MaintenanceType, DateTime At, decimal? Km,
            decimal Total, string? Workshop, string? LineText, decimal? LineAmount)>(new CommandDefinition("""
            SELECT wo.VehicleId, wo.Id, wo.WorkOrderNumber, wo.ServiceTypeName, wo.MaintenanceType,
                   COALESCE(wo.ClosedAt, wo.CompletedAt, wo.CreatedAt), COALESCE(wo.OdometerOut, wo.OdometerIn),
                   wo.LaborCost + wo.PartsCost, w.Name, i.Description, i.Quantity * i.UnitCost
            FROM WorkOrders wo
            LEFT JOIN Workshops w ON w.Id = wo.WorkshopId AND w.TenantId = @TenantId
            LEFT JOIN WorkOrderItems i ON i.WorkOrderId = wo.Id AND i.TenantId = @TenantId AND i.IsDeleted = 0
            WHERE wo.TenantId = @TenantId AND wo.VehicleId IN @Ids AND wo.IsDeleted = 0 AND wo.Status = N'Closed'
            """, new { TenantId = tenantId, Ids = ids }, cancellationToken: ct));

        var list = new List<ServiceRow>();
        foreach (var g in rows.GroupBy(r => r.Id))
        {
            var f = g.First();
            var kind = string.IsNullOrWhiteSpace(f.MaintenanceType) ? "Corrective" : f.MaintenanceType!;
            var lines = g.Where(r => r.LineText is not null).ToList();
            if (lines.Count == 0)
                list.Add(new ServiceRow(f.VehicleId, f.Id, f.Number, f.ServiceTypeName, f.Workshop, new ServiceEvent(f.At, f.Km, f.ServiceTypeName ?? "Service", f.Total, kind)));
            else
                foreach (var l in lines)
                    list.Add(new ServiceRow(f.VehicleId, f.Id, f.Number, f.ServiceTypeName, f.Workshop,
                        new ServiceEvent(f.At, f.Km, $"{l.LineText} {f.ServiceTypeName}".Trim(), l.LineAmount ?? 0, kind)));
        }

        var legacy = await c.QueryAsync<(int VehicleId, DateTime At, decimal? Km, string Name, decimal Cost, bool Preventive)>(new CommandDefinition("""
            SELECT m.VehicleId, COALESCE(m.CompletedAt, m.MaintenanceDate), m.OdometerReading,
                   COALESCE(NULLIF(m.MaintenanceType, N''), NULLIF(m.Category, N''), m.Description),
                   ISNULL(m.Cost, 0) + ISNULL(m.LaborCost, 0) + ISNULL(m.PartsCost, 0), m.IsPreventive
            FROM Maintenance m
            INNER JOIN Vehicles v ON v.Id = m.VehicleId AND v.TenantId = @TenantId
            WHERE m.VehicleId IN @Ids AND m.IsDeleted = 0 AND m.Status = 3 AND m.WorkOrderId IS NULL
            """, new { TenantId = tenantId, Ids = ids }, cancellationToken: ct));
        list.AddRange(legacy.Select(m => new ServiceRow(m.VehicleId, null, null, null, null,
            new ServiceEvent(m.At, m.Km, m.Name, m.Cost, m.Preventive ? "Preventive" : "Corrective"))));
        return list;
    }

    private sealed record TaskState(int VehicleId, DueTaskFact Task, VehicleTaskDto Row);

    private static async Task<IReadOnlyList<TaskState>> LoadTasksAsync(IDbConnection c, int tenantId, int[] ids, DateTime nowUtc, CancellationToken ct)
    {
        var rows = await c.QueryAsync<TaskRow>(new CommandDefinition($"""
            SELECT s.Id, s.VehicleId, s.ServiceTypeName, s.IntervalType, s.IntervalValue, s.EveryKm, s.EveryMonths, s.EveryEngineHours,
                   s.DueSoonKm, s.DueSoonDays, s.LastServiceDate, s.LastServiceMileage, s.LastServiceEngineHours,
                   s.NextDueDate, s.NextDueMileage, s.NextDueEngineHours, v.CurrentMileage, v.CurrentEngineHours,
                   (SELECT TOP 1 wo.Id FROM WorkOrders wo WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN ({WorkOrderStages.SqlOpen})
                      AND (wo.ScheduleId = s.Id OR EXISTS (SELECT 1 FROM WorkOrderLinks l WHERE l.WorkOrderId = wo.Id AND l.TenantId = @TenantId AND l.LinkType = N'Schedule' AND l.RefId = s.Id))) AS OpenWorkOrderId
            FROM VehicleMaintenanceSchedules s
            INNER JOIN Vehicles v ON v.Id = s.VehicleId AND v.TenantId = @TenantId
            WHERE s.TenantId = @TenantId AND s.VehicleId IN @Ids AND s.IsDeleted = 0 AND s.IsActive = 1
            """, new { TenantId = tenantId, Ids = ids }, cancellationToken: ct));

        return rows.Select(t =>
        {
            var interval = t.EveryKm is > 0 || t.EveryMonths is > 0 || t.EveryEngineHours is > 0
                ? new ServiceInterval(t.EveryKm, t.EveryMonths, t.EveryEngineHours, t.DueSoonKm, t.DueSoonDays)
                : ServiceInterval.FromLegacy(t.IntervalType, t.IntervalValue);
            var due = new ServiceDue(t.NextDueDate, t.NextDueMileage, t.NextDueEngineHours);
            var status = ServiceTaskRules.Status(due, t.CurrentMileage, t.CurrentEngineHours, nowUtc, interval);
            var dueText = ServiceTaskRules.DueText(due, t.CurrentMileage, nowUtc);
            var progress = Progress(t, nowUtc);
            var every = string.Join(" / ", new[]
            {
                interval.EveryKm is > 0 ? $"{interval.EveryKm:#,0} km" : null,
                interval.EveryMonths is > 0 ? $"{interval.EveryMonths} mo" : null,
                interval.EveryDays is > 0 ? $"{interval.EveryDays} days" : null,
                interval.EveryEngineHours is > 0 ? $"{interval.EveryEngineHours:#,0} h" : null
            }.Where(x => x is not null));
            var last = t.LastServiceMileage is { } lk ? $"{lk:#,0} km" : t.LastServiceDate is { } ld ? ld.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "—";
            var next = string.Join(" · ", new[]
            {
                t.NextDueMileage is { } nk ? $"{nk:#,0} km" : null,
                t.NextDueDate is { } nd ? nd.ToString("MMM yyyy", CultureInfo.InvariantCulture) : null
            }.Where(x => x is not null));
            return new TaskState(t.VehicleId, new DueTaskFact(t.Id, t.ServiceTypeName, status, dueText, progress),
                new VehicleTaskDto(t.Id, t.ServiceTypeName, every.Length == 0 ? "—" : every, last, next.Length == 0 ? "—" : next,
                    status, t.OpenWorkOrderId));
        }).ToList();
    }

    private static int Progress(TaskRow t, DateTime now)
    {
        var pct = 0m;
        if (t.NextDueMileage is { } nk && t.LastServiceMileage is { } lk && nk > lk) pct = Math.Max(pct, (t.CurrentMileage - lk) / (nk - lk));
        if (t.NextDueDate is { } nd && t.LastServiceDate is { } ld && nd > ld) pct = Math.Max(pct, (decimal)((now - ld).TotalDays / (nd - ld).TotalDays));
        return (int)Math.Clamp(Math.Round(pct * 100), 0, 100);
    }

    /// <summary>The company's own average cost per component over a year: planned (Preventive) and unplanned.</summary>
    private static async Task<CompanyCostFacts> LoadCostsAsync(IDbConnection c, int tenantId, DateTime nowUtc, CancellationToken ct)
    {
        var rows = await c.QueryAsync<(string? Name, string? Type, decimal Total)>(new CommandDefinition("""
            SELECT wo.ServiceTypeName, wo.MaintenanceType, wo.LaborCost + wo.PartsCost FROM WorkOrders wo
            WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status = N'Closed' AND wo.ClosedAt >= @Since
              AND wo.LaborCost + wo.PartsCost > 0
            """, new { TenantId = tenantId, Since = nowUtc.AddYears(-1) }, cancellationToken: ct));
        var tagged = rows.Select(r => (Component: Components.FromServiceName(r.Name), Planned: string.Equals(r.Type, "Preventive", StringComparison.OrdinalIgnoreCase), r.Total))
            .Where(r => r.Component is not null).ToList();
        return new CompanyCostFacts(
            tagged.Where(r => r.Planned).GroupBy(r => r.Component!).ToDictionary(g => g.Key, g => Math.Round(g.Average(x => x.Total))),
            tagged.Where(r => !r.Planned).GroupBy(r => r.Component!).ToDictionary(g => g.Key, g => Math.Round(g.Average(x => x.Total))));
    }

    private static async Task<IReadOnlyList<SignalCoverageDto>> LoadCoverageAsync(IDbConnection c, int tenantId, int? vehicleId, DateTime nowUtc, int total, CancellationToken ct)
    {
        var one = vehicleId is null ? "" : " AND v.Id = @VehicleId";
        var r = await c.QuerySingleAsync<(int Driving, int Voltage, int Obd, int History)>(new CommandDefinition($"""
            SELECT
                (SELECT COUNT(DISTINCT g.VehicleId) FROM GpsVehicleDailyStats g INNER JOIN Vehicles v ON v.Id = g.VehicleId AND v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle}{one}
                    WHERE g.TenantId = @TenantId AND g.StatDate >= @Since7 AND g.DistanceKm > 0),
                (SELECT COUNT(DISTINCT s.VehicleId) FROM VehicleSignalDaily s INNER JOIN Vehicles v ON v.Id = s.VehicleId AND v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle}{one}
                    WHERE s.TenantId = @TenantId AND s.Day >= @Since7 AND s.Signal IN (N'PowerVoltage', N'RestVoltage')),
                (SELECT COUNT(DISTINCT s.VehicleId) FROM VehicleSignalDaily s INNER JOIN Vehicles v ON v.Id = s.VehicleId AND v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle}{one}
                    WHERE s.TenantId = @TenantId AND s.Day >= @Since7 AND s.Signal IN (N'FaultCodes', N'CoolantTemp')),
                (SELECT COUNT(DISTINCT v.Id) FROM Vehicles v WHERE v.TenantId = @TenantId AND {MaintenanceLifecycleSql.FleetVehicle}{one}
                    AND (EXISTS (SELECT 1 FROM WorkOrders wo WHERE wo.VehicleId = v.Id AND wo.TenantId = @TenantId AND wo.Status = N'Closed' AND wo.IsDeleted = 0)
                         OR EXISTS (SELECT 1 FROM Maintenance m WHERE m.VehicleId = v.Id AND m.IsDeleted = 0 AND m.Status = 3)))
            """, new { TenantId = tenantId, VehicleId = vehicleId, Since7 = nowUtc.Date.AddDays(-6) }, cancellationToken: ct));
        return
        [
            new("Driving", "Odometer, trips & harsh braking", r.Driving, total),
            new("Voltage", "Battery voltage", r.Voltage, total),
            new("Obd", "OBD fault codes & coolant temperature", r.Obd, total),
            new("History", "Service history", r.History, total)
        ];
    }

    private static string Plate(VehicleRow v) => !string.IsNullOrWhiteSpace(v.RegistrationNumber) ? v.RegistrationNumber!.Trim() : v.Name ?? $"Vehicle {v.Id}";
    private static string? Model(VehicleRow v)
    {
        var t = string.Join(" ", new[] { v.Make, v.Model, v.Year?.ToString() }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return t.Length == 0 ? v.Name : t;
    }
    private static string? Cut(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length <= max ? s.Trim() : s.Trim()[..max];

    private sealed class VehicleRow
    {
        public int Id { get; init; }
        public string? RegistrationNumber { get; init; }
        public string? Name { get; init; }
        public string? Make { get; init; }
        public string? Model { get; init; }
        public int? Year { get; init; }
        public decimal CurrentMileage { get; init; }
        public decimal CurrentEngineHours { get; init; }
        public decimal? ResaleValue { get; init; }
    }

    private sealed class SignalRow
    {
        public int VehicleId { get; init; }
        public DateTime Day { get; init; }
        public string Signal { get; init; } = "";
        public decimal? MinValue { get; init; }
        public decimal? MaxValue { get; init; }
        public decimal? LastValue { get; init; }
        public string? Codes { get; init; }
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
        public decimal CurrentMileage { get; init; }
        public decimal CurrentEngineHours { get; init; }
        public int? OpenWorkOrderId { get; init; }
    }
}
