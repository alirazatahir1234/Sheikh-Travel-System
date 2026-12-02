using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;
using SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

/// <summary>
/// Work order lifecycle (maintenance design screen 4). Every statement carries <c>TenantId = @TenantId</c>;
/// the work order row is read first with the tenant filter and everything after hangs off that id.
/// Stage moves lock the row (UPDLOCK) so two people cannot move the same work order at once.
/// </summary>
public sealed class WorkOrderLifecycleRepository(IDbConnectionFactory dbFactory, IFileStorageService fileStorage)
    : IWorkOrderLifecycleRepository
{
    private const int VehicleAvailable = 1;
    private const int VehicleOnTrip = 2;
    private const int VehicleMaintenance = 3;

    // ── Read ──────────────────────────────────────────────────────────────────────────────────────

    public async Task<WorkOrderBoardDto?> GetBoardAsync(int tenantId, int workOrderId, CancellationToken ct = default)
    {
        using var connection = dbFactory.CreateConnection();
        var row = await LoadRowAsync(connection, null, tenantId, workOrderId, lockRow: false, ct);
        if (row is null) return null;

        var lines = (await connection.QueryAsync<LineRow>(new CommandDefinition("""
            SELECT i.Id, i.ItemType, i.Description, i.Quantity, i.UnitCost, i.Quantity * i.UnitCost AS Amount,
                   i.PartId, p.PartNumber, i.TechnicianName, i.CreatedAt,
                   (SELECT SUM(pi.StockQuantity) FROM PartInventory pi WHERE pi.PartId = i.PartId AND pi.TenantId = @TenantId) AS StockLeft
            FROM WorkOrderItems i
            LEFT JOIN Parts p ON p.Id = i.PartId AND p.TenantId = @TenantId
            WHERE i.WorkOrderId = @Id AND i.TenantId = @TenantId AND i.IsDeleted = 0
            ORDER BY i.CreatedAt, i.Id
            """, new { TenantId = tenantId, Id = workOrderId }, cancellationToken: ct))).ToList();

        var files = (await connection.QueryAsync<FileRow>(new CommandDefinition("""
            SELECT Id, Kind, FileName, Url, UploadedAt FROM WorkOrderFiles
            WHERE WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0
            ORDER BY UploadedAt
            """, new { TenantId = tenantId, Id = workOrderId }, cancellationToken: ct))).ToList();

        var links = (await connection.QueryAsync<WorkOrderLinkDto>(new CommandDefinition("""
            SELECT Id, LinkType AS Type, RefId, Title, Detail FROM WorkOrderLinks
            WHERE WorkOrderId = @Id AND TenantId = @TenantId
            ORDER BY Id
            """, new { TenantId = tenantId, Id = workOrderId }, cancellationToken: ct))).ToList();

        var trips = await TripsInSlotAsync(connection, null, tenantId, row, ct);

        var activity = (await connection.QueryAsync<WorkOrderActivityDto>(new CommandDefinition("""
            SELECT TOP 100 At, ActorName AS Actor, Action, Detail FROM WorkOrderActivity
            WHERE WorkOrderId = @Id AND TenantId = @TenantId
            ORDER BY At DESC, Id DESC
            """, new { TenantId = tenantId, Id = workOrderId }, cancellationToken: ct))).ToList();

        var facts = Facts(row, lines.Count, files, trips.Count);
        var next = WorkOrderStages.Next(row.Status);
        var missing = next is null ? [] : WorkOrderGateRules.MissingFor(next, facts);
        var labour = lines.Where(l => l.ItemType == "Labour").Sum(l => l.Amount);
        var parts = lines.Where(l => l.ItemType == "Part").Sum(l => l.Amount);
        var hasLines = lines.Count > 0;

        return new WorkOrderBoardDto(
            row.Id, row.WorkOrderNumber, row.Status, row.Priority, row.MaintenanceType,
            row.VehicleId, Plate(row), row.VehicleName, Model(row), row.CurrentMileage,
            row.RequestId, row.RequestNumber, row.ServiceTypeName, row.Notes,
            row.CurrencyCode ?? "",
            row.EstimatedLaborCost, row.EstimatedPartsCost, facts.EstimateTotal,
            hasLines ? labour : row.LaborCost, hasLines ? parts : row.PartsCost,
            hasLines ? labour + parts : row.LaborCost + row.PartsCost,
            row.ApprovalLimit, WorkOrderGateRules.NeedsSecondApproval(facts.EstimateTotal, row.ApprovalLimit),
            row.ApprovedByName, row.ApprovedAt, row.SecondApprovedByName, row.SecondApprovedAt,
            row.WorkshopId, row.WorkshopName, row.TechnicianId, row.TechnicianName,
            row.SlotStart, row.SlotEnd, row.OdometerIn, row.OdometerOut,
            row.WaitingParts, row.TripsAcknowledged, row.RoadTestPassed, row.WorkChecked,
            Steps(row), next, missing, WorkOrderStages.Previous(row.Status),
            WorkOrderStages.IsOpen(row.Status) && !lines.Any(l => l.PartId is not null),
            lines.Select(l => new WorkOrderLineDto(l.Id, l.ItemType, l.Description, l.Quantity, l.UnitCost, l.Amount,
                l.PartId, l.PartNumber, l.StockLeft, l.TechnicianName, l.CreatedAt)).ToList(),
            files.Select(f => new WorkOrderFileDto(f.Id, f.Kind, f.FileName, fileStorage.ResolveReadUrl(f.Url), f.UploadedAt)).ToList(),
            links, trips, activity, row.CreatedAt, row.ClosedAt, row.CancelReason);
    }

    // ── Stage moves ───────────────────────────────────────────────────────────────────────────────

    public Task<StageMoveResult> AdvanceAsync(int tenantId, int workOrderId, int? actorUserId, CancellationToken ct = default)
        => InTransactionAsync(async (c, tx) =>
        {
            var row = await LoadRowAsync(c, tx, tenantId, workOrderId, lockRow: true, ct);
            if (row is null) return StageMoveResult.NotFound;

            var next = WorkOrderStages.Next(row.Status);
            if (next is null)
                return StageMoveResult.Blocked(row.Status, [], $"A {WorkOrderStages.Label(row.Status).ToLowerInvariant()} work order cannot move on.");

            var missing = await MissingForAsync(c, tx, tenantId, row, next, ct);
            if (missing.Count > 0)
                return StageMoveResult.Blocked(row.Status, missing, $"To move to {WorkOrderStages.Label(next)}: {string.Join(" ", missing)}");

            await MoveToAsync(c, tx, tenantId, row, next, ct);
            var actor = await ActorNameAsync(c, tx, tenantId, actorUserId, ct);
            await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor, $"Moved to {WorkOrderStages.Label(next)}", null, ct);
            return StageMoveResult.Done(next);
        }, ct);

    public Task<StageMoveResult> MoveBackAsync(int tenantId, int workOrderId, string? reason, int? actorUserId, CancellationToken ct = default)
        => InTransactionAsync(async (c, tx) =>
        {
            var row = await LoadRowAsync(c, tx, tenantId, workOrderId, lockRow: true, ct);
            if (row is null) return StageMoveResult.NotFound;

            var previous = WorkOrderStages.Previous(row.Status);
            if (previous is null)
                return StageMoveResult.Blocked(row.Status, [], "This work order cannot move back.");

            await c.ExecuteAsync(new CommandDefinition($"""
                UPDATE WorkOrders SET Status = @Stage, UpdatedAt = SYSUTCDATETIME()
                    {(previous == WorkOrderStages.Requested ? ", ApprovedByUserId = NULL, ApprovedByName = NULL, ApprovedAt = NULL, SecondApprovedByUserId = NULL, SecondApprovedByName = NULL, SecondApprovedAt = NULL" : "")}
                    {(row.Status == WorkOrderStages.QaCheck ? ", RoadTestPassed = 0, WorkChecked = 0" : "")}
                WHERE Id = @Id AND TenantId = @TenantId
                """, new { Stage = previous, Id = workOrderId, TenantId = tenantId }, tx, cancellationToken: ct));

            if (row.Status == WorkOrderStages.InShop)
                await ReleaseVehicleAsync(c, tx, tenantId, row.VehicleId, workOrderId, ct);

            var actor = await ActorNameAsync(c, tx, tenantId, actorUserId, ct);
            await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor,
                $"Moved back to {WorkOrderStages.Label(previous)}", Trim(reason, 1000), ct);
            return StageMoveResult.Done(previous);
        }, ct);

    public Task<StageMoveResult> CancelAsync(int tenantId, int workOrderId, string reason, int? actorUserId, CancellationToken ct = default)
        => InTransactionAsync(async (c, tx) =>
        {
            var row = await LoadRowAsync(c, tx, tenantId, workOrderId, lockRow: true, ct);
            if (row is null) return StageMoveResult.NotFound;
            if (!WorkOrderStages.IsOpen(row.Status))
                return StageMoveResult.Blocked(row.Status, [], "This work order is already closed.");

            var partLines = await c.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM WorkOrderItems
                WHERE WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND PartId IS NOT NULL
                """, new { Id = workOrderId, TenantId = tenantId }, tx, cancellationToken: ct));
            if (partLines > 0)
                return StageMoveResult.Blocked(row.Status, [], "Remove the part lines first, so their stock goes back.");

            await c.ExecuteAsync(new CommandDefinition("""
                UPDATE WorkOrders SET Status = N'Cancelled', CancelReason = @Reason, UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id AND TenantId = @TenantId
                """, new { Reason = Trim(reason, 500), Id = workOrderId, TenantId = tenantId }, tx, cancellationToken: ct));

            // The request goes back to Approved, so it can be planned again.
            await c.ExecuteAsync(new CommandDefinition("""
                UPDATE r SET Status = N'Approved', WorkOrderId = NULL, UpdatedAt = SYSUTCDATETIME()
                FROM MaintenanceRequests r
                INNER JOIN WorkOrderLinks l ON l.RefId = r.Id AND l.LinkType = N'Request' AND l.TenantId = @TenantId
                WHERE l.WorkOrderId = @Id AND r.TenantId = @TenantId AND r.Status = N'Converted'
                """, new { Id = workOrderId, TenantId = tenantId }, tx, cancellationToken: ct));

            if (WorkOrderStages.IsInWorkshop(row.Status))
                await ReleaseVehicleAsync(c, tx, tenantId, row.VehicleId, workOrderId, ct);

            var actor = await ActorNameAsync(c, tx, tenantId, actorUserId, ct);
            await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor, "Cancelled", Trim(reason, 1000), ct);
            return StageMoveResult.Done(WorkOrderStages.Cancelled);
        }, ct);

    public Task<StageMoveResult> ApproveAsync(int tenantId, int workOrderId, int? actorUserId, CancellationToken ct = default)
        => InTransactionAsync(async (c, tx) =>
        {
            var row = await LoadRowAsync(c, tx, tenantId, workOrderId, lockRow: true, ct);
            if (row is null) return StageMoveResult.NotFound;
            if (row.Status != WorkOrderStages.Requested)
                return StageMoveResult.Blocked(row.Status, [], "Only a requested work order can be approved.");
            if (actorUserId is null)
                return StageMoveResult.Blocked(row.Status, [], "Sign in to approve.");

            var lineTotal = await LineTotalAsync(c, tx, tenantId, workOrderId, ct);
            var estimate = Estimate(row, lineTotal);
            if (estimate <= 0)
                return StageMoveResult.Blocked(row.Status, ["Add an estimate (labour or parts)."], "Add an estimate before approving.");

            var actor = await ActorNameAsync(c, tx, tenantId, actorUserId, ct);
            if (row.ApprovedByUserId is null)
            {
                await c.ExecuteAsync(new CommandDefinition("""
                    UPDATE WorkOrders SET ApprovedByUserId = @UserId, ApprovedByName = @Name, ApprovedAt = SYSUTCDATETIME(), UpdatedAt = SYSUTCDATETIME()
                    WHERE Id = @Id AND TenantId = @TenantId
                    """, new { UserId = actorUserId, Name = actor, Id = workOrderId, TenantId = tenantId }, tx, cancellationToken: ct));
                await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor, "Approved the estimate",
                    WorkOrderGateRules.Money(estimate, row.CurrencyCode ?? ""), ct);
            }
            else if (WorkOrderGateRules.NeedsSecondApproval(estimate, row.ApprovalLimit) && row.SecondApprovedByUserId is null)
            {
                if (row.ApprovedByUserId == actorUserId)
                    return StageMoveResult.Blocked(row.Status, [], "You gave the first approval: a different person must give the second.");
                await c.ExecuteAsync(new CommandDefinition("""
                    UPDATE WorkOrders SET SecondApprovedByUserId = @UserId, SecondApprovedByName = @Name, SecondApprovedAt = SYSUTCDATETIME(), UpdatedAt = SYSUTCDATETIME()
                    WHERE Id = @Id AND TenantId = @TenantId
                    """, new { UserId = actorUserId, Name = actor, Id = workOrderId, TenantId = tenantId }, tx, cancellationToken: ct));
                await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor, "Gave the second approval",
                    WorkOrderGateRules.Money(estimate, row.CurrencyCode ?? ""), ct);
            }

            var fresh = (await LoadRowAsync(c, tx, tenantId, workOrderId, lockRow: true, ct))!;
            var missing = await MissingForAsync(c, tx, tenantId, fresh, WorkOrderStages.Approved, ct);
            if (missing.Count > 0)
                return StageMoveResult.Blocked(fresh.Status, missing, string.Join(" ", missing));

            await MoveToAsync(c, tx, tenantId, fresh, WorkOrderStages.Approved, ct);
            await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor, "Moved to Approved", null, ct);
            return StageMoveResult.Done(WorkOrderStages.Approved);
        }, ct);

    // ── Edits ─────────────────────────────────────────────────────────────────────────────────────

    public Task<LifecycleWriteResult> SavePlanAsync(int tenantId, int workOrderId, SaveWorkOrderPlanDto p, int? actorUserId, CancellationToken ct = default)
        => InTransactionAsync(async (c, tx) =>
        {
            var row = await LoadRowAsync(c, tx, tenantId, workOrderId, lockRow: true, ct);
            if (row is null) return LifecycleWriteResult.NotFound;

            var problem = WorkOrderEditRules.Problem(row.Status, p);
            if (problem is not null) return LifecycleWriteResult.Refused(problem);

            if (p.WorkshopId is > 0 && !await ExistsAsync(c, tx, "Workshops", p.WorkshopId.Value, tenantId, ct))
                return LifecycleWriteResult.Refused("That workshop was not found.");
            if (p.TechnicianId is > 0 && !await ExistsAsync(c, tx, "Technicians", p.TechnicianId.Value, tenantId, ct))
                return LifecycleWriteResult.Refused("That technician was not found.");

            var slotStart = p.SlotStart?.ToUniversalTime() ?? row.SlotStart;
            var slotEnd = p.SlotEnd?.ToUniversalTime() ?? row.SlotEnd;
            if (slotStart is not null && slotEnd is not null && slotEnd <= slotStart)
                return LifecycleWriteResult.Refused("The slot must end after it starts.");
            var slotChanged = slotStart != row.SlotStart || slotEnd != row.SlotEnd;

            await c.ExecuteAsync(new CommandDefinition("""
                UPDATE WorkOrders SET
                    WorkshopId = COALESCE(@WorkshopId, WorkshopId),
                    TechnicianId = COALESCE(@TechnicianId, TechnicianId),
                    SlotStart = @SlotStart, SlotEnd = @SlotEnd,
                    StartDate = COALESCE(@SlotStart, StartDate),
                    EstimatedCompletionDate = COALESCE(@SlotEnd, EstimatedCompletionDate),
                    OdometerIn = COALESCE(@OdometerIn, OdometerIn),
                    OdometerOut = COALESCE(@OdometerOut, OdometerOut),
                    WaitingParts = COALESCE(@WaitingParts, WaitingParts),
                    TripsAcknowledged = CASE WHEN @SlotChanged = 1 AND @TripsAcknowledged IS NULL THEN 0 ELSE COALESCE(@TripsAcknowledged, TripsAcknowledged) END,
                    EstimatedLaborCost = COALESCE(@EstimateLabour, EstimatedLaborCost),
                    EstimatedPartsCost = COALESCE(@EstimateParts, EstimatedPartsCost),
                    Priority = COALESCE(@Priority, Priority),
                    Notes = COALESCE(@Notes, Notes),
                    RoadTestPassed = COALESCE(@RoadTestPassed, RoadTestPassed),
                    WorkChecked = COALESCE(@WorkChecked, WorkChecked),
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @Id AND TenantId = @TenantId
                """, new
            {
                Id = workOrderId,
                TenantId = tenantId,
                WorkshopId = p.WorkshopId is > 0 ? p.WorkshopId : null,
                TechnicianId = p.TechnicianId is > 0 ? p.TechnicianId : null,
                SlotStart = slotStart,
                SlotEnd = slotEnd,
                p.OdometerIn,
                p.OdometerOut,
                p.WaitingParts,
                SlotChanged = slotChanged,
                p.TripsAcknowledged,
                p.EstimateLabour,
                p.EstimateParts,
                Priority = p.Priority?.Trim(),
                Notes = p.Notes?.Trim(),
                p.RoadTestPassed,
                p.WorkChecked
            }, tx, cancellationToken: ct));

            var actor = await ActorNameAsync(c, tx, tenantId, actorUserId, ct);
            await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor, "Updated the work order", PlanSummary(p), ct);
            return LifecycleWriteResult.Success;
        }, ct);

    public Task<LifecycleWriteResult> AddLineAsync(int tenantId, int workOrderId, AddWorkOrderLineDto line, int? actorUserId, CancellationToken ct = default)
        => InTransactionAsync(async (c, tx) =>
        {
            var row = await LoadRowAsync(c, tx, tenantId, workOrderId, lockRow: true, ct);
            if (row is null) return LifecycleWriteResult.NotFound;
            if (WorkOrderEditRules.LineProblem(row.Status) is { } problem) return LifecycleWriteResult.Refused(problem);

            var createdBy = actorUserId?.ToString() ?? "system";
            string description;
            decimal unitCost;
            int? partUsageId = null;

            if (line.Type == "Part")
            {
                if (line.PartId is not > 0) return LifecycleWriteResult.Refused("Choose a part from stock.");
                if (line.Quantity <= 0 || line.Quantity != Math.Floor(line.Quantity))
                    return LifecycleWriteResult.Refused("A part quantity must be a whole number above zero.");
                var qty = (int)line.Quantity;

                var part = await c.FirstOrNullAsync<(string PartName, string PartNumber, decimal UnitCost, int MinStockLevel)>(
                    new CommandDefinition("""
                        SELECT PartName, PartNumber, UnitCost, MinStockLevel FROM Parts
                        WHERE Id = @PartId AND TenantId = @TenantId AND IsDeleted = 0
                        """, new { line.PartId, TenantId = tenantId }, tx, cancellationToken: ct));
                if (part is null) return LifecycleWriteResult.Refused("That part was not found.");

                var stock = await c.ExecuteScalarAsync<int>(new CommandDefinition("""
                    SELECT ISNULL(SUM(StockQuantity), 0) FROM PartInventory WITH (UPDLOCK)
                    WHERE PartId = @PartId AND TenantId = @TenantId
                    """, new { line.PartId, TenantId = tenantId }, tx, cancellationToken: ct));
                if (stock < qty)
                    return LifecycleWriteResult.Refused($"Only {stock} of {part.Value.PartName} in stock.");

                description = string.IsNullOrWhiteSpace(line.Description) ? part.Value.PartName : line.Description.Trim();
                unitCost = part.Value.UnitCost;

                partUsageId = await c.ExecuteScalarAsync<int>(new CommandDefinition("""
                    INSERT INTO PartUsage (TenantId, VehicleId, WorkOrderId, PartId, Quantity, UnitCost, CreatedBy)
                    VALUES (@TenantId, @VehicleId, @WorkOrderId, @PartId, @Quantity, @UnitCost, @CreatedBy);
                    SELECT CAST(SCOPE_IDENTITY() AS INT);
                    """, new { TenantId = tenantId, row.VehicleId, WorkOrderId = workOrderId, line.PartId, Quantity = qty, UnitCost = unitCost, CreatedBy = createdBy },
                    tx, cancellationToken: ct));

                await ChangeStockAsync(c, tx, tenantId, line.PartId.Value, -qty, ct);
                await c.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO PartStockMovements (TenantId, PartId, MovementType, Quantity, VehicleId, WorkOrderId, Notes, CreatedBy)
                    VALUES (@TenantId, @PartId, N'Issue', @Quantity, @VehicleId, @WorkOrderId, @Notes, @CreatedBy)
                    """, new { TenantId = tenantId, line.PartId, Quantity = qty, row.VehicleId, WorkOrderId = workOrderId,
                        Notes = $"Work order {row.WorkOrderNumber}", CreatedBy = createdBy }, tx, cancellationToken: ct));
            }
            else if (line.Type == "Labour")
            {
                if (string.IsNullOrWhiteSpace(line.Description)) return LifecycleWriteResult.Refused("Describe the labour.");
                if (line.Quantity <= 0) return LifecycleWriteResult.Refused("Hours must be above zero.");
                if (line.UnitCost is null or < 0) return LifecycleWriteResult.Refused("Enter the rate.");
                description = line.Description.Trim();
                unitCost = line.UnitCost.Value;
            }
            else return LifecycleWriteResult.Refused("A line is labour or a part.");

            await c.ExecuteAsync(new CommandDefinition("""
                INSERT INTO WorkOrderItems (TenantId, WorkOrderId, ItemType, Description, Quantity, UnitCost, PartId, CurrencyCode, TechnicianName, PartUsageId, CreatedBy)
                VALUES (@TenantId, @WorkOrderId, @ItemType, @Description, @Quantity, @UnitCost, @PartId, @CurrencyCode, @TechnicianName, @PartUsageId, @CreatedBy)
                """, new
            {
                TenantId = tenantId,
                WorkOrderId = workOrderId,
                ItemType = line.Type,
                Description = Trim(description, 500),
                line.Quantity,
                UnitCost = unitCost,
                PartId = line.Type == "Part" ? line.PartId : null,
                row.CurrencyCode,
                TechnicianName = Trim(line.TechnicianName, 150),
                PartUsageId = partUsageId,
                CreatedBy = createdBy
            }, tx, cancellationToken: ct));

            await RecomputeCostsAsync(c, tx, tenantId, workOrderId, ct);
            var actor = await ActorNameAsync(c, tx, tenantId, actorUserId, ct);
            await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor, line.Type == "Part" ? "Added a part" : "Added labour",
                $"{description} × {line.Quantity:0.##} · {WorkOrderGateRules.Money(unitCost * line.Quantity, row.CurrencyCode ?? "")}", ct);
            return LifecycleWriteResult.Success;
        }, ct);

    public Task<LifecycleWriteResult> RemoveLineAsync(int tenantId, int workOrderId, int lineId, int? actorUserId, CancellationToken ct = default)
        => InTransactionAsync(async (c, tx) =>
        {
            var row = await LoadRowAsync(c, tx, tenantId, workOrderId, lockRow: true, ct);
            if (row is null) return LifecycleWriteResult.NotFound;
            if (WorkOrderEditRules.LineProblem(row.Status) is { } problem) return LifecycleWriteResult.Refused(problem);

            var item = await c.FirstOrNullAsync<(int Id, string Description, decimal Quantity, int? PartId, int? PartUsageId)>(
                new CommandDefinition("""
                    SELECT Id, Description, Quantity, PartId, PartUsageId FROM WorkOrderItems
                    WHERE Id = @LineId AND WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0
                    """, new { LineId = lineId, Id = workOrderId, TenantId = tenantId }, tx, cancellationToken: ct));
            if (item is null) return LifecycleWriteResult.NotFound;

            await c.ExecuteAsync(new CommandDefinition(
                "UPDATE WorkOrderItems SET IsDeleted = 1 WHERE Id = @LineId AND TenantId = @TenantId",
                new { LineId = lineId, TenantId = tenantId }, tx, cancellationToken: ct));

            if (item.Value.PartId is int partId)
            {
                var qty = (int)item.Value.Quantity;
                await ChangeStockAsync(c, tx, tenantId, partId, qty, ct);
                if (item.Value.PartUsageId is int usageId)
                    await c.ExecuteAsync(new CommandDefinition(
                        "DELETE FROM PartUsage WHERE Id = @UsageId AND TenantId = @TenantId",
                        new { UsageId = usageId, TenantId = tenantId }, tx, cancellationToken: ct));
                await c.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO PartStockMovements (TenantId, PartId, MovementType, Quantity, VehicleId, WorkOrderId, Notes, CreatedBy)
                    VALUES (@TenantId, @PartId, N'Return', @Quantity, @VehicleId, @WorkOrderId, @Notes, @CreatedBy)
                    """, new { TenantId = tenantId, PartId = partId, Quantity = qty, row.VehicleId, WorkOrderId = workOrderId,
                        Notes = $"Removed from work order {row.WorkOrderNumber}", CreatedBy = actorUserId?.ToString() ?? "system" },
                    tx, cancellationToken: ct));
            }

            await RecomputeCostsAsync(c, tx, tenantId, workOrderId, ct);
            var actor = await ActorNameAsync(c, tx, tenantId, actorUserId, ct);
            await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor, "Removed a line", item.Value.Description, ct);
            return LifecycleWriteResult.Success;
        }, ct);

    public async Task<LifecycleWriteResult> AddFileAsync(int tenantId, int workOrderId, string kind, Stream content, string fileName,
        string contentType, int? actorUserId, CancellationToken ct = default)
    {
        using (var check = dbFactory.CreateConnection())
        {
            var row = await LoadRowAsync(check, null, tenantId, workOrderId, lockRow: false, ct);
            if (row is null) return LifecycleWriteResult.NotFound;
            if (!WorkOrderStages.IsOpen(row.Status)) return LifecycleWriteResult.Refused("This work order is closed and can no longer change.");
        }

        var stored = await fileStorage.SaveAsync(content, fileName, contentType, $"maintenance/work-orders/{tenantId}/{workOrderId}", ct);

        return await InTransactionAsync(async (c, tx) =>
        {
            await c.ExecuteAsync(new CommandDefinition("""
                INSERT INTO WorkOrderFiles (TenantId, WorkOrderId, Kind, FileName, Url, UploadedBy)
                VALUES (@TenantId, @WorkOrderId, @Kind, @FileName, @Url, @UploadedBy)
                """, new { TenantId = tenantId, WorkOrderId = workOrderId, Kind = kind, FileName = Trim(fileName, 260), Url = stored.StorageKey,
                    UploadedBy = actorUserId?.ToString() ?? "system" }, tx, cancellationToken: ct));
            var actor = await ActorNameAsync(c, tx, tenantId, actorUserId, ct);
            await ActivityAsync(c, tx, tenantId, workOrderId, actorUserId, actor,
                kind == "Invoice" ? "Attached the invoice" : kind == "CheckIn" ? "Added a check-in photo" : "Attached a file", fileName, ct);
            return LifecycleWriteResult.Success;
        }, ct);
    }

    // ── Moving into a stage ───────────────────────────────────────────────────────────────────────

    private async Task MoveToAsync(IDbConnection c, IDbTransaction tx, int tenantId, WorkOrderRow row, string stage, CancellationToken ct)
    {
        var stampColumn = stage switch
        {
            WorkOrderStages.Scheduled => "ScheduledAt",
            WorkOrderStages.InShop => "InShopAt",
            WorkOrderStages.QaCheck => "QaAt",
            WorkOrderStages.Closed => "ClosedAt",
            _ => null
        };
        await c.ExecuteAsync(new CommandDefinition($"""
            UPDATE WorkOrders SET Status = @Stage, UpdatedAt = SYSUTCDATETIME()
                {(stampColumn is null ? "" : $", {stampColumn} = SYSUTCDATETIME()")}
                {(stage == WorkOrderStages.Closed ? ", CompletedAt = SYSUTCDATETIME()" : "")}
            WHERE Id = @Id AND TenantId = @TenantId
            """, new { Stage = stage, row.Id, TenantId = tenantId }, tx, cancellationToken: ct));

        if (stage == WorkOrderStages.InShop)
        {
            // Blocked for new assignments while it is at the workshop (Available / OnTrip → Maintenance).
            await c.ExecuteAsync(new CommandDefinition("""
                UPDATE Vehicles SET Status = @Maintenance, UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @VehicleId AND TenantId = @TenantId AND Status IN (@Available, @OnTrip)
                """, new { Maintenance = VehicleMaintenance, Available = VehicleAvailable, OnTrip = VehicleOnTrip, row.VehicleId, TenantId = tenantId },
                tx, cancellationToken: ct));
        }

        if (stage == WorkOrderStages.Closed)
            await CloseLoopAsync(c, tx, tenantId, row, ct);
    }

    /// <summary>
    /// Closing completes the loop: linked requests are completed, every linked preventive task restarts from
    /// the close date and odometer out, the vehicle's odometer catches up, and the vehicle is free again.
    /// </summary>
    private async Task CloseLoopAsync(IDbConnection c, IDbTransaction tx, int tenantId, WorkOrderRow row, CancellationToken ct)
    {
        var closedAt = DateTime.UtcNow;
        var odometerOut = row.OdometerOut ?? row.CurrentMileage;

        await c.ExecuteAsync(new CommandDefinition("""
            UPDATE r SET Status = N'Completed', CompletedAt = SYSUTCDATETIME(), UpdatedAt = SYSUTCDATETIME()
            FROM MaintenanceRequests r
            WHERE r.TenantId = @TenantId AND r.IsDeleted = 0
              AND (r.Id = @RequestId OR r.Id IN (SELECT l.RefId FROM WorkOrderLinks l WHERE l.WorkOrderId = @Id AND l.TenantId = @TenantId AND l.LinkType = N'Request'))
            """, new { TenantId = tenantId, row.RequestId, row.Id }, tx, cancellationToken: ct));

        await c.ExecuteAsync(new CommandDefinition("""
            UPDATE i SET DefectsResolvedAt = SYSUTCDATETIME()
            FROM Inspections i
            WHERE i.TenantId = @TenantId AND i.DefectsResolvedAt IS NULL
              AND i.Id IN (SELECT l.RefId FROM WorkOrderLinks l WHERE l.WorkOrderId = @Id AND l.TenantId = @TenantId AND l.LinkType = N'Inspection')
            """, new { TenantId = tenantId, row.Id }, tx, cancellationToken: ct));

        if (row.OdometerOut is > 0)
            await c.ExecuteAsync(new CommandDefinition("""
                UPDATE Vehicles SET CurrentMileage = @Odometer, UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @VehicleId AND TenantId = @TenantId AND CurrentMileage < @Odometer
                """, new { Odometer = row.OdometerOut, row.VehicleId, TenantId = tenantId }, tx, cancellationToken: ct));

        var engineHours = await c.ExecuteScalarAsync<decimal?>(new CommandDefinition(
            "SELECT CurrentEngineHours FROM Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId",
            new { row.VehicleId, TenantId = tenantId }, tx, cancellationToken: ct));

        var tasks = await c.QueryAsync<ScheduleResetRow>(new CommandDefinition("""
            SELECT s.Id, s.ServiceTypeName, s.IntervalType, s.IntervalValue, s.EveryKm, s.EveryMonths, s.EveryEngineHours
            FROM VehicleMaintenanceSchedules s
            WHERE s.TenantId = @TenantId AND s.VehicleId = @VehicleId AND s.IsDeleted = 0
              AND (s.Id = @ScheduleId OR s.Id IN (SELECT l.RefId FROM WorkOrderLinks l WHERE l.WorkOrderId = @Id AND l.TenantId = @TenantId AND l.LinkType = N'Schedule'))
            """, new { TenantId = tenantId, row.VehicleId, row.ScheduleId, row.Id }, tx, cancellationToken: ct));

        foreach (var t in tasks)
        {
            var interval = ScheduleInterval(t);
            var due = ServiceTaskRules.NextDue(interval, closedAt, odometerOut, engineHours);
            await c.ExecuteAsync(new CommandDefinition("""
                UPDATE VehicleMaintenanceSchedules SET
                    LastServiceDate = @At, LastServiceMileage = @Km, LastServiceEngineHours = @Hours,
                    NextDueDate = @NextDate, NextDueMileage = @NextKm, NextDueEngineHours = @NextHours,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Id = @ScheduleId AND TenantId = @TenantId
                """, new { At = closedAt, Km = odometerOut, Hours = engineHours, NextDate = due.Date, NextKm = due.Km, NextHours = due.EngineHours,
                    ScheduleId = t.Id, TenantId = tenantId }, tx, cancellationToken: ct));

            // The rule-based oil prediction reads the vehicle's oil markers.
            if (t.ServiceTypeName.Contains("oil", StringComparison.OrdinalIgnoreCase))
                await c.ExecuteAsync(new CommandDefinition("""
                    UPDATE Vehicles SET LastOilChangeDate = @At, LastOilChangeMileage = @Km, UpdatedAt = SYSUTCDATETIME()
                    WHERE Id = @VehicleId AND TenantId = @TenantId
                    """, new { At = closedAt, Km = odometerOut, row.VehicleId, TenantId = tenantId }, tx, cancellationToken: ct));

            await c.ExecuteAsync(new CommandDefinition("""
                UPDATE MaintenanceAlerts SET IsDismissed = 1
                WHERE TenantId = @TenantId AND ReferenceType = N'Schedule' AND ReferenceId = @ScheduleId AND IsDismissed = 0
                """, new { TenantId = tenantId, ScheduleId = t.Id }, tx, cancellationToken: ct));
        }

        await ReleaseVehicleAsync(c, tx, tenantId, row.VehicleId, row.Id, ct);
        await MaintenanceAlertHelper.InsertAlertAsync(c, tenantId, row.VehicleId, "WorkOrderCompleted", "Info",
            $"Work order {row.WorkOrderNumber} closed", $"{Plate(row)} is back in service.", "WorkOrder", row.Id, ct, tx);
    }

    /// <summary>The vehicle leaves Maintenance when no other work order still holds it in the workshop.</summary>
    private static async Task ReleaseVehicleAsync(IDbConnection c, IDbTransaction tx, int tenantId, int vehicleId, int workOrderId, CancellationToken ct)
    {
        await c.ExecuteAsync(new CommandDefinition($"""
            UPDATE Vehicles SET Status = @Available, UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @VehicleId AND TenantId = @TenantId AND Status = @Maintenance
              AND NOT EXISTS (
                  SELECT 1 FROM WorkOrders wo
                  WHERE wo.VehicleId = @VehicleId AND wo.TenantId = @TenantId AND wo.IsDeleted = 0
                    AND wo.Id <> @WorkOrderId AND wo.Status IN ({WorkOrderStages.SqlInWorkshop}))
            """, new { Available = VehicleAvailable, Maintenance = VehicleMaintenance, VehicleId = vehicleId, TenantId = tenantId, WorkOrderId = workOrderId },
            tx, cancellationToken: ct));
    }

    // ── Gate facts ────────────────────────────────────────────────────────────────────────────────

    private async Task<IReadOnlyList<string>> MissingForAsync(IDbConnection c, IDbTransaction tx, int tenantId, WorkOrderRow row, string target, CancellationToken ct)
    {
        var counts = await c.QuerySingleAsync<(int Lines, decimal LineTotal, int CheckIn, int Invoice)>(new CommandDefinition("""
            SELECT
                (SELECT COUNT(*) FROM WorkOrderItems WHERE WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0),
                (SELECT ISNULL(SUM(Quantity * UnitCost), 0) FROM WorkOrderItems WHERE WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0),
                (SELECT COUNT(*) FROM WorkOrderFiles WHERE WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND Kind = N'CheckIn'),
                (SELECT COUNT(*) FROM WorkOrderFiles WHERE WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND Kind = N'Invoice')
            """, new { row.Id, TenantId = tenantId }, tx, cancellationToken: ct));
        var trips = target == WorkOrderStages.Scheduled ? (await TripsInSlotAsync(c, tx, tenantId, row, ct)).Count : 0;
        var facts = new WorkOrderGateFacts(row.CurrencyCode ?? "", Estimate(row, counts.LineTotal), row.ApprovedByName ?? row.ApprovedByUserId?.ToString(),
            row.SecondApprovedByName ?? row.SecondApprovedByUserId?.ToString(), row.ApprovalLimit, row.WorkshopId, row.SlotStart, row.SlotEnd,
            trips, row.TripsAcknowledged, row.TechnicianId, row.OdometerIn, counts.CheckIn, counts.Lines, row.OdometerOut,
            row.WaitingParts, row.RoadTestPassed, row.WorkChecked, counts.Invoice);
        return WorkOrderGateRules.MissingFor(target, facts);
    }

    private static WorkOrderGateFacts Facts(WorkOrderRow row, int lineCount, IReadOnlyList<FileRow> files, int tripsInSlot)
        => new(row.CurrencyCode ?? "", Estimate(row, row.LineTotal), row.ApprovedByName ?? row.ApprovedByUserId?.ToString(),
            row.SecondApprovedByName ?? row.SecondApprovedByUserId?.ToString(), row.ApprovalLimit, row.WorkshopId, row.SlotStart, row.SlotEnd,
            tripsInSlot, row.TripsAcknowledged, row.TechnicianId, row.OdometerIn, files.Count(f => f.Kind == "CheckIn"), lineCount, row.OdometerOut,
            row.WaitingParts, row.RoadTestPassed, row.WorkChecked, files.Count(f => f.Kind == "Invoice"));

    /// <summary>The typed estimate; when none was typed, the lines posted so far.</summary>
    private static decimal Estimate(WorkOrderRow row, decimal lineTotal)
    {
        var typed = row.EstimatedLaborCost + row.EstimatedPartsCost;
        return typed > 0 ? typed : lineTotal;
    }

    private static async Task<List<AffectedTripDto>> TripsInSlotAsync(IDbConnection c, IDbTransaction? tx, int tenantId, WorkOrderRow row, CancellationToken ct)
    {
        if (row.SlotStart is null || row.SlotEnd is null) return [];
        var trips = await c.QueryAsync<AffectedTripDto>(new CommandDefinition($"""
            SELECT t.Id AS TripId, t.TripNumber, t.TripName, t.PlannedStart, t.PlannedEnd, d.FullName AS DriverName
            FROM Trips t
            LEFT JOIN Drivers d ON d.Id = t.DriverId AND d.TenantId = @TenantId
            WHERE t.TenantId = @TenantId AND t.VehicleId = @VehicleId AND t.IsDeleted = 0
              AND t.Status NOT IN ({MaintenanceLifecycleSql.TripDone})
              AND t.PlannedStart < @SlotEnd
              AND COALESCE(t.PlannedEnd, DATEADD(HOUR, 1, t.PlannedStart)) > @SlotStart
            ORDER BY t.PlannedStart
            """, new { TenantId = tenantId, row.VehicleId, row.SlotStart, row.SlotEnd }, tx, cancellationToken: ct));
        return trips.ToList();
    }

    private static IReadOnlyList<WorkOrderStageStepDto> Steps(WorkOrderRow row)
    {
        var current = row.Status == WorkOrderStages.Cancelled ? -1 : WorkOrderStages.IndexOf(row.Status);
        DateTime? At(string stage) => stage switch
        {
            WorkOrderStages.Requested => row.CreatedAt,
            WorkOrderStages.Approved => row.SecondApprovedAt ?? row.ApprovedAt,
            WorkOrderStages.Scheduled => row.ScheduledAt,
            WorkOrderStages.InShop => row.InShopAt,
            WorkOrderStages.QaCheck => row.QaAt,
            WorkOrderStages.Closed => row.ClosedAt,
            _ => null
        };
        return WorkOrderStages.Flow.Select((s, i) => new WorkOrderStageStepDto(
            s, WorkOrderStages.Label(s),
            i < current || (i == current && s == WorkOrderStages.Closed) ? "Done" : i == current ? "Current" : "Next",
            i <= current ? At(s) : null)).ToList();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────────────────────────

    private static async Task<WorkOrderRow?> LoadRowAsync(IDbConnection c, IDbTransaction? tx, int tenantId, int id, bool lockRow, CancellationToken ct)
        => await c.QuerySingleOrDefaultAsync<WorkOrderRow>(new CommandDefinition($"""
            SELECT wo.Id, wo.WorkOrderNumber, wo.Status, wo.Priority, wo.MaintenanceType, wo.VehicleId,
                   v.Name AS VehicleName, v.RegistrationNumber, v.Make, v.Model, v.Year, v.CurrentMileage,
                   wo.RequestId, r.RequestNumber, wo.ScheduleId, wo.ServiceTypeName, wo.Notes, wo.CurrencyCode,
                   wo.EstimatedLaborCost, wo.EstimatedPartsCost, wo.LaborCost, wo.PartsCost,
                   (SELECT ISNULL(SUM(i.Quantity * i.UnitCost), 0) FROM WorkOrderItems i WHERE i.WorkOrderId = wo.Id AND i.TenantId = @TenantId AND i.IsDeleted = 0) AS LineTotal,
                   ms.ApprovalLimit,
                   wo.ApprovedByUserId, wo.ApprovedByName, wo.ApprovedAt,
                   wo.SecondApprovedByUserId, wo.SecondApprovedByName, wo.SecondApprovedAt,
                   wo.WorkshopId, w.Name AS WorkshopName, wo.TechnicianId, t.FullName AS TechnicianName,
                   wo.SlotStart, wo.SlotEnd, wo.OdometerIn, wo.OdometerOut,
                   wo.WaitingParts, wo.TripsAcknowledged, wo.RoadTestPassed, wo.WorkChecked,
                   wo.CreatedAt, wo.ScheduledAt, wo.InShopAt, wo.QaAt, wo.ClosedAt, wo.CancelReason
            FROM WorkOrders wo {(lockRow ? "WITH (UPDLOCK, ROWLOCK)" : "")}
            INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId
            LEFT JOIN MaintenanceRequests r ON r.Id = wo.RequestId AND r.TenantId = @TenantId
            LEFT JOIN Workshops w ON w.Id = wo.WorkshopId AND w.TenantId = @TenantId
            LEFT JOIN Technicians t ON t.Id = wo.TechnicianId AND t.TenantId = @TenantId
            LEFT JOIN MaintenanceSettings ms ON ms.TenantId = @TenantId
            WHERE wo.Id = @Id AND wo.TenantId = @TenantId AND wo.IsDeleted = 0
            """, new { Id = id, TenantId = tenantId }, tx, cancellationToken: ct));

    private static async Task<decimal> LineTotalAsync(IDbConnection c, IDbTransaction tx, int tenantId, int id, CancellationToken ct)
        => await c.ExecuteScalarAsync<decimal>(new CommandDefinition("""
            SELECT ISNULL(SUM(Quantity * UnitCost), 0) FROM WorkOrderItems WHERE WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0
            """, new { Id = id, TenantId = tenantId }, tx, cancellationToken: ct));

    /// <summary>Work order costs follow its lines. Old work orders without lines keep their typed costs.</summary>
    private static Task RecomputeCostsAsync(IDbConnection c, IDbTransaction tx, int tenantId, int id, CancellationToken ct)
        => c.ExecuteAsync(new CommandDefinition("""
            UPDATE WorkOrders SET
                LaborCost = ISNULL((SELECT SUM(Quantity * UnitCost) FROM WorkOrderItems WHERE WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND ItemType = N'Labour'), 0),
                PartsCost = ISNULL((SELECT SUM(Quantity * UnitCost) FROM WorkOrderItems WHERE WorkOrderId = @Id AND TenantId = @TenantId AND IsDeleted = 0 AND ItemType = N'Part'), 0),
                UpdatedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND TenantId = @TenantId
            """, new { Id = id, TenantId = tenantId }, tx, cancellationToken: ct));

    /// <summary>Takes stock out (negative) from the oldest rows first, or puts it back (positive) on the first row.</summary>
    private static async Task ChangeStockAsync(IDbConnection c, IDbTransaction tx, int tenantId, int partId, int delta, CancellationToken ct)
    {
        if (delta > 0)
        {
            var updated = await c.ExecuteAsync(new CommandDefinition("""
                UPDATE PartInventory SET StockQuantity = StockQuantity + @Qty, UpdatedAt = SYSUTCDATETIME()
                WHERE Id = (SELECT TOP 1 Id FROM PartInventory WHERE PartId = @PartId AND TenantId = @TenantId ORDER BY Id)
                """, new { Qty = delta, PartId = partId, TenantId = tenantId }, tx, cancellationToken: ct));
            if (updated == 0)
                await c.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO PartInventory (TenantId, PartId, StockQuantity) VALUES (@TenantId, @PartId, @Qty)",
                    new { TenantId = tenantId, PartId = partId, Qty = delta }, tx, cancellationToken: ct));
            return;
        }

        var remaining = -delta;
        var rows = await c.QueryAsync<(int Id, int StockQuantity)>(new CommandDefinition("""
            SELECT Id, StockQuantity FROM PartInventory WITH (UPDLOCK)
            WHERE PartId = @PartId AND TenantId = @TenantId AND StockQuantity > 0 ORDER BY Id
            """, new { PartId = partId, TenantId = tenantId }, tx, cancellationToken: ct));
        foreach (var r in rows)
        {
            if (remaining <= 0) break;
            var take = Math.Min(remaining, r.StockQuantity);
            await c.ExecuteAsync(new CommandDefinition(
                "UPDATE PartInventory SET StockQuantity = StockQuantity - @Take, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND TenantId = @TenantId",
                new { Take = take, r.Id, TenantId = tenantId }, tx, cancellationToken: ct));
            remaining -= take;
        }
        if (remaining > 0) throw new InvalidOperationException("Stock changed while the part was being added.");
    }

    private static async Task<bool> ExistsAsync(IDbConnection c, IDbTransaction tx, string table, int id, int tenantId, CancellationToken ct)
        => await c.ExecuteScalarAsync<int?>(new CommandDefinition(
            $"SELECT 1 FROM {table} WHERE Id = @Id AND TenantId = @TenantId AND IsDeleted = 0",
            new { Id = id, TenantId = tenantId }, tx, cancellationToken: ct)) is not null;

    private static async Task<string> ActorNameAsync(IDbConnection c, IDbTransaction tx, int tenantId, int? userId, CancellationToken ct)
    {
        if (userId is null) return "System";
        var name = await c.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT FullName FROM Users WHERE Id = @UserId AND TenantId = @TenantId",
            new { UserId = userId, TenantId = tenantId }, tx, cancellationToken: ct));
        return string.IsNullOrWhiteSpace(name) ? $"User {userId}" : name.Trim();
    }

    private static Task ActivityAsync(IDbConnection c, IDbTransaction tx, int tenantId, int workOrderId, int? userId, string actor, string action, string? detail, CancellationToken ct)
        => c.ExecuteAsync(new CommandDefinition("""
            INSERT INTO WorkOrderActivity (TenantId, WorkOrderId, ActorUserId, ActorName, Action, Detail)
            VALUES (@TenantId, @WorkOrderId, @UserId, @Actor, @Action, @Detail)
            """, new { TenantId = tenantId, WorkOrderId = workOrderId, UserId = userId, Actor = Trim(actor, 150), Action = Trim(action, 60), Detail = Trim(detail, 1000) },
            tx, cancellationToken: ct));

    private async Task<T> InTransactionAsync<T>(Func<IDbConnection, IDbTransaction, Task<T>> work, CancellationToken ct)
    {
        using var connection = dbFactory.CreateConnection();
        DriverAssignmentOps.OpenConnection(connection);
        using var tx = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            var result = await work(connection, tx);
            tx.Commit();
            return result;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    internal static ServiceInterval ScheduleInterval(ScheduleResetRow t) =>
        t.EveryKm is > 0 || t.EveryMonths is > 0 || t.EveryEngineHours is > 0
            ? new ServiceInterval(t.EveryKm, t.EveryMonths, t.EveryEngineHours)
            : ServiceInterval.FromLegacy(t.IntervalType, t.IntervalValue);

    private static string Plate(WorkOrderRow r) =>
        !string.IsNullOrWhiteSpace(r.RegistrationNumber) ? r.RegistrationNumber!.Trim() : r.VehicleName ?? $"Vehicle {r.VehicleId}";

    private static string? Model(WorkOrderRow r)
    {
        var parts = new[] { r.Make, r.Model, r.Year?.ToString() }.Where(s => !string.IsNullOrWhiteSpace(s));
        var text = string.Join(" ", parts);
        return text.Length == 0 ? null : text;
    }

    private static string? PlanSummary(SaveWorkOrderPlanDto p)
    {
        var bits = new List<string>();
        if (p.WorkshopId is not null) bits.Add("workshop");
        if (p.TechnicianId is not null) bits.Add("technician");
        if (p.SlotStart is not null || p.SlotEnd is not null) bits.Add("slot");
        if (p.OdometerIn is not null) bits.Add($"odometer in {p.OdometerIn:#,0} km");
        if (p.OdometerOut is not null) bits.Add($"odometer out {p.OdometerOut:#,0} km");
        if (p.WaitingParts is not null) bits.Add(p.WaitingParts.Value ? "waiting for parts" : "parts arrived");
        if (p.TripsAcknowledged is true) bits.Add("trips confirmed");
        if (p.EstimateLabour is not null || p.EstimateParts is not null) bits.Add("estimate");
        if (p.RoadTestPassed is not null) bits.Add(p.RoadTestPassed.Value ? "road test passed" : "road test not passed");
        if (p.WorkChecked is not null) bits.Add(p.WorkChecked.Value ? "work checked" : "work not checked");
        if (p.Priority is not null) bits.Add($"priority {p.Priority}");
        if (p.Notes is not null) bits.Add("notes");
        return bits.Count == 0 ? null : string.Join(", ", bits);
    }

    private static string? Trim(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length <= max ? t : t[..max];
    }

    // ── Rows ──────────────────────────────────────────────────────────────────────────────────────

    private sealed class WorkOrderRow
    {
        public int Id { get; init; }
        public string WorkOrderNumber { get; init; } = "";
        public string Status { get; init; } = "";
        public string? Priority { get; init; }
        public string? MaintenanceType { get; init; }
        public int VehicleId { get; init; }
        public string? VehicleName { get; init; }
        public string? RegistrationNumber { get; init; }
        public string? Make { get; init; }
        public string? Model { get; init; }
        public int? Year { get; init; }
        public decimal CurrentMileage { get; init; }
        public int? RequestId { get; init; }
        public string? RequestNumber { get; init; }
        public int? ScheduleId { get; init; }
        public string? ServiceTypeName { get; init; }
        public string? Notes { get; init; }
        public string? CurrencyCode { get; init; }
        public decimal EstimatedLaborCost { get; init; }
        public decimal EstimatedPartsCost { get; init; }
        public decimal LaborCost { get; init; }
        public decimal PartsCost { get; init; }
        public decimal LineTotal { get; init; }
        public decimal? ApprovalLimit { get; init; }
        public int? ApprovedByUserId { get; init; }
        public string? ApprovedByName { get; init; }
        public DateTime? ApprovedAt { get; init; }
        public int? SecondApprovedByUserId { get; init; }
        public string? SecondApprovedByName { get; init; }
        public DateTime? SecondApprovedAt { get; init; }
        public int? WorkshopId { get; init; }
        public string? WorkshopName { get; init; }
        public int? TechnicianId { get; init; }
        public string? TechnicianName { get; init; }
        public DateTime? SlotStart { get; init; }
        public DateTime? SlotEnd { get; init; }
        public decimal? OdometerIn { get; init; }
        public decimal? OdometerOut { get; init; }
        public bool WaitingParts { get; init; }
        public bool TripsAcknowledged { get; init; }
        public bool RoadTestPassed { get; init; }
        public bool WorkChecked { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? ScheduledAt { get; init; }
        public DateTime? InShopAt { get; init; }
        public DateTime? QaAt { get; init; }
        public DateTime? ClosedAt { get; init; }
        public string? CancelReason { get; init; }
    }

    private sealed class LineRow
    {
        public int Id { get; init; }
        public string ItemType { get; init; } = "";
        public string Description { get; init; } = "";
        public decimal Quantity { get; init; }
        public decimal UnitCost { get; init; }
        public decimal Amount { get; init; }
        public int? PartId { get; init; }
        public string? PartNumber { get; init; }
        public string? TechnicianName { get; init; }
        public DateTime CreatedAt { get; init; }
        public int? StockLeft { get; init; }
    }

    private sealed class FileRow
    {
        public int Id { get; init; }
        public string Kind { get; init; } = "";
        public string FileName { get; init; } = "";
        public string Url { get; init; } = "";
        public DateTime UploadedAt { get; init; }
    }

    internal sealed class ScheduleResetRow
    {
        public int Id { get; init; }
        public string ServiceTypeName { get; init; } = "";
        public string IntervalType { get; init; } = "";
        public int IntervalValue { get; init; }
        public decimal? EveryKm { get; init; }
        public int? EveryMonths { get; init; }
        public decimal? EveryEngineHours { get; init; }
    }
}
