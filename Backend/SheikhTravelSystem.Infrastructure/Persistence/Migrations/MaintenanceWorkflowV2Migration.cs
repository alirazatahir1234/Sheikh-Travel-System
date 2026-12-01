using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// SG-25 maintenance v2: work order check-in/out, approval and QA columns, plus service programs
/// (reusable PM task lists attached to vehicles). Idempotent — every step checks before it changes.
/// ALTERs and the tables/indexes that use the new columns run as separate batches.
/// </summary>
public static class MaintenanceWorkflowV2Migration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        // Batch 1: work order workflow columns.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('dbo.WorkOrders', 'OdometerIn') IS NULL
                ALTER TABLE dbo.WorkOrders ADD OdometerIn DECIMAL(12,2) NULL;
            IF COL_LENGTH('dbo.WorkOrders', 'OdometerOut') IS NULL
                ALTER TABLE dbo.WorkOrders ADD OdometerOut DECIMAL(12,2) NULL;
            IF COL_LENGTH('dbo.WorkOrders', 'CheckedInAt') IS NULL
                ALTER TABLE dbo.WorkOrders ADD CheckedInAt DATETIME2 NULL;
            IF COL_LENGTH('dbo.WorkOrders', 'ApprovedBy') IS NULL
                ALTER TABLE dbo.WorkOrders ADD ApprovedBy NVARCHAR(100) NULL;
            IF COL_LENGTH('dbo.WorkOrders', 'ApprovedAt') IS NULL
                ALTER TABLE dbo.WorkOrders ADD ApprovedAt DATETIME2 NULL;
            IF COL_LENGTH('dbo.WorkOrders', 'QaRoadTestPassed') IS NULL
                ALTER TABLE dbo.WorkOrders ADD QaRoadTestPassed BIT NOT NULL CONSTRAINT DF_WorkOrders_QaRoadTest DEFAULT 0;
            IF COL_LENGTH('dbo.WorkOrders', 'QaInvoiceAttached') IS NULL
                ALTER TABLE dbo.WorkOrders ADD QaInvoiceAttached BIT NOT NULL CONSTRAINT DF_WorkOrders_QaInvoice DEFAULT 0;
            IF COL_LENGTH('dbo.WorkOrders', 'ClosedAt') IS NULL
                ALTER TABLE dbo.WorkOrders ADD ClosedAt DATETIME2 NULL;
            IF COL_LENGTH('dbo.WorkOrders', 'ClosedBy') IS NULL
                ALTER TABLE dbo.WorkOrders ADD ClosedBy NVARCHAR(100) NULL;
            IF COL_LENGTH('dbo.WorkOrderItems', 'CreatedBy') IS NULL
                ALTER TABLE dbo.WorkOrderItems ADD CreatedBy NVARCHAR(100) NULL;
            """, cancellationToken: cancellationToken));

        // Batch 2: service programs.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.MaintenancePrograms', 'U') IS NULL
            CREATE TABLE dbo.MaintenancePrograms (
                Id INT IDENTITY(1,1) PRIMARY KEY,
                TenantId INT NOT NULL,
                Name NVARCHAR(150) NOT NULL,
                Description NVARCHAR(500) NULL,
                AutoDraftWorkOrders BIT NOT NULL DEFAULT 0,
                CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE(),
                CreatedBy NVARCHAR(100) NULL,
                UpdatedAt DATETIME2 NULL,
                IsDeleted BIT NOT NULL DEFAULT 0
            );
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.MaintenanceProgramTasks', 'U') IS NULL
            CREATE TABLE dbo.MaintenanceProgramTasks (
                Id INT IDENTITY(1,1) PRIMARY KEY,
                TenantId INT NOT NULL,
                ProgramId INT NOT NULL,
                ServiceTypeName NVARCHAR(150) NOT NULL,
                IntervalKm INT NULL,
                IntervalDays INT NULL,
                IntervalEngineHours INT NULL,
                Priority NVARCHAR(20) NOT NULL DEFAULT N'Medium',
                CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE(),
                IsDeleted BIT NOT NULL DEFAULT 0,
                CONSTRAINT FK_MaintenanceProgramTasks_Programs FOREIGN KEY (ProgramId) REFERENCES dbo.MaintenancePrograms(Id)
            );
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('dbo.VehicleMaintenanceSchedules', 'ProgramId') IS NULL
                ALTER TABLE dbo.VehicleMaintenanceSchedules ADD ProgramId INT NULL;
            IF COL_LENGTH('dbo.VehicleMaintenanceSchedules', 'ProgramTaskId') IS NULL
                ALTER TABLE dbo.VehicleMaintenanceSchedules ADD ProgramTaskId INT NULL;
            """, cancellationToken: cancellationToken));

        // Batch 3: indexes on the new columns/tables.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MaintenancePrograms_Tenant' AND object_id = OBJECT_ID('dbo.MaintenancePrograms'))
                CREATE INDEX IX_MaintenancePrograms_Tenant ON dbo.MaintenancePrograms (TenantId, IsDeleted);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MaintenanceProgramTasks_Program' AND object_id = OBJECT_ID('dbo.MaintenanceProgramTasks'))
                CREATE INDEX IX_MaintenanceProgramTasks_Program ON dbo.MaintenanceProgramTasks (TenantId, ProgramId, IsDeleted);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_VehicleMaintenanceSchedules_ProgramTask' AND object_id = OBJECT_ID('dbo.VehicleMaintenanceSchedules'))
                CREATE INDEX IX_VehicleMaintenanceSchedules_ProgramTask ON dbo.VehicleMaintenanceSchedules (TenantId, VehicleId, ProgramTaskId);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_WorkOrderItems_WorkOrder' AND object_id = OBJECT_ID('dbo.WorkOrderItems'))
                CREATE INDEX IX_WorkOrderItems_WorkOrder ON dbo.WorkOrderItems (TenantId, WorkOrderId, IsDeleted);
            """, cancellationToken: cancellationToken));

        logger.LogInformation("MaintenanceWorkflowV2Migration applied");
    }
}
