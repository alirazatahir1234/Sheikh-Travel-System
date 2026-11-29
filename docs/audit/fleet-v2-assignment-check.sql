/*
  Fleet-v2 QA round (2026-11-30): open assignments that break the rules.
    - a vehicle with more than one open (Active/Scheduled) assignment
    - a driver open on more than one vehicle
    - an open assignment on a deleted or retired vehicle (VehicleStatus.Retired = 4)

  PART A is read-only. Run it first and send the output back: the AssignmentType / CreatedBy /
  Notes columns show which code path made the duplicates (trip dispatch writes Purpose
  'Trip dispatch' and 'TripId=' in Notes), which decides the trip-dispatch fix.

  PART B is the repair. It is commented out and ends in ROLLBACK; change it to COMMIT only after
  reading PART A. It keeps the NEWEST open assignment per vehicle and per driver, completes the
  older ones, and completes every open assignment on a deleted/retired vehicle, each with a
  changelog row.

  Set @TenantId to one company, or NULL for every company.
*/
DECLARE @TenantId INT = NULL;

/* ============================== PART A — read only ============================== */

-- A1. Vehicles with more than one open assignment
SELECT a.TenantId, v.RegistrationNumber, a.Id, a.AssignmentNo, a.DriverId, d.FullName AS DriverName,
       a.AssignmentType, a.Status, a.StartAt, a.EndAt, a.Purpose, a.Notes, a.CreatedBy, a.CreatedAt
FROM AssignmentHistory a
JOIN Vehicles v ON v.Id = a.VehicleId
LEFT JOIN Drivers d ON d.Id = a.DriverId
WHERE a.IsDeleted = 0 AND a.Status IN (N'Active', N'Scheduled')
  AND (@TenantId IS NULL OR a.TenantId = @TenantId)
  AND a.VehicleId IN (
      SELECT VehicleId FROM AssignmentHistory
      WHERE IsDeleted = 0 AND Status IN (N'Active', N'Scheduled') AND (@TenantId IS NULL OR TenantId = @TenantId)
      GROUP BY TenantId, VehicleId HAVING COUNT(*) > 1)
ORDER BY a.TenantId, v.RegistrationNumber, a.StartAt;

-- A2. Drivers open on more than one vehicle
SELECT a.TenantId, d.FullName AS DriverName, a.Id, a.AssignmentNo, v.RegistrationNumber,
       a.AssignmentType, a.Status, a.StartAt, a.EndAt, a.Purpose, a.Notes, a.CreatedBy, a.CreatedAt
FROM AssignmentHistory a
JOIN Drivers d ON d.Id = a.DriverId
JOIN Vehicles v ON v.Id = a.VehicleId
WHERE a.IsDeleted = 0 AND a.Status IN (N'Active', N'Scheduled')
  AND (@TenantId IS NULL OR a.TenantId = @TenantId)
  AND a.DriverId IN (
      SELECT DriverId FROM AssignmentHistory
      WHERE IsDeleted = 0 AND Status IN (N'Active', N'Scheduled') AND DriverId IS NOT NULL
        AND (@TenantId IS NULL OR TenantId = @TenantId)
      GROUP BY TenantId, DriverId HAVING COUNT(DISTINCT VehicleId) > 1)
ORDER BY a.TenantId, d.FullName, a.StartAt;

-- A3. Open assignments on deleted or retired vehicles
SELECT a.TenantId, v.RegistrationNumber, v.IsDeleted AS VehicleDeleted, v.Status AS VehicleStatus,
       a.Id, a.AssignmentNo, d.FullName AS DriverName, a.AssignmentType, a.Status, a.StartAt, a.CreatedBy
FROM AssignmentHistory a
JOIN Vehicles v ON v.Id = a.VehicleId
LEFT JOIN Drivers d ON d.Id = a.DriverId
WHERE a.IsDeleted = 0 AND a.Status IN (N'Active', N'Scheduled')
  AND (v.IsDeleted = 1 OR v.Status = 4)
  AND (@TenantId IS NULL OR a.TenantId = @TenantId)
ORDER BY a.TenantId, v.RegistrationNumber;

/* ============================== PART B — repair (review first) ==============================
BEGIN TRANSACTION;

DECLARE @Close TABLE (Id INT PRIMARY KEY, Reason NVARCHAR(200));

-- open rows on deleted/retired vehicles
INSERT INTO @Close (Id, Reason)
SELECT a.Id, N'Repair: vehicle deleted or retired'
FROM AssignmentHistory a JOIN Vehicles v ON v.Id = a.VehicleId
WHERE a.IsDeleted = 0 AND a.Status IN (N'Active', N'Scheduled') AND (v.IsDeleted = 1 OR v.Status = 4)
  AND (@TenantId IS NULL OR a.TenantId = @TenantId);

-- older open rows on the same vehicle (keep the newest StartAt, then the highest Id)
INSERT INTO @Close (Id, Reason)
SELECT x.Id, N'Repair: newer assignment on the same vehicle'
FROM (SELECT Id, ROW_NUMBER() OVER (PARTITION BY TenantId, VehicleId ORDER BY StartAt DESC, Id DESC) AS rn
      FROM AssignmentHistory
      WHERE IsDeleted = 0 AND Status IN (N'Active', N'Scheduled') AND (@TenantId IS NULL OR TenantId = @TenantId)) x
WHERE x.rn > 1 AND x.Id NOT IN (SELECT Id FROM @Close);

-- older open rows of the same driver (after the vehicle pass)
INSERT INTO @Close (Id, Reason)
SELECT x.Id, N'Repair: newer assignment for the same driver'
FROM (SELECT Id, ROW_NUMBER() OVER (PARTITION BY TenantId, DriverId ORDER BY StartAt DESC, Id DESC) AS rn
      FROM AssignmentHistory
      WHERE IsDeleted = 0 AND Status IN (N'Active', N'Scheduled') AND DriverId IS NOT NULL
        AND Id NOT IN (SELECT Id FROM @Close) AND (@TenantId IS NULL OR TenantId = @TenantId)) x
WHERE x.rn > 1;

SELECT c.Id, a.AssignmentNo, c.Reason FROM @Close c JOIN AssignmentHistory a ON a.Id = c.Id ORDER BY c.Id;

INSERT INTO FleetAssignmentChangelog (TenantId, AssignmentId, OldVehicleId, NewVehicleId,
    OldDriverId, NewDriverId, ActionType, Reason, CreatedBy, CreatedAt)
SELECT a.TenantId, a.Id, a.VehicleId, NULL, a.DriverId, NULL, N'Completed', c.Reason, N'repair-script', GETUTCDATE()
FROM AssignmentHistory a JOIN @Close c ON c.Id = a.Id;

UPDATE a SET a.Status = N'Completed', a.EndAt = GETUTCDATE(), a.ModifiedAt = GETUTCDATE()
FROM AssignmentHistory a JOIN @Close c ON c.Id = a.Id;

ROLLBACK;   -- change to COMMIT once the list above is right
============================================================================================== */
