using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Maintenance redesign, phase 1 (idempotent):
/// <list type="bullet">
/// <item>work orders move to the six stages (Requested → Approved → Scheduled → InShop → QaCheck → Closed, + Cancelled)
/// with the facts each stage gate needs (approvals, slot, odometer in/out, QA, waiting parts, currency);</item>
/// <item>work order files, links (request / schedule / inspection), activity;</item>
/// <item>per-company maintenance settings (approval limit, monthly budget, auto-draft);</item>
/// <item>service programs (tasks every km / months / engine hours, whichever first) and their vehicles;</item>
/// <item>clean-up of duplicate alerts and of alerts on deleted vehicles.</item>
/// </list>
/// Old statuses map as: Draft/Open → Requested, Assigned → Scheduled, InProgress/WaitingParts → InShop,
/// Completed/Closed → Closed (they were finished under the old rules; reopening them would flood the queue).
/// </summary>
public static class MaintenanceLifecycleMigration
{
    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition(WorkOrderColumns, cancellationToken: cancellationToken, commandTimeout: 120));
        await connection.ExecuteAsync(new CommandDefinition(StatusMapping, cancellationToken: cancellationToken, commandTimeout: 120));
        await connection.ExecuteAsync(new CommandDefinition(NewTables, cancellationToken: cancellationToken, commandTimeout: 120));
        await connection.ExecuteAsync(new CommandDefinition(ScheduleAndRequestColumns, cancellationToken: cancellationToken, commandTimeout: 120));
        await connection.ExecuteAsync(new CommandDefinition(Backfill, cancellationToken: cancellationToken, commandTimeout: 300));
        await connection.ExecuteAsync(new CommandDefinition(AlertCleanup, cancellationToken: cancellationToken, commandTimeout: 300));

        logger.LogInformation("MaintenanceLifecycleMigration applied (work order stages, programs, settings, alert clean-up).");
    }

    private const string WorkOrderColumns = """
        IF COL_LENGTH('WorkOrders', 'CurrencyCode') IS NULL ALTER TABLE WorkOrders ADD CurrencyCode NVARCHAR(10) NULL;
        IF COL_LENGTH('WorkOrders', 'OdometerIn') IS NULL ALTER TABLE WorkOrders ADD OdometerIn DECIMAL(12,1) NULL;
        IF COL_LENGTH('WorkOrders', 'OdometerOut') IS NULL ALTER TABLE WorkOrders ADD OdometerOut DECIMAL(12,1) NULL;
        IF COL_LENGTH('WorkOrders', 'SlotStart') IS NULL ALTER TABLE WorkOrders ADD SlotStart DATETIME2 NULL;
        IF COL_LENGTH('WorkOrders', 'SlotEnd') IS NULL ALTER TABLE WorkOrders ADD SlotEnd DATETIME2 NULL;
        IF COL_LENGTH('WorkOrders', 'WaitingParts') IS NULL ALTER TABLE WorkOrders ADD WaitingParts BIT NOT NULL CONSTRAINT DF_WorkOrders_WaitingParts DEFAULT (0);
        IF COL_LENGTH('WorkOrders', 'TripsAcknowledged') IS NULL ALTER TABLE WorkOrders ADD TripsAcknowledged BIT NOT NULL CONSTRAINT DF_WorkOrders_TripsAck DEFAULT (0);
        IF COL_LENGTH('WorkOrders', 'RoadTestPassed') IS NULL ALTER TABLE WorkOrders ADD RoadTestPassed BIT NOT NULL CONSTRAINT DF_WorkOrders_RoadTest DEFAULT (0);
        IF COL_LENGTH('WorkOrders', 'WorkChecked') IS NULL ALTER TABLE WorkOrders ADD WorkChecked BIT NOT NULL CONSTRAINT DF_WorkOrders_WorkChecked DEFAULT (0);
        IF COL_LENGTH('WorkOrders', 'ApprovedByUserId') IS NULL ALTER TABLE WorkOrders ADD ApprovedByUserId INT NULL;
        IF COL_LENGTH('WorkOrders', 'ApprovedByName') IS NULL ALTER TABLE WorkOrders ADD ApprovedByName NVARCHAR(150) NULL;
        IF COL_LENGTH('WorkOrders', 'ApprovedAt') IS NULL ALTER TABLE WorkOrders ADD ApprovedAt DATETIME2 NULL;
        IF COL_LENGTH('WorkOrders', 'SecondApprovedByUserId') IS NULL ALTER TABLE WorkOrders ADD SecondApprovedByUserId INT NULL;
        IF COL_LENGTH('WorkOrders', 'SecondApprovedByName') IS NULL ALTER TABLE WorkOrders ADD SecondApprovedByName NVARCHAR(150) NULL;
        IF COL_LENGTH('WorkOrders', 'SecondApprovedAt') IS NULL ALTER TABLE WorkOrders ADD SecondApprovedAt DATETIME2 NULL;
        IF COL_LENGTH('WorkOrders', 'ScheduledAt') IS NULL ALTER TABLE WorkOrders ADD ScheduledAt DATETIME2 NULL;
        IF COL_LENGTH('WorkOrders', 'InShopAt') IS NULL ALTER TABLE WorkOrders ADD InShopAt DATETIME2 NULL;
        IF COL_LENGTH('WorkOrders', 'QaAt') IS NULL ALTER TABLE WorkOrders ADD QaAt DATETIME2 NULL;
        IF COL_LENGTH('WorkOrders', 'ClosedAt') IS NULL ALTER TABLE WorkOrders ADD ClosedAt DATETIME2 NULL;
        IF COL_LENGTH('WorkOrders', 'CancelReason') IS NULL ALTER TABLE WorkOrders ADD CancelReason NVARCHAR(500) NULL;
        IF COL_LENGTH('WorkOrderItems', 'CurrencyCode') IS NULL ALTER TABLE WorkOrderItems ADD CurrencyCode NVARCHAR(10) NULL;
        IF COL_LENGTH('WorkOrderItems', 'TechnicianName') IS NULL ALTER TABLE WorkOrderItems ADD TechnicianName NVARCHAR(150) NULL;
        IF COL_LENGTH('WorkOrderItems', 'PartUsageId') IS NULL ALTER TABLE WorkOrderItems ADD PartUsageId INT NULL;
        IF COL_LENGTH('WorkOrderItems', 'CreatedBy') IS NULL ALTER TABLE WorkOrderItems ADD CreatedBy NVARCHAR(100) NULL;
        """;

    private const string StatusMapping = """
        UPDATE WorkOrders SET WaitingParts = 1 WHERE Status = N'WaitingParts';
        UPDATE WorkOrders SET
            Status = CASE Status
                WHEN N'Draft' THEN N'Requested'
                WHEN N'Open' THEN N'Requested'
                WHEN N'Assigned' THEN N'Scheduled'
                WHEN N'InProgress' THEN N'InShop'
                WHEN N'WaitingParts' THEN N'InShop'
                WHEN N'Completed' THEN N'Closed'
                ELSE Status END,
            ClosedAt = CASE WHEN Status IN (N'Completed', N'Closed') THEN COALESCE(ClosedAt, CompletedAt, UpdatedAt, CreatedAt) ELSE ClosedAt END,
            InShopAt = CASE WHEN Status IN (N'InProgress', N'WaitingParts') THEN COALESCE(InShopAt, StartDate, UpdatedAt, CreatedAt) ELSE InShopAt END
        WHERE Status IN (N'Draft', N'Open', N'Assigned', N'InProgress', N'WaitingParts', N'Completed', N'Closed');
        """;

    private const string NewTables = """
        IF OBJECT_ID('WorkOrderFiles') IS NULL
        CREATE TABLE WorkOrderFiles (
            Id INT IDENTITY(1,1) PRIMARY KEY,
            TenantId INT NOT NULL,
            WorkOrderId INT NOT NULL,
            Kind NVARCHAR(20) NOT NULL,
            FileName NVARCHAR(260) NOT NULL,
            Url NVARCHAR(1000) NOT NULL,
            UploadedBy NVARCHAR(100) NULL,
            UploadedAt DATETIME2 NOT NULL CONSTRAINT DF_WorkOrderFiles_At DEFAULT (SYSUTCDATETIME()),
            IsDeleted BIT NOT NULL CONSTRAINT DF_WorkOrderFiles_Del DEFAULT (0),
            CONSTRAINT FK_WorkOrderFiles_WorkOrders FOREIGN KEY (WorkOrderId) REFERENCES WorkOrders(Id)
        );
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_WorkOrderFiles_WorkOrder')
            CREATE INDEX IX_WorkOrderFiles_WorkOrder ON WorkOrderFiles (TenantId, WorkOrderId);

        IF OBJECT_ID('WorkOrderLinks') IS NULL
        CREATE TABLE WorkOrderLinks (
            Id INT IDENTITY(1,1) PRIMARY KEY,
            TenantId INT NOT NULL,
            WorkOrderId INT NOT NULL,
            LinkType NVARCHAR(20) NOT NULL,
            RefId INT NOT NULL,
            Title NVARCHAR(300) NOT NULL,
            Detail NVARCHAR(500) NULL,
            CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WorkOrderLinks_At DEFAULT (SYSUTCDATETIME()),
            CONSTRAINT FK_WorkOrderLinks_WorkOrders FOREIGN KEY (WorkOrderId) REFERENCES WorkOrders(Id),
            CONSTRAINT UQ_WorkOrderLinks UNIQUE (WorkOrderId, LinkType, RefId)
        );
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_WorkOrderLinks_Ref')
            CREATE INDEX IX_WorkOrderLinks_Ref ON WorkOrderLinks (TenantId, LinkType, RefId);

        IF OBJECT_ID('WorkOrderActivity') IS NULL
        CREATE TABLE WorkOrderActivity (
            Id BIGINT IDENTITY(1,1) PRIMARY KEY,
            TenantId INT NOT NULL,
            WorkOrderId INT NOT NULL,
            At DATETIME2 NOT NULL CONSTRAINT DF_WorkOrderActivity_At DEFAULT (SYSUTCDATETIME()),
            ActorUserId INT NULL,
            ActorName NVARCHAR(150) NOT NULL,
            Action NVARCHAR(60) NOT NULL,
            Detail NVARCHAR(1000) NULL
        );
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_WorkOrderActivity_WorkOrder')
            CREATE INDEX IX_WorkOrderActivity_WorkOrder ON WorkOrderActivity (TenantId, WorkOrderId, At);

        IF OBJECT_ID('MaintenanceSettings') IS NULL
        CREATE TABLE MaintenanceSettings (
            TenantId INT NOT NULL PRIMARY KEY,
            ApprovalLimit DECIMAL(18,2) NULL,
            MonthlyBudget DECIMAL(18,2) NULL,
            AutoDraftWorkOrders BIT NOT NULL CONSTRAINT DF_MaintenanceSettings_Auto DEFAULT (0),
            UpdatedAt DATETIME2 NULL,
            UpdatedBy NVARCHAR(100) NULL
        );

        IF OBJECT_ID('ServicePrograms') IS NULL
        CREATE TABLE ServicePrograms (
            Id INT IDENTITY(1,1) PRIMARY KEY,
            TenantId INT NOT NULL,
            Name NVARCHAR(150) NOT NULL,
            Description NVARCHAR(500) NULL,
            CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ServicePrograms_At DEFAULT (SYSUTCDATETIME()),
            UpdatedAt DATETIME2 NULL,
            IsDeleted BIT NOT NULL CONSTRAINT DF_ServicePrograms_Del DEFAULT (0)
        );
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ServicePrograms_Tenant')
            CREATE INDEX IX_ServicePrograms_Tenant ON ServicePrograms (TenantId, IsDeleted);

        IF OBJECT_ID('ServiceProgramTasks') IS NULL
        CREATE TABLE ServiceProgramTasks (
            Id INT IDENTITY(1,1) PRIMARY KEY,
            TenantId INT NOT NULL,
            ProgramId INT NOT NULL,
            Name NVARCHAR(150) NOT NULL,
            EveryKm DECIMAL(12,1) NULL,
            EveryMonths INT NULL,
            EveryEngineHours DECIMAL(10,1) NULL,
            DueSoonKm DECIMAL(12,1) NULL,
            DueSoonDays INT NULL,
            PartsKit NVARCHAR(300) NULL,
            Note NVARCHAR(300) NULL,
            SortOrder INT NOT NULL CONSTRAINT DF_ServiceProgramTasks_Sort DEFAULT (0),
            IsDeleted BIT NOT NULL CONSTRAINT DF_ServiceProgramTasks_Del DEFAULT (0),
            CONSTRAINT FK_ServiceProgramTasks_Programs FOREIGN KEY (ProgramId) REFERENCES ServicePrograms(Id)
        );

        IF OBJECT_ID('ServiceProgramVehicles') IS NULL
        CREATE TABLE ServiceProgramVehicles (
            Id INT IDENTITY(1,1) PRIMARY KEY,
            TenantId INT NOT NULL,
            ProgramId INT NOT NULL,
            VehicleId INT NOT NULL,
            AttachedAt DATETIME2 NOT NULL CONSTRAINT DF_ServiceProgramVehicles_At DEFAULT (SYSUTCDATETIME()),
            CONSTRAINT FK_ServiceProgramVehicles_Programs FOREIGN KEY (ProgramId) REFERENCES ServicePrograms(Id),
            CONSTRAINT FK_ServiceProgramVehicles_Vehicles FOREIGN KEY (VehicleId) REFERENCES Vehicles(Id),
            CONSTRAINT UQ_ServiceProgramVehicles_Vehicle UNIQUE (TenantId, VehicleId)
        );
        """;

    private const string ScheduleAndRequestColumns = """
        IF COL_LENGTH('VehicleMaintenanceSchedules', 'ProgramTaskId') IS NULL ALTER TABLE VehicleMaintenanceSchedules ADD ProgramTaskId INT NULL;
        IF COL_LENGTH('VehicleMaintenanceSchedules', 'EveryKm') IS NULL ALTER TABLE VehicleMaintenanceSchedules ADD EveryKm DECIMAL(12,1) NULL;
        IF COL_LENGTH('VehicleMaintenanceSchedules', 'EveryMonths') IS NULL ALTER TABLE VehicleMaintenanceSchedules ADD EveryMonths INT NULL;
        IF COL_LENGTH('VehicleMaintenanceSchedules', 'EveryEngineHours') IS NULL ALTER TABLE VehicleMaintenanceSchedules ADD EveryEngineHours DECIMAL(10,1) NULL;
        IF COL_LENGTH('VehicleMaintenanceSchedules', 'DueSoonKm') IS NULL ALTER TABLE VehicleMaintenanceSchedules ADD DueSoonKm DECIMAL(12,1) NULL;
        IF COL_LENGTH('VehicleMaintenanceSchedules', 'DueSoonDays') IS NULL ALTER TABLE VehicleMaintenanceSchedules ADD DueSoonDays INT NULL;
        IF COL_LENGTH('MaintenanceRequests', 'OdometerKm') IS NULL ALTER TABLE MaintenanceRequests ADD OdometerKm DECIMAL(12,1) NULL;
        IF COL_LENGTH('MaintenanceRequests', 'CompletedAt') IS NULL ALTER TABLE MaintenanceRequests ADD CompletedAt DATETIME2 NULL;
        IF OBJECT_ID('Inspections') IS NOT NULL AND COL_LENGTH('Inspections', 'DefectsResolvedAt') IS NULL
            ALTER TABLE Inspections ADD DefectsResolvedAt DATETIME2 NULL;
        """;

    /// <summary>
    /// Company currency on existing work orders and lines; request links for work orders made from a request;
    /// requests whose work order is already closed become Completed.
    /// </summary>
    private const string Backfill = """
        UPDATE wo SET CurrencyCode = cur.CurrencyCode
        FROM WorkOrders wo
        CROSS APPLY (
            SELECT TOP 1 c.CurrencyCode FROM (
                SELECT NULLIF(LTRIM(RTRIM(tb.CurrencyCode)), N'') AS CurrencyCode, 0 AS Pref FROM TenantBranding tb WHERE tb.TenantId = wo.TenantId
                UNION ALL
                SELECT NULLIF(LTRIM(RTRIM(b.CurrencyCode)), N''), 1 FROM Branches b WHERE b.TenantId = wo.TenantId AND b.IsActive = 1
            ) c WHERE c.CurrencyCode IS NOT NULL ORDER BY c.Pref
        ) cur
        WHERE wo.CurrencyCode IS NULL AND wo.TenantId IS NOT NULL;

        UPDATE i SET CurrencyCode = wo.CurrencyCode, TenantId = COALESCE(i.TenantId, wo.TenantId)
        FROM WorkOrderItems i INNER JOIN WorkOrders wo ON wo.Id = i.WorkOrderId
        WHERE i.CurrencyCode IS NULL AND wo.CurrencyCode IS NOT NULL;

        INSERT INTO WorkOrderLinks (TenantId, WorkOrderId, LinkType, RefId, Title, Detail)
        SELECT wo.TenantId, wo.Id, N'Request', r.Id, LEFT(CONCAT(r.RequestNumber, N' · ', r.IssueCategory), 300), LEFT(r.Description, 500)
        FROM WorkOrders wo
        INNER JOIN MaintenanceRequests r ON r.Id = wo.RequestId AND r.TenantId = wo.TenantId
        WHERE wo.TenantId IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM WorkOrderLinks l WHERE l.WorkOrderId = wo.Id AND l.LinkType = N'Request' AND l.RefId = r.Id);

        INSERT INTO WorkOrderLinks (TenantId, WorkOrderId, LinkType, RefId, Title)
        SELECT wo.TenantId, wo.Id, N'Schedule', s.Id, LEFT(s.ServiceTypeName, 300)
        FROM WorkOrders wo
        INNER JOIN VehicleMaintenanceSchedules s ON s.Id = wo.ScheduleId AND s.TenantId = wo.TenantId
        WHERE wo.TenantId IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM WorkOrderLinks l WHERE l.WorkOrderId = wo.Id AND l.LinkType = N'Schedule' AND l.RefId = s.Id);

        UPDATE r SET Status = N'Completed', CompletedAt = COALESCE(r.CompletedAt, wo.ClosedAt), UpdatedAt = SYSUTCDATETIME()
        FROM MaintenanceRequests r
        INNER JOIN WorkOrders wo ON wo.Id = r.WorkOrderId AND wo.TenantId = r.TenantId
        WHERE r.Status = N'Converted' AND wo.Status = N'Closed';
        """;

    /// <summary>
    /// Alerts: dismiss those on deleted vehicles, the "expiring" ones of a document that has since expired, and all
    /// but the newest open copy of the same alert (same vehicle, type and title).
    /// </summary>
    private const string AlertCleanup = """
        UPDATE a SET IsDismissed = 1
        FROM MaintenanceAlerts a
        INNER JOIN Vehicles v ON v.Id = a.VehicleId
        WHERE a.IsDismissed = 0 AND v.IsDeleted = 1;

        UPDATE a SET IsDismissed = 1
        FROM MaintenanceAlerts a
        WHERE a.IsDismissed = 0 AND a.AlertType = N'Compliance' AND a.Title LIKE N'% expiring in %'
          AND EXISTS (
              SELECT 1 FROM MaintenanceAlerts e
              WHERE e.TenantId = a.TenantId AND e.VehicleId = a.VehicleId AND e.AlertType = N'Compliance'
                AND e.Title = LEFT(a.Title, CHARINDEX(N' expiring in ', a.Title) - 1) + N' expired');

        ;WITH ranked AS (
            SELECT a.Id, ROW_NUMBER() OVER (PARTITION BY a.TenantId, a.VehicleId, a.AlertType, a.Title ORDER BY a.CreatedAt DESC, a.Id DESC) AS rn
            FROM MaintenanceAlerts a
            WHERE a.IsDismissed = 0
        )
        UPDATE MaintenanceAlerts SET IsDismissed = 1 WHERE Id IN (SELECT Id FROM ranked WHERE rn > 1);
        """;
}
