using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// SG-25 maintenance v2. Tenant comes from ITenantContext only; every SQL statement is filtered on
/// TenantId (directly, or through a join whose root is filtered).
/// </summary>
public sealed class MaintenanceWorkflowRepository(
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext,
    ICurrentUserService currentUser) : IMaintenanceWorkflowRepository
{
    private const int IssueLimit = 60;

    /* ================================ overview ================================ */

    public async Task<ApiResponse<MaintenanceOverviewDto>> GetOverviewAsync(DateTime? fromUtc, DateTime? toUtc, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var now = DateTime.UtcNow;
        var from = WorkOrderValidation.NormalizeDate(fromUtc) ?? new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = WorkOrderValidation.NormalizeDate(toUtc) ?? from.AddMonths(1);
        var prevFrom = from - (to - from);

        using var connection = dbFactory.CreateConnection();
        var p = new
        {
            TenantId = tenantId,
            From = from,
            To = to,
            PrevFrom = prevFrom,
            QaSince = now.AddDays(-30),
            Retired = (int)VehicleStatus.Retired,
            Draft = (int)VehicleStatus.Draft,
            Maintenance = (int)VehicleStatus.Maintenance
        };

        var counts = await connection.QuerySingleAsync<OverviewCountsRow>(new CommandDefinition($"""
            SELECT
                (SELECT COUNT(*) FROM Vehicles v
                    WHERE v.TenantId = @TenantId AND v.IsDeleted = 0 AND v.Status NOT IN (@Retired, @Draft)) AS ActiveVehicles,
                (SELECT COUNT(*) FROM Vehicles v
                    WHERE v.TenantId = @TenantId AND v.IsDeleted = 0 AND v.Status NOT IN (@Retired, @Draft)
                      AND (v.Status = @Maintenance OR EXISTS (
                          SELECT 1 FROM WorkOrders wo
                          WHERE wo.VehicleId = v.Id AND wo.TenantId = @TenantId AND wo.IsDeleted = 0
                            AND wo.Status IN (N'InProgress', N'WaitingParts')))) AS OutOfService,
                (SELECT COUNT(*) FROM WorkOrders wo
                    INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0
                      AND wo.Status IN (N'Draft', N'Open', N'Assigned', N'InProgress', N'WaitingParts')) AS OpenWorkOrders,
                (SELECT COUNT(*) FROM WorkOrders wo
                    INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status = N'WaitingParts') AS WaitingParts,
                (SELECT COUNT(*) FROM MaintenanceRequests r
                    INNER JOIN Vehicles v ON v.Id = r.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE r.TenantId = @TenantId AND r.IsDeleted = 0 AND r.Status IN (N'Open', N'PendingApproval')) AS PendingRequests,
                (SELECT COUNT(*) FROM MaintenanceRequests r
                    INNER JOIN Vehicles v ON v.Id = r.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE r.TenantId = @TenantId AND r.IsDeleted = 0 AND r.Status = N'Approved' AND r.WorkOrderId IS NULL) AS ApprovedRequests,
                (SELECT COUNT(*) FROM WorkOrders wo
                    INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0
                      AND wo.Status IN (N'Draft', N'Open') AND wo.ApprovedAt IS NULL) AS WoAwaitingApproval,
                (SELECT COUNT(*) FROM WorkOrders wo
                    INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0
                      AND wo.Status IN (N'Draft', N'Open') AND wo.ApprovedAt IS NOT NULL) AS WoApproved,
                (SELECT COUNT(*) FROM WorkOrders wo
                    INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status = N'Assigned') AS WoScheduled,
                (SELECT COUNT(*) FROM WorkOrders wo
                    INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status = N'InProgress') AS WoInShop,
                (SELECT COUNT(*) FROM WorkOrders wo
                    INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status = N'Completed'
                      AND wo.CompletedAt >= @QaSince) AS WoQa,
                (SELECT COUNT(*) FROM WorkOrders wo
                    INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId
                    WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN (N'Completed', N'Closed')
                      AND wo.CompletedAt >= @From AND wo.CompletedAt < @To) AS WoDoneInWindow,
                {SpendSql("@From", "@To")} AS SpendInWindow,
                {SpendSql("@PrevFrom", "@From")} AS SpendPreviousWindow
            """, p, cancellationToken: cancellationToken));

        var schedules = await LoadScheduleStatusesAsync(connection, tenantId, null, cancellationToken);
        var overdue = schedules.Count(s => s.Status == MaintenanceScheduleHelper.StatusOverdue);
        var dueSoon = schedules.Count(s => s.Status == MaintenanceScheduleHelper.StatusDueSoon);

        var predictions = await MaintenanceModuleRepository.GetPredictiveAlertsAsync(connection, tenantId, null, cancellationToken);
        var predicted30 = predictions.Count(a =>
            a.Status is "Overdue" or "DueSoon" or "NearEndOfLife"
            || (a.PredictedDueDate.HasValue && a.PredictedDueDate.Value <= now.AddDays(30)));

        var issues = new List<MaintenanceIssueDto>();
        issues.AddRange(await LoadRequestIssuesAsync(connection, tenantId, cancellationToken));
        issues.AddRange(await LoadAlertIssuesAsync(connection, tenantId, cancellationToken));
        issues.AddRange(await LoadInspectionIssuesAsync(connection, tenantId, cancellationToken));
        issues.AddRange(schedules
            .Where(s => s.Status is MaintenanceScheduleHelper.StatusOverdue or MaintenanceScheduleHelper.StatusDueSoon && !s.HasOpenWorkOrder)
            .Select(ScheduleIssue));
        // A prediction for something a PM schedule already flags (e.g. oil) would be the same job twice.
        var scheduledCategories = issues.Where(i => i.Source == "Schedule")
            .Select(i => (i.VehicleId, Category: MaintenanceWorkflowRules.PredictionCategoryFor(i.Title)))
            .Where(x => x.Category is not null)
            .ToHashSet();
        issues.AddRange(predictions
            .Where(a => a.Severity is "Critical" or "Warning")
            .Where(a => !scheduledCategories.Contains((a.VehicleId, (string?)a.Category)))
            .Select(PredictionIssue));

        var ranked = issues
            .OrderByDescending(i => MaintenanceWorkflowRules.SeverityRank(i.Severity))
            .ThenByDescending(i => i.RaisedAt ?? DateTime.MinValue)
            .Take(IssueLimit)
            .ToList();

        var inShop = (await connection.QueryAsync<MaintenanceInShopDto>(new CommandDefinition("""
            SELECT TOP 20 wo.Id AS WorkOrderId, wo.WorkOrderNumber, wo.VehicleId, v.Name AS VehicleName,
                   v.RegistrationNumber AS VehicleRegistration, wo.ServiceTypeName, w.Name AS WorkshopName,
                   wo.Status, wo.EstimatedCompletionDate
            FROM WorkOrders wo
            INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            LEFT JOIN Workshops w ON w.Id = wo.WorkshopId AND w.TenantId = @TenantId
            WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN (N'InProgress', N'WaitingParts')
            ORDER BY wo.EstimatedCompletionDate, wo.Id
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken))).ToList();

        var weekAhead = now.Date.AddDays(7);
        var dueNext = schedules
            .Where(s => s.Status == MaintenanceScheduleHelper.StatusOverdue
                        || (s.NextDueDate.HasValue && s.NextDueDate.Value <= weekAhead)
                        || (s.NextDueMileage.HasValue && s.NextDueMileage.Value - s.CurrentMileage <= MaintenanceScheduleHelper.DueSoonMileageKm))
            .OrderByDescending(s => s.Status == MaintenanceScheduleHelper.StatusOverdue)
            .ThenBy(s => s.NextDueDate ?? DateTime.MaxValue)
            .Take(10)
            .Select(s => new MaintenanceDueItemDto(s.ScheduleId, s.VehicleId, s.VehicleName, s.VehicleRegistration,
                s.ServiceTypeName, s.Status, s.NextDueDate, s.NextDueMileage, s.CurrentMileage))
            .ToList();

        var spendByCategory = (await connection.QueryAsync<MaintenanceSpendByCategoryDto>(new CommandDefinition("""
            SELECT TOP 6 x.Category, SUM(x.Amount) AS Amount
            FROM (
                SELECT COALESCE(NULLIF(r.IssueCategory, N''), NULLIF(wo.ServiceTypeName, N''), N'Other') AS Category,
                       wo.LaborCost + wo.PartsCost AS Amount
                FROM WorkOrders wo
                INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId
                LEFT JOIN MaintenanceRequests r ON r.Id = wo.RequestId AND r.TenantId = @TenantId
                WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN (N'Completed', N'Closed')
                  AND wo.CompletedAt >= @From AND wo.CompletedAt < @To
                UNION ALL
                SELECT COALESCE(NULLIF(m.Category, N''), NULLIF(m.MaintenanceType, N''), N'Other'),
                       ISNULL(m.Cost, 0) + ISNULL(m.LaborCost, 0) + ISNULL(m.PartsCost, 0)
                FROM Maintenance m
                INNER JOIN Vehicles v ON v.Id = m.VehicleId AND v.TenantId = @TenantId
                WHERE m.IsDeleted = 0 AND m.WorkOrderId IS NULL AND m.Status = 3
                  AND m.MaintenanceDate >= @From AND m.MaintenanceDate < @To
            ) x
            GROUP BY x.Category
            HAVING SUM(x.Amount) > 0
            ORDER BY SUM(x.Amount) DESC
            """, p, cancellationToken: cancellationToken))).ToList();

        var awaiting = counts.PendingRequests + counts.WoAwaitingApproval;
        var pipeline = new List<MaintenancePipelineStageDto>
        {
            new("AwaitingApproval", "Awaiting approval", awaiting, $"{counts.PendingRequests} requests · {counts.WoAwaitingApproval} work orders"),
            new("Approved", "Approved", counts.ApprovedRequests + counts.WoApproved, "Needs a workshop and slot"),
            new("Scheduled", "Scheduled", counts.WoScheduled, "Booked, not yet in"),
            new("InShop", "In shop", counts.WoInShop, "Checked in"),
            new("WaitingParts", "Waiting parts", counts.WaitingParts, "Blocked on parts"),
            new("QaCheck", "QA check", counts.WoQa, "Completed in the last 30 days, not closed"),
            new("Done", "Done in window", counts.WoDoneInWindow, "Completed or closed in the window")
        };

        var kpis = new MaintenanceOverviewKpisDto(
            counts.ActiveVehicles,
            counts.OutOfService,
            schedules.Count,
            overdue,
            dueSoon,
            MaintenanceWorkflowRules.CompliancePct(schedules.Count, overdue),
            counts.OpenWorkOrders,
            counts.WaitingParts,
            counts.PendingRequests,
            counts.SpendInWindow,
            counts.SpendPreviousWindow,
            predicted30);

        var currency = await LoadCurrencyAsync(connection, tenantId, cancellationToken);
        return ApiResponse<MaintenanceOverviewDto>.SuccessResponse(new MaintenanceOverviewDto(
            currency, from, to, kpis, ranked, pipeline, inShop, dueNext, spendByCategory, now));
    }

    /// <summary>Completed/closed work orders by completion date + legacy finished records not tied to a work order.</summary>
    private static string SpendSql(string from, string to) => $"""
        ((SELECT ISNULL(SUM(wo.LaborCost + wo.PartsCost), 0) FROM WorkOrders wo
            INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId
            WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN (N'Completed', N'Closed')
              AND wo.CompletedAt >= {from} AND wo.CompletedAt < {to})
         + (SELECT ISNULL(SUM(ISNULL(m.Cost, 0) + ISNULL(m.LaborCost, 0) + ISNULL(m.PartsCost, 0)), 0) FROM Maintenance m
            INNER JOIN Vehicles v ON v.Id = m.VehicleId AND v.TenantId = @TenantId
            WHERE m.IsDeleted = 0 AND m.WorkOrderId IS NULL AND m.Status = 3
              AND m.MaintenanceDate >= {from} AND m.MaintenanceDate < {to}))
        """;

    private static async Task<IReadOnlyList<MaintenanceIssueDto>> LoadRequestIssuesAsync(IDbConnection connection, int tenantId, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<RequestIssueRow>(new CommandDefinition("""
            SELECT TOP 40 r.Id, r.VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS VehicleRegistration,
                   r.IssueCategory, r.Description, r.Priority, r.Status, r.RequestDate, r.RequestNumber, d.FullName AS DriverName
            FROM MaintenanceRequests r
            INNER JOIN Vehicles v ON v.Id = r.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            LEFT JOIN Drivers d ON d.Id = r.DriverId AND d.TenantId = @TenantId
            WHERE r.TenantId = @TenantId AND r.IsDeleted = 0
              AND (r.Status IN (N'Open', N'PendingApproval') OR (r.Status = N'Approved' AND r.WorkOrderId IS NULL))
            ORDER BY r.RequestDate DESC
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return rows.Select(r => new MaintenanceIssueDto(
            $"request-{r.Id}", "Request", r.VehicleId, r.VehicleName, r.VehicleRegistration,
            $"{r.IssueCategory}: {Trim(r.Description, 70)}",
            $"{r.RequestNumber}{(string.IsNullOrWhiteSpace(r.DriverName) ? "" : " · " + r.DriverName)} · {r.Status}",
            MaintenanceRequestValidation.IsValidPriority(r.Priority) ? r.Priority! : "Medium",
            r.RequestDate, r.Id,
            r.Status.Equals("Approved", StringComparison.OrdinalIgnoreCase) ? "CreateWorkOrder" : "Review")).ToList();
    }

    private static async Task<IReadOnlyList<MaintenanceIssueDto>> LoadAlertIssuesAsync(IDbConnection connection, int tenantId, CancellationToken ct)
    {
        // Latest undismissed alert per vehicle + type + title, live vehicles only (no alerts for deleted vehicles, no repeats).
        var rows = await connection.QueryAsync<AlertIssueRow>(new CommandDefinition("""
            SELECT TOP 30 x.Id, x.VehicleId, x.VehicleName, x.VehicleRegistration, x.AlertType, x.Severity, x.Title, x.Message, x.CreatedAt, x.Repeats
            FROM (
                SELECT a.Id, a.VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS VehicleRegistration,
                       a.AlertType, a.Severity, a.Title, a.Message, a.CreatedAt,
                       COUNT(*) OVER (PARTITION BY a.VehicleId, a.AlertType, a.Title) AS Repeats,
                       ROW_NUMBER() OVER (PARTITION BY a.VehicleId, a.AlertType, a.Title ORDER BY a.CreatedAt DESC) AS rn
                FROM MaintenanceAlerts a
                INNER JOIN Vehicles v ON v.Id = a.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                WHERE a.TenantId = @TenantId AND a.IsDismissed = 0
                  AND a.Severity IN (N'Critical', N'Error', N'Warning')
                  AND a.AlertType NOT IN (N'WorkOrderCreated', N'WorkOrderCompleted')
            ) x
            WHERE x.rn = 1
            ORDER BY x.CreatedAt DESC
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return rows.Select(a => new MaintenanceIssueDto(
            $"alert-{a.Id}", "Alert", a.VehicleId, a.VehicleName, a.VehicleRegistration,
            a.Title, a.Repeats > 1 ? $"{Trim(a.Message, 90)} · raised {a.Repeats} times" : Trim(a.Message, 110),
            MaintenanceWorkflowRules.AlertSeverity(a.Severity), a.CreatedAt, a.Id, "CreateWorkOrder")).ToList();
    }

    private static async Task<IReadOnlyList<MaintenanceIssueDto>> LoadInspectionIssuesAsync(IDbConnection connection, int tenantId, CancellationToken ct)
    {
        // A failed inspection stays open until a later inspection of the same vehicle passes.
        var rows = await connection.QueryAsync<InspectionIssueRow>(new CommandDefinition("""
            SELECT TOP 20 i.Id, i.VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS VehicleRegistration,
                   i.InspectionDate, i.InspectedBy, i.Comments
            FROM Inspections i
            INNER JOIN Vehicles v ON v.Id = i.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
            WHERE i.TenantId = @TenantId AND i.IsDeleted = 0 AND i.Result = N'Fail'
              AND NOT EXISTS (
                  SELECT 1 FROM Inspections later
                  WHERE later.VehicleId = i.VehicleId AND later.TenantId = @TenantId AND later.IsDeleted = 0
                    AND later.InspectionDate > i.InspectionDate AND later.Result = N'Pass')
            ORDER BY i.InspectionDate DESC
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return rows.Select(i => new MaintenanceIssueDto(
            $"inspection-{i.Id}", "Inspection", i.VehicleId, i.VehicleName, i.VehicleRegistration,
            "Failed inspection",
            $"{(string.IsNullOrWhiteSpace(i.InspectedBy) ? "Inspector not recorded" : i.InspectedBy)}{(string.IsNullOrWhiteSpace(i.Comments) ? "" : " · " + Trim(i.Comments, 80))}",
            "High", i.InspectionDate, i.Id, "CreateWorkOrder")).ToList();
    }

    private static MaintenanceIssueDto ScheduleIssue(ScheduleStatusRow s)
    {
        var overdue = s.Status == MaintenanceScheduleHelper.StatusOverdue;
        string detail;
        if (s.NextDueMileage.HasValue)
        {
            var left = s.NextDueMileage.Value - s.CurrentMileage;
            detail = left <= 0
                ? $"Due at {s.NextDueMileage:N0} km · now {s.CurrentMileage:N0} km ({-left:N0} km over)"
                : $"Due at {s.NextDueMileage:N0} km · {left:N0} km left";
        }
        else
        {
            detail = s.NextDueDate.HasValue ? $"Due {s.NextDueDate:dd MMM yyyy}" : "No due date";
        }

        return new MaintenanceIssueDto(
            $"schedule-{s.ScheduleId}", "Schedule", s.VehicleId, s.VehicleName, s.VehicleRegistration,
            s.ServiceTypeName, detail, overdue ? "High" : "Medium",
            s.NextDueDate ?? s.LastServiceDate, s.ScheduleId, "Schedule");
    }

    private static MaintenanceIssueDto PredictionIssue(PredictiveMaintenanceAlertDto a) => new(
        $"prediction-{a.VehicleId}-{a.Category}", "Prediction", a.VehicleId, a.VehicleName, a.VehicleRegistration,
        a.Title, a.Message, MaintenanceWorkflowRules.PredictionSeverity(a.Severity), a.PredictedDueDate, null, "Schedule");

    /* ================================ predictions ================================ */

    public async Task<ApiResponse<MaintenancePredictionsDto>> GetPredictionsAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var predictions = await MaintenanceModuleRepository.GetPredictiveAlertsAsync(connection, tenantId, null, cancellationToken);

        var vehicles = (await connection.QueryAsync<PredictionVehicleRow>(new CommandDefinition("""
            SELECT v.Id AS VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS VehicleRegistration, v.CurrentMileage,
                   v.Year, v.PurchaseDate,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM GpsDevices g WHERE g.VehicleId = v.Id AND g.IsDeleted = 0 AND g.IsActive = 1)
                        THEN 1 ELSE 0 END AS BIT) AS HasTracker,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM FuelLogs f WHERE f.VehicleId = v.Id AND f.TenantId = @TenantId AND f.IsDeleted = 0
                                              AND f.FuelDate >= DATEADD(DAY, -90, GETUTCDATE()))
                        THEN 1 ELSE 0 END AS BIT) AS HasFuelLogs,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM WorkOrders wo WHERE wo.VehicleId = v.Id AND wo.TenantId = @TenantId AND wo.IsDeleted = 0
                                              AND wo.Status IN (N'Completed', N'Closed'))
                          OR EXISTS (SELECT 1 FROM Maintenance m WHERE m.VehicleId = v.Id AND m.IsDeleted = 0 AND m.Status = 3)
                        THEN 1 ELSE 0 END AS BIT) AS HasServiceHistory,
                   CAST(CASE WHEN v.LastOilChangeDate IS NOT NULL OR v.LastOilChangeMileage IS NOT NULL
                          OR EXISTS (SELECT 1 FROM VehicleMaintenanceSchedules s WHERE s.VehicleId = v.Id AND s.TenantId = @TenantId
                                         AND s.IsDeleted = 0 AND s.ServiceTypeName LIKE N'%oil%' AND s.LastServiceDate IS NOT NULL)
                        THEN 1 ELSE 0 END AS BIT) AS HasOilHistory
            FROM Vehicles v
            WHERE v.TenantId = @TenantId AND v.IsDeleted = 0 AND v.Status NOT IN (@Retired, @Draft)
            ORDER BY v.Name
            """, new { TenantId = tenantId, Retired = (int)VehicleStatus.Retired, Draft = (int)VehicleStatus.Draft },
            cancellationToken: cancellationToken))).ToList();

        var schedules = await LoadScheduleStatusesAsync(connection, tenantId, null, cancellationToken);
        var today = DateTime.UtcNow.Date;
        var byVehicle = predictions.GroupBy(a => a.VehicleId).ToDictionary(g => g.Key, g => g.ToList());

        int? Remaining(int vehicleId, string category) =>
            byVehicle.TryGetValue(vehicleId, out var list)
                ? MaintenanceWorkflowRules.RemainingPct(list.FirstOrDefault(a => a.Category == category)?.ProgressPercent)
                : null;

        var matrix = vehicles.Select(v =>
        {
            var oil = Remaining(v.VehicleId, PredictiveMaintenanceHelper.CategoryOil);
            var tire = Remaining(v.VehicleId, PredictiveMaintenanceHelper.CategoryTire);
            var engine = Remaining(v.VehicleId, PredictiveMaintenanceHelper.CategoryEngine);
            var scheduleWorst = schedules
                .Where(s => s.VehicleId == v.VehicleId)
                .Select(s => MaintenanceWorkflowRules.ScheduleRemainingPct(s.IntervalType, s.IntervalValue, s.NextDueDate, s.NextDueMileage, s.CurrentMileage, today))
                .Where(x => x.HasValue)
                .Select(x => x!.Value)
                .DefaultIfEmpty(-1)
                .Min();
            int? scheduleRemaining = scheduleWorst < 0 ? null : scheduleWorst;
            return new VehicleComponentHealthDto(
                v.VehicleId, v.VehicleName, v.VehicleRegistration, v.CurrentMileage,
                PredictiveMaintenanceHelper.ResolveAvgDailyKm(ToInput(v), today),
                v.HasTracker,
                MaintenanceWorkflowRules.HealthScore(oil, tire, engine, scheduleRemaining),
                oil, tire, engine, scheduleRemaining);
        }).ToList();

        var coverage = new PredictionSignalCoverageDto(
            vehicles.Count,
            vehicles.Count(v => v.HasTracker),
            vehicles.Count(v => v.HasFuelLogs),
            vehicles.Count(v => v.HasServiceHistory),
            vehicles.Count(v => v.HasOilHistory));

        return ApiResponse<MaintenancePredictionsDto>.SuccessResponse(
            new MaintenancePredictionsDto(predictions, matrix, coverage, DateTime.UtcNow));
    }

    // Lifetime km/day from odometer and age (the same fallback the predictions use when there is no fuel history).
    private static PredictiveVehicleInput ToInput(PredictionVehicleRow v) => new(
        v.VehicleId, v.VehicleName ?? $"#{v.VehicleId}", v.VehicleRegistration, v.CurrentMileage,
        v.Year, v.PurchaseDate, null, null, null, null, null, null, null, null, null);

    /* ================================ vehicle profile ================================ */

    public async Task<ApiResponse<VehicleMaintenanceProfileDto>> GetVehicleProfileAsync(int vehicleId, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var v = await connection.QuerySingleOrDefaultAsync<ProfileVehicleRow>(new CommandDefinition("""
            SELECT v.Id, v.Name, v.RegistrationNumber, v.Make, v.Model, v.Year, v.VehicleCode, v.Status,
                   v.CurrentMileage, v.CurrentEngineHours, b.Name AS BranchName,
                   (SELECT TOP 1 d.FullName FROM AssignmentHistory a
                      INNER JOIN Drivers d ON d.Id = a.DriverId AND d.TenantId = @TenantId
                      WHERE a.VehicleId = v.Id AND a.TenantId = @TenantId AND a.IsDeleted = 0 AND a.Status = N'Active'
                      ORDER BY a.StartAt DESC) AS DriverName
            FROM Vehicles v
            LEFT JOIN Branches b ON b.Id = v.BranchId AND b.TenantId = @TenantId
            WHERE v.Id = @Id AND v.TenantId = @TenantId AND v.IsDeleted = 0
            """, new { Id = vehicleId, TenantId = tenantId }, cancellationToken: cancellationToken))
            ?? throw new NotFoundException("Vehicle", vehicleId);

        var predictions = (await MaintenanceModuleRepository.GetPredictiveAlertsAsync(connection, tenantId, null, cancellationToken))
            .Where(a => a.VehicleId == vehicleId).ToList();

        var schedules = await LoadScheduleStatusesAsync(connection, tenantId, vehicleId, cancellationToken);
        var today = DateTime.UtcNow.Date;
        var scheduleDtos = schedules
            .OrderByDescending(s => s.Status == MaintenanceScheduleHelper.StatusOverdue)
            .ThenByDescending(s => s.Status == MaintenanceScheduleHelper.StatusDueSoon)
            .ThenBy(s => s.NextDueDate ?? DateTime.MaxValue)
            .Select(s => new VehicleScheduleDto(s.ScheduleId, s.ServiceTypeName, s.IntervalType, s.IntervalValue,
                s.LastServiceDate, s.LastServiceMileage, s.NextDueDate, s.NextDueMileage, s.NextDueEngineHours,
                s.Status, s.Priority, s.ProgramId, s.ProgramName))
            .ToList();

        var openWorkOrders = (await connection.QueryAsync<WorkOrderListItemDto>(new CommandDefinition($"""
            SELECT {MaintenanceSql.WorkOrderListSelect}
            {MaintenanceSql.WorkOrderListFrom}
            WHERE wo.IsDeleted = 0 AND wo.TenantId = @TenantId AND v.TenantId = @TenantId AND wo.VehicleId = @VehicleId
              AND wo.Status IN (N'Draft', N'Open', N'Assigned', N'InProgress', N'WaitingParts', N'Completed')
            ORDER BY wo.CreatedAt DESC
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: cancellationToken)))
            .Where(w => !w.Status.Equals("Completed", StringComparison.OrdinalIgnoreCase) || (w.CompletedAt ?? DateTime.MinValue) >= DateTime.UtcNow.AddDays(-30))
            .ToList();

        var timeline = (await connection.QueryAsync<VehicleMaintenanceEventDto>(new CommandDefinition("""
            SELECT TOP 60 * FROM (
                SELECT N'WorkOrder' AS Kind,
                       CONCAT(wo.WorkOrderNumber, N' · ', COALESCE(NULLIF(wo.ServiceTypeName, N''), N'Service')) AS Title,
                       CONCAT(COALESCE(w.Name, N'Workshop not set'),
                              CASE WHEN wo.OdometerOut IS NOT NULL THEN CONCAT(N' · ', FORMAT(wo.OdometerOut, 'N0'), N' km') ELSE N'' END) AS Detail,
                       COALESCE(wo.CompletedAt, wo.StartDate, wo.CreatedAt) AS OccurredAt,
                       wo.Id AS ReferenceId,
                       CASE WHEN wo.Status IN (N'Completed', N'Closed') THEN wo.LaborCost + wo.PartsCost END AS Amount,
                       wo.Status
                FROM WorkOrders wo
                LEFT JOIN Workshops w ON w.Id = wo.WorkshopId AND w.TenantId = @TenantId
                WHERE wo.VehicleId = @VehicleId AND wo.TenantId = @TenantId AND wo.IsDeleted = 0
                UNION ALL
                SELECT N'Request', CONCAT(r.RequestNumber, N' · ', r.IssueCategory), LEFT(r.Description, 200),
                       r.RequestDate, r.Id, NULL, r.Status
                FROM MaintenanceRequests r
                WHERE r.VehicleId = @VehicleId AND r.TenantId = @TenantId AND r.IsDeleted = 0
                UNION ALL
                SELECT N'Alert', a.Title, LEFT(a.Message, 200), a.CreatedAt, a.Id, NULL,
                       CASE WHEN a.IsDismissed = 1 THEN N'Dismissed' ELSE a.Severity END
                FROM MaintenanceAlerts a
                WHERE a.VehicleId = @VehicleId AND a.TenantId = @TenantId
                  AND a.AlertType NOT IN (N'WorkOrderCreated', N'WorkOrderCompleted')
                UNION ALL
                SELECT N'Inspection', CONCAT(N'Inspection · ', i.Result), COALESCE(i.InspectedBy, N''), i.InspectionDate, i.Id, NULL, i.Result
                FROM Inspections i
                WHERE i.VehicleId = @VehicleId AND i.TenantId = @TenantId AND i.IsDeleted = 0
                UNION ALL
                SELECT N'Record', COALESCE(NULLIF(m.MaintenanceType, N''), NULLIF(m.Category, N''), N'Service record'),
                       LEFT(m.Description, 200), m.MaintenanceDate, m.Id,
                       ISNULL(m.Cost, 0) + ISNULL(m.LaborCost, 0) + ISNULL(m.PartsCost, 0), CAST(m.Status AS NVARCHAR(20))
                FROM Maintenance m
                INNER JOIN Vehicles v ON v.Id = m.VehicleId AND v.TenantId = @TenantId
                WHERE m.VehicleId = @VehicleId AND m.IsDeleted = 0 AND m.WorkOrderId IS NULL
            ) e
            ORDER BY e.OccurredAt DESC
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: cancellationToken))).ToList();

        var cost = await connection.QuerySingleAsync<ProfileCostRow>(new CommandDefinition("""
            SELECT
                ISNULL(SUM(x.Amount), 0) AS Lifetime,
                ISNULL(SUM(CASE WHEN x.Preventive = 1 THEN x.Amount END), 0) AS Preventive,
                ISNULL(SUM(CASE WHEN x.Preventive = 0 THEN x.Amount END), 0) AS Unplanned,
                ISNULL(SUM(CASE WHEN x.DoneAt >= DATEADD(DAY, -90, GETUTCDATE()) THEN x.Amount END), 0) AS Last90Days
            FROM (
                SELECT wo.LaborCost + wo.PartsCost AS Amount,
                       CASE WHEN wo.MaintenanceType = N'Preventive' OR wo.ScheduleId IS NOT NULL THEN 1 ELSE 0 END AS Preventive,
                       wo.CompletedAt AS DoneAt
                FROM WorkOrders wo
                WHERE wo.VehicleId = @VehicleId AND wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN (N'Completed', N'Closed')
                UNION ALL
                SELECT ISNULL(m.Cost, 0) + ISNULL(m.LaborCost, 0) + ISNULL(m.PartsCost, 0), CAST(ISNULL(m.IsPreventive, 0) AS INT), m.MaintenanceDate
                FROM Maintenance m
                INNER JOIN Vehicles v ON v.Id = m.VehicleId AND v.TenantId = @TenantId
                WHERE m.VehicleId = @VehicleId AND m.IsDeleted = 0 AND m.WorkOrderId IS NULL AND m.Status = 3
            ) x
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: cancellationToken));

        var byCategory = (await connection.QueryAsync<MaintenanceSpendByCategoryDto>(new CommandDefinition("""
            SELECT TOP 6 x.Category, SUM(x.Amount) AS Amount
            FROM (
                SELECT COALESCE(NULLIF(r.IssueCategory, N''), NULLIF(wo.ServiceTypeName, N''), N'Other') AS Category,
                       wo.LaborCost + wo.PartsCost AS Amount
                FROM WorkOrders wo
                LEFT JOIN MaintenanceRequests r ON r.Id = wo.RequestId AND r.TenantId = @TenantId
                WHERE wo.VehicleId = @VehicleId AND wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.Status IN (N'Completed', N'Closed')
                UNION ALL
                SELECT COALESCE(NULLIF(m.Category, N''), NULLIF(m.MaintenanceType, N''), N'Other'),
                       ISNULL(m.Cost, 0) + ISNULL(m.LaborCost, 0) + ISNULL(m.PartsCost, 0)
                FROM Maintenance m
                INNER JOIN Vehicles v ON v.Id = m.VehicleId AND v.TenantId = @TenantId
                WHERE m.VehicleId = @VehicleId AND m.IsDeleted = 0 AND m.WorkOrderId IS NULL AND m.Status = 3
            ) x
            GROUP BY x.Category
            HAVING SUM(x.Amount) > 0
            ORDER BY SUM(x.Amount) DESC
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: cancellationToken))).ToList();

        decimal? costPerKm = v.CurrentMileage > 0 && cost.Lifetime > 0 ? Math.Round(cost.Lifetime / v.CurrentMileage, 2) : null;

        var worstSchedule = schedules
            .Select(s => MaintenanceWorkflowRules.ScheduleRemainingPct(s.IntervalType, s.IntervalValue, s.NextDueDate, s.NextDueMileage, s.CurrentMileage, today))
            .Where(x => x.HasValue)
            .Select(x => x!.Value)
            .DefaultIfEmpty(-1)
            .Min();
        int? worstScheduleRemaining = worstSchedule < 0 ? null : worstSchedule;
        var health = MaintenanceWorkflowRules.HealthScore(
            MaintenanceWorkflowRules.RemainingPct(predictions.FirstOrDefault(a => a.Category == PredictiveMaintenanceHelper.CategoryOil)?.ProgressPercent),
            MaintenanceWorkflowRules.RemainingPct(predictions.FirstOrDefault(a => a.Category == PredictiveMaintenanceHelper.CategoryTire)?.ProgressPercent),
            MaintenanceWorkflowRules.RemainingPct(predictions.FirstOrDefault(a => a.Category == PredictiveMaintenanceHelper.CategoryEngine)?.ProgressPercent),
            worstScheduleRemaining);

        var currency = await LoadCurrencyAsync(connection, tenantId, cancellationToken);
        var status = Enum.IsDefined(typeof(VehicleStatus), v.Status) ? ((VehicleStatus)v.Status).ToString() : "Unknown";

        return ApiResponse<VehicleMaintenanceProfileDto>.SuccessResponse(new VehicleMaintenanceProfileDto(
            v.Id, v.Name, v.RegistrationNumber, v.Make, v.Model, v.Year, v.VehicleCode, status,
            v.CurrentMileage, v.CurrentEngineHours, v.DriverName, v.BranchName, currency, health,
            predictions, scheduleDtos, openWorkOrders, timeline,
            new VehicleMaintenanceCostDto(cost.Lifetime, cost.Preventive, cost.Unplanned, cost.Last90Days, costPerKm, byCategory)));
    }

    /* ================================ work order workflow ================================ */

    public async Task<ApiResponse<WorkOrderWorkflowDto>> GetWorkOrderWorkflowAsync(int workOrderId, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var row = await connection.QuerySingleOrDefaultAsync<WorkflowRow>(new CommandDefinition("""
            SELECT wo.Id, wo.WorkOrderNumber, wo.Status, wo.ApprovedAt, wo.ApprovedBy, wo.StartDate, wo.EstimatedCompletionDate,
                   wo.OdometerIn, wo.OdometerOut, wo.CheckedInAt, wo.QaRoadTestPassed, wo.QaInvoiceAttached,
                   wo.CompletedAt, wo.ClosedAt, v.CurrentMileage AS VehicleMileage,
                   wo.RequestId, r.RequestNumber, r.IssueCategory, r.Description AS RequestDescription,
                   wo.ScheduleId, s.ServiceTypeName AS ScheduleServiceName, s.NextDueDate AS ScheduleDueDate, s.NextDueMileage AS ScheduleDueMileage
            FROM WorkOrders wo
            INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId
            LEFT JOIN MaintenanceRequests r ON r.Id = wo.RequestId AND r.TenantId = @TenantId
            LEFT JOIN VehicleMaintenanceSchedules s ON s.Id = wo.ScheduleId AND s.TenantId = @TenantId
            WHERE wo.Id = @Id AND wo.TenantId = @TenantId AND wo.IsDeleted = 0
            """, new { Id = workOrderId, TenantId = tenantId }, cancellationToken: cancellationToken))
            ?? throw new NotFoundException("WorkOrder", workOrderId);

        var items = (await connection.QueryAsync<WorkOrderItemDto>(new CommandDefinition("""
            SELECT i.Id, i.ItemType, i.Description, i.Quantity, i.UnitCost, i.TotalCost, i.CreatedAt
            FROM WorkOrderItems i
            WHERE i.WorkOrderId = @Id AND i.TenantId = @TenantId AND i.IsDeleted = 0
            ORDER BY i.CreatedAt, i.Id
            """, new { Id = workOrderId, TenantId = tenantId }, cancellationToken: cancellationToken))).ToList();

        var snapshot = await WorkOrderGateSql.LoadSnapshotAsync(connection, tenantId, workOrderId, cancellationToken);
        var next = WorkOrderLifecycle.NextStatus(row.Status);
        var missing = next is null || snapshot is null ? Array.Empty<string>() : WorkOrderLifecycle.MissingFor(snapshot, next);

        var linked = new List<WorkOrderLinkedIssueDto>();
        if (row.RequestId.HasValue)
            linked.Add(new("Request", row.RequestId.Value, $"{row.RequestNumber} · {row.IssueCategory}", Trim(row.RequestDescription, 160)));
        if (row.ScheduleId.HasValue)
            linked.Add(new("Schedule", row.ScheduleId.Value, row.ScheduleServiceName ?? "PM schedule",
                row.ScheduleDueMileage.HasValue ? $"Due at {row.ScheduleDueMileage:N0} km"
                : row.ScheduleDueDate.HasValue ? $"Due {row.ScheduleDueDate:dd MMM yyyy}" : null));

        var currency = await LoadCurrencyAsync(connection, tenantId, cancellationToken);
        return ApiResponse<WorkOrderWorkflowDto>.SuccessResponse(new WorkOrderWorkflowDto(
            row.Id, row.WorkOrderNumber, row.Status, next, missing, row.ApprovedAt, row.ApprovedBy,
            row.StartDate, row.EstimatedCompletionDate, row.OdometerIn, row.OdometerOut, row.CheckedInAt,
            row.QaRoadTestPassed, row.QaInvoiceAttached, row.CompletedAt, row.ClosedAt, row.VehicleMileage,
            currency, items, linked));
    }

    public async Task<ApiResponse<bool>> ApproveWorkOrderAsync(int workOrderId, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();
        var status = await RequireWorkOrderStatusAsync(connection, tenantId, workOrderId, cancellationToken);
        if (!status.Equals("Draft", StringComparison.OrdinalIgnoreCase) && !status.Equals("Open", StringComparison.OrdinalIgnoreCase))
            throw new ConflictException($"Only a work order that has not started can be approved (this one is {status}).");

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE WorkOrders SET ApprovedAt = COALESCE(ApprovedAt, GETUTCDATE()), ApprovedBy = COALESCE(ApprovedBy, @By),
                   Status = CASE WHEN Status = N'Draft' THEN N'Open' ELSE Status END,
                   UpdatedBy = @By, UpdatedAt = GETUTCDATE()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new { Id = workOrderId, TenantId = tenantId, By = Actor() }, cancellationToken: cancellationToken));
        return ApiResponse<bool>.SuccessResponse(true);
    }

    public async Task<ApiResponse<bool>> UpdateWorkOrderWorkflowAsync(int workOrderId, UpdateWorkOrderWorkflowDto body, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();
        var status = await RequireWorkOrderStatusAsync(connection, tenantId, workOrderId, cancellationToken);
        if (status is "Closed" or "Cancelled")
            throw new ConflictException($"A {status.ToLowerInvariant()} work order cannot be changed.");
        if (status.Equals("Completed", StringComparison.OrdinalIgnoreCase) && (body.OdometerIn.HasValue || body.OdometerOut.HasValue))
            throw new ConflictException("The odometer cannot change after the work is completed.");

        var current = await connection.QuerySingleAsync<(decimal? OdometerIn, decimal? OdometerOut)>(new CommandDefinition(
            "SELECT OdometerIn, OdometerOut FROM WorkOrders WHERE Id = @Id AND TenantId = @TenantId",
            new { Id = workOrderId, TenantId = tenantId }, cancellationToken: cancellationToken));
        var odoIn = body.OdometerIn ?? current.OdometerIn;
        var odoOut = body.OdometerOut ?? current.OdometerOut;
        if (odoIn.HasValue && odoOut.HasValue && odoOut < odoIn)
            throw new ConflictException("Odometer out cannot be lower than odometer in.");

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE WorkOrders SET
                OdometerIn = COALESCE(@OdometerIn, OdometerIn),
                CheckedInAt = CASE WHEN @OdometerIn IS NOT NULL AND CheckedInAt IS NULL THEN GETUTCDATE() ELSE CheckedInAt END,
                OdometerOut = COALESCE(@OdometerOut, OdometerOut),
                StartDate = COALESCE(@StartDate, StartDate),
                EstimatedCompletionDate = COALESCE(@EstimatedCompletionDate, EstimatedCompletionDate),
                QaRoadTestPassed = COALESCE(@QaRoadTestPassed, QaRoadTestPassed),
                QaInvoiceAttached = COALESCE(@QaInvoiceAttached, QaInvoiceAttached),
                UpdatedBy = @By,
                UpdatedAt = GETUTCDATE()
            WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new
        {
            Id = workOrderId,
            TenantId = tenantId,
            body.OdometerIn,
            body.OdometerOut,
            StartDate = WorkOrderValidation.NormalizeDate(body.StartDate),
            EstimatedCompletionDate = WorkOrderValidation.NormalizeDate(body.EstimatedCompletionDate),
            body.QaRoadTestPassed,
            body.QaInvoiceAttached,
            By = Actor()
        }, cancellationToken: cancellationToken));
        return ApiResponse<bool>.SuccessResponse(true);
    }

    public async Task<ApiResponse<int>> AddWorkOrderItemAsync(int workOrderId, AddWorkOrderItemDto body, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();
        await EnsureLinesEditableAsync(connection, tenantId, workOrderId, cancellationToken);

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO WorkOrderItems (TenantId, WorkOrderId, ItemType, Description, Quantity, UnitCost, CreatedBy)
            VALUES (@TenantId, @WorkOrderId, @ItemType, @Description, @Quantity, @UnitCost, @By);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new
        {
            TenantId = tenantId,
            WorkOrderId = workOrderId,
            ItemType = MaintenanceWorkflowRules.NormalizeItemType(body.ItemType),
            Description = body.Description.Trim(),
            body.Quantity,
            body.UnitCost,
            By = Actor()
        }, cancellationToken: cancellationToken));

        await RecomputeCostsAsync(connection, tenantId, workOrderId, cancellationToken);
        return ApiResponse<int>.SuccessResponse(id);
    }

    public async Task<ApiResponse<bool>> DeleteWorkOrderItemAsync(int workOrderId, int itemId, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();
        await EnsureLinesEditableAsync(connection, tenantId, workOrderId, cancellationToken);

        var affected = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE WorkOrderItems SET IsDeleted = 1
            WHERE Id = @ItemId AND WorkOrderId = @WorkOrderId AND TenantId = @TenantId AND IsDeleted = 0
            """, new { ItemId = itemId, WorkOrderId = workOrderId, TenantId = tenantId }, cancellationToken: cancellationToken));
        if (affected == 0) throw new NotFoundException("WorkOrderItem", itemId);

        await RecomputeCostsAsync(connection, tenantId, workOrderId, cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true);
    }

    /// <summary>Actuals come from lines: labour lines → LaborCost; stock parts + other part/other lines → PartsCost.</summary>
    private static Task RecomputeCostsAsync(IDbConnection connection, int tenantId, int workOrderId, CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("""
            UPDATE wo SET
                wo.LaborCost = ISNULL((SELECT SUM(i.Quantity * i.UnitCost) FROM WorkOrderItems i
                                       WHERE i.WorkOrderId = wo.Id AND i.TenantId = @TenantId AND i.IsDeleted = 0 AND i.ItemType = N'Labor'), 0),
                wo.PartsCost = ISNULL((SELECT SUM(i.Quantity * i.UnitCost) FROM WorkOrderItems i
                                       WHERE i.WorkOrderId = wo.Id AND i.TenantId = @TenantId AND i.IsDeleted = 0 AND i.ItemType <> N'Labor'), 0)
                             + ISNULL((SELECT SUM(pu.Quantity * pu.UnitCost) FROM PartUsage pu
                                       WHERE pu.WorkOrderId = wo.Id AND pu.TenantId = @TenantId), 0),
                wo.UpdatedAt = GETUTCDATE()
            FROM WorkOrders wo
            WHERE wo.Id = @Id AND wo.TenantId = @TenantId
            """, new { Id = workOrderId, TenantId = tenantId }, cancellationToken: ct));

    private static async Task EnsureLinesEditableAsync(IDbConnection connection, int tenantId, int workOrderId, CancellationToken ct)
    {
        var status = await RequireWorkOrderStatusAsync(connection, tenantId, workOrderId, ct);
        if (status is "Completed" or "Closed" or "Cancelled")
            throw new ConflictException($"Lines cannot change on a {status.ToLowerInvariant()} work order.");
    }

    private static async Task<string> RequireWorkOrderStatusAsync(IDbConnection connection, int tenantId, int workOrderId, CancellationToken ct) =>
        await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT Status FROM WorkOrders WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { Id = workOrderId, TenantId = tenantId }, cancellationToken: ct))
        ?? throw new NotFoundException("WorkOrder", workOrderId);

    /* ================================ service programs ================================ */

    public async Task<ApiResponse<IReadOnlyList<MaintenanceProgramDto>>> ListProgramsAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();
        var programs = await LoadProgramsAsync(connection, tenantId, null, cancellationToken);
        return ApiResponse<IReadOnlyList<MaintenanceProgramDto>>.SuccessResponse(programs);
    }

    public async Task<ApiResponse<MaintenanceProgramDetailDto>> GetProgramAsync(int programId, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();
        var program = (await LoadProgramsAsync(connection, tenantId, programId, cancellationToken)).FirstOrDefault()
            ?? throw new NotFoundException("MaintenanceProgram", programId);

        var schedules = (await LoadScheduleStatusesAsync(connection, tenantId, null, cancellationToken))
            .Where(s => s.ProgramId == programId)
            .ToList();

        var vehicles = schedules
            .GroupBy(s => s.VehicleId)
            .Select(g =>
            {
                var worst = g
                    .OrderByDescending(s => s.Status == MaintenanceScheduleHelper.StatusOverdue)
                    .ThenByDescending(s => s.Status == MaintenanceScheduleHelper.StatusDueSoon)
                    .ThenBy(s => s.NextDueDate ?? DateTime.MaxValue)
                    .ThenBy(s => s.NextDueMileage.HasValue ? s.NextDueMileage.Value - s.CurrentMileage : decimal.MaxValue)
                    .First();
                return new MaintenanceProgramVehicleDto(g.Key, worst.VehicleName, worst.VehicleRegistration, worst.ServiceTypeName,
                    worst.Status, worst.NextDueDate, worst.NextDueMileage, worst.CurrentMileage, worst.ScheduleId);
            })
            .OrderByDescending(v => v.Status == MaintenanceScheduleHelper.StatusOverdue)
            .ThenByDescending(v => v.Status == MaintenanceScheduleHelper.StatusDueSoon)
            .ThenBy(v => v.VehicleName)
            .ToList();

        return ApiResponse<MaintenanceProgramDetailDto>.SuccessResponse(new MaintenanceProgramDetailDto(program, vehicles));
    }

    public async Task<ApiResponse<int>> CreateProgramAsync(SaveMaintenanceProgramDto body, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();
        DriverAssignmentOps.OpenConnection(connection);
        using var tx = connection.BeginTransaction();
        try
        {
            var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                INSERT INTO MaintenancePrograms (TenantId, Name, Description, AutoDraftWorkOrders, CreatedBy)
                VALUES (@TenantId, @Name, @Description, @AutoDraftWorkOrders, @By);
                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """, new
            {
                TenantId = tenantId,
                Name = body.Name.Trim(),
                Description = string.IsNullOrWhiteSpace(body.Description) ? null : body.Description.Trim(),
                body.AutoDraftWorkOrders,
                By = Actor()
            }, tx, cancellationToken: cancellationToken));

            await InsertTasksAsync(connection, tx, tenantId, id, body.Tasks, cancellationToken);
            tx.Commit();
            return ApiResponse<int>.SuccessResponse(id);
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public async Task<ApiResponse<bool>> UpdateProgramAsync(int programId, SaveMaintenanceProgramDto body, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();
        DriverAssignmentOps.OpenConnection(connection);
        using var tx = connection.BeginTransaction();
        try
        {
            var affected = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE MaintenancePrograms SET Name = @Name, Description = @Description,
                       AutoDraftWorkOrders = @AutoDraftWorkOrders, UpdatedAt = GETUTCDATE()
                WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0
                """, new
            {
                Id = programId,
                TenantId = tenantId,
                Name = body.Name.Trim(),
                Description = string.IsNullOrWhiteSpace(body.Description) ? null : body.Description.Trim(),
                body.AutoDraftWorkOrders
            }, tx, cancellationToken: cancellationToken));
            if (affected == 0) throw new NotFoundException("MaintenanceProgram", programId);

            // Replace the task list. Schedules already attached keep running; re-attaching adds the new tasks.
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE MaintenanceProgramTasks SET IsDeleted = 1 WHERE ProgramId = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = programId, TenantId = tenantId }, tx, cancellationToken: cancellationToken));
            await InsertTasksAsync(connection, tx, tenantId, programId, body.Tasks, cancellationToken);
            tx.Commit();
            return ApiResponse<bool>.SuccessResponse(true);
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>
    /// Creates one schedule per task interval (km, days, engine hours) per vehicle, starting from the vehicle's
    /// current odometer and today. Schedules a vehicle already has for the same task and interval are kept.
    /// </summary>
    public async Task<ApiResponse<AttachMaintenanceProgramResultDto>> AttachProgramAsync(int programId, AttachMaintenanceProgramDto body, CancellationToken cancellationToken = default)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        using var connection = dbFactory.CreateConnection();

        var tasks = (await connection.QueryAsync<ProgramTaskRow>(new CommandDefinition("""
            SELECT t.Id, t.ServiceTypeName, t.IntervalKm, t.IntervalDays, t.IntervalEngineHours, t.Priority
            FROM MaintenanceProgramTasks t
            INNER JOIN MaintenancePrograms p ON p.Id = t.ProgramId AND p.TenantId = @TenantId AND p.IsDeleted = 0
            WHERE t.ProgramId = @ProgramId AND t.TenantId = @TenantId AND t.IsDeleted = 0
            """, new { ProgramId = programId, TenantId = tenantId }, cancellationToken: cancellationToken))).ToList();
        if (tasks.Count == 0)
        {
            var exists = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
                "SELECT 1 FROM MaintenancePrograms WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                new { Id = programId, TenantId = tenantId }, cancellationToken: cancellationToken));
            if (exists is null) throw new NotFoundException("MaintenanceProgram", programId);
            throw new ConflictException("This program has no tasks yet.");
        }

        var ids = body.VehicleIds.Distinct().ToArray();
        var vehicles = (await connection.QueryAsync<AttachVehicleRow>(new CommandDefinition("""
            SELECT v.Id, v.CurrentMileage, ISNULL(v.CurrentEngineHours, 0) AS CurrentEngineHours
            FROM Vehicles v
            WHERE v.Id IN @Ids AND v.TenantId = @TenantId AND v.IsDeleted = 0 AND v.Status NOT IN (@Retired, @Draft)
            """, new { Ids = ids, TenantId = tenantId, Retired = (int)VehicleStatus.Retired, Draft = (int)VehicleStatus.Draft },
            cancellationToken: cancellationToken))).ToList();
        if (vehicles.Count != ids.Length)
            throw new ConflictException("Some vehicles were not found, are drafts, or are retired. Refresh and pick again.");

        var existing = (await connection.QueryAsync<(int VehicleId, int ProgramTaskId, string IntervalType)>(new CommandDefinition("""
            SELECT s.VehicleId, s.ProgramTaskId, s.IntervalType
            FROM VehicleMaintenanceSchedules s
            WHERE s.TenantId = @TenantId AND s.IsDeleted = 0 AND s.ProgramTaskId IS NOT NULL AND s.VehicleId IN @Ids
            """, new { TenantId = tenantId, Ids = ids }, cancellationToken: cancellationToken)))
            .Select(x => $"{x.VehicleId}|{x.ProgramTaskId}|{x.IntervalType}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var created = 0;
        var kept = 0;
        var today = DateTime.UtcNow.Date;
        DriverAssignmentOps.OpenConnection(connection);
        using var tx = connection.BeginTransaction();
        try
        {
            foreach (var v in vehicles)
            foreach (var t in tasks)
            foreach (var (type, value) in Intervals(t))
            {
                if (existing.Contains($"{v.Id}|{t.Id}|{type}")) { kept++; continue; }
                var (nextMileage, nextHours, nextDate) = MaintenanceScheduleHelper.RecomputeNextDue(type, value, today, v.CurrentMileage, v.CurrentEngineHours);
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO VehicleMaintenanceSchedules
                        (TenantId, VehicleId, ServiceTypeName, IntervalType, IntervalValue,
                         LastServiceDate, LastServiceMileage, LastServiceEngineHours,
                         NextDueDate, NextDueMileage, NextDueEngineHours, Priority, ProgramId, ProgramTaskId)
                    VALUES
                        (@TenantId, @VehicleId, @ServiceTypeName, @IntervalType, @IntervalValue,
                         @LastServiceDate, @LastServiceMileage, @LastServiceEngineHours,
                         @NextDueDate, @NextDueMileage, @NextDueEngineHours, @Priority, @ProgramId, @ProgramTaskId)
                    """, new
                {
                    TenantId = tenantId,
                    VehicleId = v.Id,
                    t.ServiceTypeName,
                    IntervalType = type,
                    IntervalValue = value,
                    LastServiceDate = today,
                    LastServiceMileage = v.CurrentMileage,
                    LastServiceEngineHours = v.CurrentEngineHours,
                    NextDueDate = nextDate,
                    NextDueMileage = nextMileage,
                    NextDueEngineHours = nextHours,
                    t.Priority,
                    ProgramId = programId,
                    ProgramTaskId = t.Id
                }, tx, cancellationToken: cancellationToken));
                created++;
            }
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        return ApiResponse<AttachMaintenanceProgramResultDto>.SuccessResponse(
            new AttachMaintenanceProgramResultDto(vehicles.Count, created, kept));
    }

    private static IEnumerable<(string Type, int Value)> Intervals(ProgramTaskRow t)
    {
        if (t.IntervalKm is > 0) yield return ("Mileage", t.IntervalKm.Value);
        if (t.IntervalDays is > 0) yield return ("Days", t.IntervalDays.Value);
        if (t.IntervalEngineHours is > 0) yield return ("EngineHours", t.IntervalEngineHours.Value);
    }

    private async Task InsertTasksAsync(IDbConnection connection, IDbTransaction tx, int tenantId, int programId,
        IReadOnlyList<SaveMaintenanceProgramTaskDto> tasks, CancellationToken ct)
    {
        foreach (var t in tasks)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO MaintenanceProgramTasks (TenantId, ProgramId, ServiceTypeName, IntervalKm, IntervalDays, IntervalEngineHours, Priority)
                VALUES (@TenantId, @ProgramId, @ServiceTypeName, @IntervalKm, @IntervalDays, @IntervalEngineHours, @Priority)
                """, new
            {
                TenantId = tenantId,
                ProgramId = programId,
                ServiceTypeName = t.ServiceTypeName.Trim(),
                t.IntervalKm,
                t.IntervalDays,
                t.IntervalEngineHours,
                Priority = WorkOrderValidation.IsValidPriority(t.Priority) ? t.Priority!.Trim() : "Medium"
            }, tx, cancellationToken: ct));
        }
    }

    private static async Task<IReadOnlyList<MaintenanceProgramDto>> LoadProgramsAsync(IDbConnection connection, int tenantId, int? programId, CancellationToken ct)
    {
        var programs = (await connection.QueryAsync<ProgramRow>(new CommandDefinition("""
            SELECT p.Id, p.Name, p.Description, p.AutoDraftWorkOrders
            FROM MaintenancePrograms p
            WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND (@ProgramId IS NULL OR p.Id = @ProgramId)
            ORDER BY p.Name
            """, new { TenantId = tenantId, ProgramId = programId }, cancellationToken: ct))).ToList();
        if (programs.Count == 0) return [];

        var tasks = (await connection.QueryAsync<ProgramTaskRow>(new CommandDefinition("""
            SELECT t.Id, t.ProgramId, t.ServiceTypeName, t.IntervalKm, t.IntervalDays, t.IntervalEngineHours, t.Priority
            FROM MaintenanceProgramTasks t
            WHERE t.TenantId = @TenantId AND t.IsDeleted = 0 AND t.ProgramId IN @Ids
            ORDER BY t.Id
            """, new { TenantId = tenantId, Ids = programs.Select(p => p.Id).ToArray() }, cancellationToken: ct))).ToList();

        var schedules = (await LoadScheduleStatusesAsync(connection, tenantId, null, ct)).Where(s => s.ProgramId.HasValue).ToList();

        return programs.Select(p =>
        {
            var mine = schedules.Where(s => s.ProgramId == p.Id).ToList();
            var overdue = mine.Count(s => s.Status == MaintenanceScheduleHelper.StatusOverdue);
            return new MaintenanceProgramDto(
                p.Id, p.Name, p.Description, p.AutoDraftWorkOrders,
                mine.Select(s => s.VehicleId).Distinct().Count(),
                overdue,
                mine.Count(s => s.Status == MaintenanceScheduleHelper.StatusDueSoon),
                MaintenanceWorkflowRules.CompliancePct(mine.Count, overdue),
                tasks.Where(t => t.ProgramId == p.Id)
                    .Select(t => new MaintenanceProgramTaskDto(t.Id, t.ServiceTypeName, t.IntervalKm, t.IntervalDays, t.IntervalEngineHours, t.Priority))
                    .ToList());
        }).ToList();
    }

    /* ================================ shared ================================ */

    /// <summary>Active schedules on live vehicles with their status computed the same way as the Service Scheduler.</summary>
    private static async Task<List<ScheduleStatusRow>> LoadScheduleStatusesAsync(IDbConnection connection, int tenantId, int? vehicleId, CancellationToken ct)
    {
        var rows = (await connection.QueryAsync<ScheduleStatusRow>(new CommandDefinition("""
            SELECT s.Id AS ScheduleId, s.VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS VehicleRegistration,
                   s.ServiceTypeName, s.IntervalType, s.IntervalValue, s.LastServiceDate, s.LastServiceMileage,
                   s.NextDueDate, s.NextDueMileage, s.NextDueEngineHours, s.Priority,
                   v.CurrentMileage, v.CurrentEngineHours, s.ProgramId, p.Name AS ProgramName,
                   CAST(CASE WHEN EXISTS (
                        SELECT 1 FROM WorkOrders wo
                        WHERE wo.TenantId = @TenantId AND wo.IsDeleted = 0 AND wo.VehicleId = s.VehicleId
                          AND wo.Status IN (N'Draft', N'Open', N'Assigned', N'InProgress', N'WaitingParts')
                          AND (wo.ScheduleId = s.Id OR wo.ServiceTypeName LIKE N'%' + s.ServiceTypeName + N'%'))
                        THEN 1 ELSE 0 END AS BIT) AS HasOpenWorkOrder
            FROM VehicleMaintenanceSchedules s
            INNER JOIN Vehicles v ON v.Id = s.VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                                 AND v.Status NOT IN (@Retired, @Draft)
            LEFT JOIN MaintenancePrograms p ON p.Id = s.ProgramId AND p.TenantId = @TenantId AND p.IsDeleted = 0
            WHERE s.TenantId = @TenantId AND s.IsDeleted = 0 AND s.IsActive = 1
              AND (@VehicleId IS NULL OR s.VehicleId = @VehicleId)
            """, new { TenantId = tenantId, VehicleId = vehicleId, Retired = (int)VehicleStatus.Retired, Draft = (int)VehicleStatus.Draft },
            cancellationToken: ct))).ToList();

        foreach (var r in rows)
            r.Status = MaintenanceScheduleHelper.ComputeStatus(r.IntervalType, r.NextDueDate, r.NextDueMileage, r.NextDueEngineHours,
                r.CurrentMileage, r.CurrentEngineHours);
        return rows;
    }

    /// <summary>The tenant's configured currency (Settings → General → DefaultCurrency, else branding). Never assumed.</summary>
    private static Task<string?> LoadCurrencyAsync(IDbConnection connection, int tenantId, CancellationToken ct) =>
        connection.ExecuteScalarAsync<string?>(new CommandDefinition("""
            SELECT TOP 1 x.Code FROM (
                SELECT NULLIF(LTRIM(RTRIM(ps.Value)), N'') AS Code, 1 AS Ord
                FROM PlatformSettings ps
                WHERE ps.TenantId = @TenantId AND ps.Category = N'General' AND ps.[Key] = N'DefaultCurrency'
                UNION ALL
                SELECT NULLIF(LTRIM(RTRIM(tb.CurrencyCode)), N''), 2
                FROM TenantBranding tb
                WHERE tb.TenantId = @TenantId
            ) x
            WHERE x.Code IS NOT NULL
            ORDER BY x.Ord
            """, new { TenantId = tenantId }, cancellationToken: ct));

    private string Actor() => currentUser.UserId?.ToString() ?? "system";

    private static string Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var v = value.Trim();
        return v.Length <= max ? v : v[..(max - 1)] + "…";
    }

    /* ================================ rows ================================ */

    private sealed class OverviewCountsRow
    {
        public int ActiveVehicles { get; init; }
        public int OutOfService { get; init; }
        public int OpenWorkOrders { get; init; }
        public int WaitingParts { get; init; }
        public int PendingRequests { get; init; }
        public int ApprovedRequests { get; init; }
        public int WoAwaitingApproval { get; init; }
        public int WoApproved { get; init; }
        public int WoScheduled { get; init; }
        public int WoInShop { get; init; }
        public int WoQa { get; init; }
        public int WoDoneInWindow { get; init; }
        public decimal SpendInWindow { get; init; }
        public decimal SpendPreviousWindow { get; init; }
    }

    private sealed class ScheduleStatusRow
    {
        public int ScheduleId { get; init; }
        public int VehicleId { get; init; }
        public string? VehicleName { get; init; }
        public string? VehicleRegistration { get; init; }
        public string ServiceTypeName { get; init; } = string.Empty;
        public string IntervalType { get; init; } = string.Empty;
        public int IntervalValue { get; init; }
        public DateTime? LastServiceDate { get; init; }
        public decimal? LastServiceMileage { get; init; }
        public DateTime? NextDueDate { get; init; }
        public decimal? NextDueMileage { get; init; }
        public decimal? NextDueEngineHours { get; init; }
        public string Priority { get; init; } = "Medium";
        public decimal CurrentMileage { get; init; }
        public decimal? CurrentEngineHours { get; init; }
        public int? ProgramId { get; init; }
        public string? ProgramName { get; init; }
        public bool HasOpenWorkOrder { get; init; }
        public string Status { get; set; } = MaintenanceScheduleHelper.StatusUpcoming;
    }

    private sealed class RequestIssueRow
    {
        public int Id { get; init; }
        public int VehicleId { get; init; }
        public string? VehicleName { get; init; }
        public string? VehicleRegistration { get; init; }
        public string IssueCategory { get; init; } = string.Empty;
        public string? Description { get; init; }
        public string? Priority { get; init; }
        public string Status { get; init; } = string.Empty;
        public DateTime RequestDate { get; init; }
        public string? RequestNumber { get; init; }
        public string? DriverName { get; init; }
    }

    private sealed class AlertIssueRow
    {
        public int Id { get; init; }
        public int VehicleId { get; init; }
        public string? VehicleName { get; init; }
        public string? VehicleRegistration { get; init; }
        public string AlertType { get; init; } = string.Empty;
        public string Severity { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public string? Message { get; init; }
        public DateTime CreatedAt { get; init; }
        public int Repeats { get; init; }
    }

    private sealed class InspectionIssueRow
    {
        public int Id { get; init; }
        public int VehicleId { get; init; }
        public string? VehicleName { get; init; }
        public string? VehicleRegistration { get; init; }
        public DateTime InspectionDate { get; init; }
        public string? InspectedBy { get; init; }
        public string? Comments { get; init; }
    }

    private sealed class PredictionVehicleRow
    {
        public int VehicleId { get; init; }
        public string? VehicleName { get; init; }
        public string? VehicleRegistration { get; init; }
        public decimal CurrentMileage { get; init; }
        public int? Year { get; init; }
        public DateTime? PurchaseDate { get; init; }
        public bool HasTracker { get; init; }
        public bool HasFuelLogs { get; init; }
        public bool HasServiceHistory { get; init; }
        public bool HasOilHistory { get; init; }
    }

    private sealed class ProfileVehicleRow
    {
        public int Id { get; init; }
        public string? Name { get; init; }
        public string? RegistrationNumber { get; init; }
        public string? Make { get; init; }
        public string? Model { get; init; }
        public int? Year { get; init; }
        public string? VehicleCode { get; init; }
        public int Status { get; init; }
        public decimal CurrentMileage { get; init; }
        public decimal? CurrentEngineHours { get; init; }
        public string? BranchName { get; init; }
        public string? DriverName { get; init; }
    }

    private sealed class ProfileCostRow
    {
        public decimal Lifetime { get; init; }
        public decimal Preventive { get; init; }
        public decimal Unplanned { get; init; }
        public decimal Last90Days { get; init; }
    }

    private sealed class WorkflowRow
    {
        public int Id { get; init; }
        public string WorkOrderNumber { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public DateTime? ApprovedAt { get; init; }
        public string? ApprovedBy { get; init; }
        public DateTime? StartDate { get; init; }
        public DateTime? EstimatedCompletionDate { get; init; }
        public decimal? OdometerIn { get; init; }
        public decimal? OdometerOut { get; init; }
        public DateTime? CheckedInAt { get; init; }
        public bool QaRoadTestPassed { get; init; }
        public bool QaInvoiceAttached { get; init; }
        public DateTime? CompletedAt { get; init; }
        public DateTime? ClosedAt { get; init; }
        public decimal VehicleMileage { get; init; }
        public int? RequestId { get; init; }
        public string? RequestNumber { get; init; }
        public string? IssueCategory { get; init; }
        public string? RequestDescription { get; init; }
        public int? ScheduleId { get; init; }
        public string? ScheduleServiceName { get; init; }
        public DateTime? ScheduleDueDate { get; init; }
        public decimal? ScheduleDueMileage { get; init; }
    }

    private sealed class ProgramRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? Description { get; init; }
        public bool AutoDraftWorkOrders { get; init; }
    }

    private sealed class ProgramTaskRow
    {
        public int Id { get; init; }
        public int ProgramId { get; init; }
        public string ServiceTypeName { get; init; } = string.Empty;
        public int? IntervalKm { get; init; }
        public int? IntervalDays { get; init; }
        public int? IntervalEngineHours { get; init; }
        public string Priority { get; init; } = "Medium";
    }

    private sealed class AttachVehicleRow
    {
        public int Id { get; init; }
        public decimal CurrentMileage { get; init; }
        public decimal CurrentEngineHours { get; init; }
    }
}
