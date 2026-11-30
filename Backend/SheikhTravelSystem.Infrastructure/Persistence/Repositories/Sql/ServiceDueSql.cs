namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

/// <summary>
/// The one "is this vehicle due for service" rule, shared by the vehicle register, the maintenance dashboard and
/// the command center (it mirrors <c>ServiceTaskRules.Status</c>). Per vehicle <c>v</c> it gives <c>svc.ServiceRank</c>
/// (3 overdue, 2 due soon, 1 fine), the nearest due date and km, and the register's <c>ServiceAlert</c> text.
/// Sources: every active preventive task (date, km and engine hours, with its own due-soon margin) and pending
/// entries of the old maintenance log (Scheduled / In progress).
/// </summary>
internal static class ServiceDueSql
{
    internal const string VehicleServiceState = """
        OUTER APPLY (
            SELECT MAX(x.ServiceRank) AS ServiceRank, MIN(x.DueDate) AS NextDueDate, MIN(x.DueKm) AS NextDueMileage,
                   CASE MAX(x.ServiceRank) WHEN 3 THEN N'Service overdue' WHEN 2 THEN N'Service due soon' ELSE NULL END AS ServiceAlert
            FROM (
                SELECT
                    CASE
                        WHEN (s.NextDueDate IS NOT NULL AND CAST(s.NextDueDate AS DATE) < CAST(SYSUTCDATETIME() AS DATE))
                          OR (s.NextDueMileage IS NOT NULL AND v.CurrentMileage >= s.NextDueMileage)
                          OR (s.NextDueEngineHours IS NOT NULL AND v.CurrentEngineHours >= s.NextDueEngineHours) THEN 3
                        WHEN (s.NextDueDate IS NOT NULL AND CAST(s.NextDueDate AS DATE) <= DATEADD(DAY, COALESCE(s.DueSoonDays, 15), CAST(SYSUTCDATETIME() AS DATE)))
                          OR (s.NextDueMileage IS NOT NULL AND v.CurrentMileage >= s.NextDueMileage - COALESCE(s.DueSoonKm, 500))
                          OR (s.NextDueEngineHours IS NOT NULL AND v.CurrentEngineHours >= s.NextDueEngineHours - 50) THEN 2
                        ELSE 1
                    END AS ServiceRank,
                    s.NextDueDate AS DueDate, s.NextDueMileage AS DueKm
                FROM VehicleMaintenanceSchedules s
                WHERE s.VehicleId = v.Id AND s.TenantId = v.TenantId AND s.IsDeleted = 0 AND s.IsActive = 1
                UNION ALL
                SELECT
                    CASE
                        WHEN m.NextDueDate IS NOT NULL AND CAST(m.NextDueDate AS DATE) < CAST(SYSUTCDATETIME() AS DATE) THEN 3
                        ELSE 2
                    END,
                    m.NextDueDate, m.NextDueMileage
                FROM Maintenance m
                WHERE m.VehicleId = v.Id AND m.IsDeleted = 0 AND m.Status IN (1, 2)
            ) x
        ) svc
        """;
}
