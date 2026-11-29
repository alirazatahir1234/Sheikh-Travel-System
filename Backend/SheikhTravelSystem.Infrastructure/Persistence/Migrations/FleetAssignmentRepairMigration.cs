using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// One-time repair of assignments that break "one open assignment per vehicle and per driver" (fleet-v2 QA,
/// 2026-11-30). Trip dispatch and vehicle delete/retire used to leave them; both paths are fixed.
/// <list type="number">
/// <item>Open (Active/Scheduled) assignments on a deleted or retired vehicle are completed.</item>
/// <item>Of the assignments in effect now (Active, or Scheduled whose start has passed), a vehicle and a driver
/// keep only the newest by start; older ones are completed. Future Scheduled rows are left alone — a vehicle in
/// use today may already be booked for next week.</item>
/// </list>
/// Each closed row gets a changelog entry. Same rules as docs/audit/fleet-v2-assignment-check.sql PART B, except
/// that future bookings are not ranked against today's assignment. Idempotent: a second run finds nothing.
/// </summary>
public static class FleetAssignmentRepairMigration
{
    internal const string RepairSql = """
        SET NOCOUNT ON;
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;

        DECLARE @Now DATETIME2 = SYSUTCDATETIME();
        DECLARE @Close TABLE (Id INT PRIMARY KEY, Reason NVARCHAR(200) NOT NULL);

        -- 1. open rows on deleted or retired vehicles (VehicleStatus.Retired = 4)
        INSERT INTO @Close (Id, Reason)
        SELECT a.Id, N'Closed by data repair: vehicle deleted or retired'
        FROM AssignmentHistory a
        INNER JOIN Vehicles v ON v.Id = a.VehicleId AND v.TenantId = a.TenantId
        WHERE a.IsDeleted = 0 AND a.Status IN (N'Active', N'Scheduled')
          AND (v.IsDeleted = 1 OR v.Status = 4);

        -- 2. older rows in effect on the same vehicle (keep the newest start, then the highest id)
        INSERT INTO @Close (Id, Reason)
        SELECT x.Id, N'Closed by data repair: newer assignment on the same vehicle'
        FROM (
            SELECT a.Id, ROW_NUMBER() OVER (PARTITION BY a.TenantId, a.VehicleId ORDER BY a.StartAt DESC, a.Id DESC) AS rn
            FROM AssignmentHistory a
            WHERE a.IsDeleted = 0
              AND (a.Status = N'Active' OR (a.Status = N'Scheduled' AND a.StartAt <= @Now))
              AND a.Id NOT IN (SELECT Id FROM @Close)
        ) x
        WHERE x.rn > 1;

        -- 3. older rows in effect for the same driver (after the vehicle pass)
        INSERT INTO @Close (Id, Reason)
        SELECT x.Id, N'Closed by data repair: newer assignment for the same driver'
        FROM (
            SELECT a.Id, ROW_NUMBER() OVER (PARTITION BY a.TenantId, a.DriverId ORDER BY a.StartAt DESC, a.Id DESC) AS rn
            FROM AssignmentHistory a
            WHERE a.IsDeleted = 0 AND a.DriverId IS NOT NULL
              AND (a.Status = N'Active' OR (a.Status = N'Scheduled' AND a.StartAt <= @Now))
              AND a.Id NOT IN (SELECT Id FROM @Close)
        ) x
        WHERE x.rn > 1;

        INSERT INTO FleetAssignmentChangelog (TenantId, AssignmentId, OldVehicleId, NewVehicleId,
            OldDriverId, NewDriverId, ActionType, Reason, CreatedBy, CreatedAt)
        SELECT a.TenantId, a.Id, a.VehicleId, NULL, a.DriverId, NULL, N'Completed', c.Reason, N'system', @Now
        FROM AssignmentHistory a
        INNER JOIN @Close c ON c.Id = a.Id;

        -- A planned return already in the past is kept as the end; otherwise the row ends now.
        UPDATE a
        SET a.Status = N'Completed',
            a.EndAt = CASE WHEN a.EndAt IS NOT NULL AND a.EndAt <= @Now AND a.EndAt >= a.StartAt THEN a.EndAt ELSE @Now END,
            a.ModifiedAt = @Now,
            a.ModifiedBy = N'system'
        FROM AssignmentHistory a
        INNER JOIN @Close c ON c.Id = a.Id;

        COMMIT TRANSACTION;

        SELECT c.Id, a.TenantId FROM @Close c INNER JOIN AssignmentHistory a ON a.Id = c.Id ORDER BY c.Id;
        """;

    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var closed = (await connection.QueryAsync<(int Id, int TenantId)>(
            new CommandDefinition(RepairSql, cancellationToken: cancellationToken))).ToList();

        if (closed.Count == 0)
        {
            logger.LogInformation("FleetAssignmentRepairMigration: no broken assignments found.");
            return;
        }

        logger.LogWarning(
            "FleetAssignmentRepairMigration: completed {Count} assignment(s) that broke one-open-per-vehicle/driver. AssignmentIds={AssignmentIds} TenantIds={TenantIds}",
            closed.Count,
            string.Join(",", closed.Select(c => c.Id)),
            string.Join(",", closed.Select(c => c.TenantId).Distinct()));
    }
}
