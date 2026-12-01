using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.MaintenanceModule;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

/// <summary>
/// SG-25: shared work-order lifecycle plumbing for MaintenanceModuleRepository (status changes) and
/// MaintenanceWorkflowRepository (check-in/out, approval). Every statement is scoped to @TenantId.
/// </summary>
internal static class WorkOrderGateSql
{
    public const string SnapshotSelect = """
        SELECT wo.Status, wo.WorkshopId, wo.StartDate, wo.ApprovedAt, wo.OdometerIn, wo.OdometerOut,
               wo.LaborCost, wo.PartsCost,
               (SELECT COUNT(*) FROM WorkOrderItems i WHERE i.WorkOrderId = wo.Id AND i.TenantId = @TenantId AND i.IsDeleted = 0)
             + (SELECT COUNT(*) FROM PartUsage pu WHERE pu.WorkOrderId = wo.Id AND pu.TenantId = @TenantId) AS LineCount,
               wo.QaRoadTestPassed, wo.QaInvoiceAttached
        FROM WorkOrders wo
        WHERE wo.Id = @Id AND wo.TenantId = @TenantId AND wo.IsDeleted = 0
        """;

    public static async Task<WorkOrderGateSnapshot?> LoadSnapshotAsync(
        IDbConnection connection, int tenantId, int workOrderId, CancellationToken ct, IDbTransaction? transaction = null)
        => await connection.QuerySingleOrDefaultAsync<WorkOrderGateSnapshot>(new CommandDefinition(
            SnapshotSelect, new { Id = workOrderId, TenantId = tenantId }, transaction, cancellationToken: ct));

    /// <summary>Throws a 409 listing what is still missing before the work order may enter <paramref name="target"/>.</summary>
    public static async Task EnsureCanEnterAsync(
        IDbConnection connection, int tenantId, int workOrderId, string target, CancellationToken ct)
    {
        var snapshot = await LoadSnapshotAsync(connection, tenantId, workOrderId, ct)
            ?? throw new NotFoundException("WorkOrder", workOrderId);
        if (string.Equals(snapshot.Status, target, StringComparison.OrdinalIgnoreCase)) return;

        var missing = WorkOrderLifecycle.MissingFor(snapshot, target);
        if (missing.Count > 0)
            throw new ConflictException($"Before moving to {target}: {string.Join("; ", missing)}.");
    }

    /// <summary>
    /// After a work order is completed: move the vehicle odometer forward to odometer-out and reset
    /// every PM schedule this work satisfied (the linked schedule, schedules of the same program task,
    /// and active schedules on the vehicle whose service name matches a service item on the order).
    /// </summary>
    public static async Task ApplyCompletionAsync(IDbConnection connection, int tenantId, int workOrderId, CancellationToken ct)
    {
        var wo = await connection.QuerySingleOrDefaultAsync<CompletedWorkOrderRow>(new CommandDefinition("""
            SELECT wo.VehicleId, wo.OdometerOut, ISNULL(wo.CompletedAt, GETUTCDATE()) AS CompletedAt,
                   wo.ScheduleId, wo.ServiceTypeName, v.CurrentEngineHours
            FROM WorkOrders wo
            INNER JOIN Vehicles v ON v.Id = wo.VehicleId AND v.TenantId = @TenantId
            WHERE wo.Id = @Id AND wo.TenantId = @TenantId AND wo.IsDeleted = 0
            """, new { Id = workOrderId, TenantId = tenantId }, cancellationToken: ct));
        if (wo is null) return;

        if (wo.OdometerOut is > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE Vehicles SET CurrentMileage = @Odometer, UpdatedAt = GETUTCDATE()
                WHERE Id = @VehicleId AND TenantId = @TenantId AND (CurrentMileage IS NULL OR CurrentMileage < @Odometer)
                """, new { Odometer = wo.OdometerOut, wo.VehicleId, TenantId = tenantId }, cancellationToken: ct));
        }

        var schedules = (await connection.QueryAsync<ScheduleRow>(new CommandDefinition("""
            SELECT s.Id, s.ServiceTypeName, s.IntervalType, s.IntervalValue, s.ProgramTaskId
            FROM VehicleMaintenanceSchedules s
            WHERE s.VehicleId = @VehicleId AND s.TenantId = @TenantId AND s.IsDeleted = 0 AND s.IsActive = 1
            """, new { wo.VehicleId, TenantId = tenantId }, cancellationToken: ct))).ToList();

        var serviceNames = SplitServiceNames(wo.ServiceTypeName);
        var linkedTask = schedules.FirstOrDefault(s => s.Id == wo.ScheduleId)?.ProgramTaskId;
        var toReset = schedules.Where(s =>
                s.Id == wo.ScheduleId
                || (linkedTask.HasValue && s.ProgramTaskId == linkedTask)
                || serviceNames.Contains(s.ServiceTypeName.Trim()))
            .ToList();

        foreach (var s in toReset)
        {
            var (nextMileage, nextHours, nextDate) = MaintenanceScheduleHelper.RecomputeNextDue(
                s.IntervalType, s.IntervalValue, wo.CompletedAt, wo.OdometerOut, wo.CurrentEngineHours);

            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE VehicleMaintenanceSchedules SET
                    LastServiceDate = @LastServiceDate,
                    LastServiceMileage = COALESCE(@LastServiceMileage, LastServiceMileage),
                    LastServiceEngineHours = COALESCE(@LastServiceEngineHours, LastServiceEngineHours),
                    NextDueDate = @NextDueDate,
                    NextDueMileage = @NextDueMileage,
                    NextDueEngineHours = @NextDueEngineHours,
                    UpdatedAt = GETUTCDATE()
                WHERE Id = @Id AND TenantId = @TenantId
                """, new
            {
                s.Id,
                TenantId = tenantId,
                LastServiceDate = wo.CompletedAt,
                LastServiceMileage = wo.OdometerOut,
                LastServiceEngineHours = wo.CurrentEngineHours,
                NextDueDate = nextDate,
                NextDueMileage = nextMileage,
                NextDueEngineHours = nextHours
            }, cancellationToken: ct));
        }
    }

    internal static HashSet<string> SplitServiceNames(string? serviceTypeName) =>
        new((serviceTypeName ?? string.Empty)
                .Split(new[] { ',', ';', '+' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            StringComparer.OrdinalIgnoreCase);

    private sealed class CompletedWorkOrderRow
    {
        public int VehicleId { get; init; }
        public decimal? OdometerOut { get; init; }
        public DateTime CompletedAt { get; init; }
        public int? ScheduleId { get; init; }
        public string? ServiceTypeName { get; init; }
        public decimal? CurrentEngineHours { get; init; }
    }

    private sealed class ScheduleRow
    {
        public int Id { get; init; }
        public string ServiceTypeName { get; init; } = string.Empty;
        public string IntervalType { get; init; } = string.Empty;
        public int IntervalValue { get; init; }
        public int? ProgramTaskId { get; init; }
    }
}
