using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Command Center schedules and automations: their tables, the run log, the worker's cursors,
/// the announced-status log of the notifier, and the two permissions that manage them.
/// Idempotent — safe to re-run. No schedule or automation is created here.
/// </summary>
public static class GpsCommandJobsMigration
{
    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'GpsCommandSchedules')
            CREATE TABLE GpsCommandSchedules (
                Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsCommandSchedules PRIMARY KEY,
                TenantId INT NOT NULL,
                Name NVARCHAR(100) NOT NULL,
                CommandType NVARCHAR(50) NOT NULL,
                Attributes NVARCHAR(MAX) NULL,
                Target NVARCHAR(20) NOT NULL,
                DeviceIds NVARCHAR(MAX) NULL,
                BranchId INT NULL,
                Recurrence NVARCHAR(20) NOT NULL,
                OnceAtLocal DATETIME2 NULL,
                TimeOfDay TIME(0) NULL,
                DaysOfWeek NVARCHAR(20) NULL,
                TimeZoneId NVARCHAR(64) NOT NULL,
                NextRunUtc DATETIME2 NULL,
                LastRunUtc DATETIME2 NULL,
                LastBatchId UNIQUEIDENTIFIER NULL,
                LastResult NVARCHAR(200) NULL,
                IsEnabled BIT NOT NULL CONSTRAINT DF_GpsCommandSchedules_Enabled DEFAULT 1,
                CreatedBy INT NULL,
                CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsCommandSchedules_CreatedAt DEFAULT SYSUTCDATETIME(),
                UpdatedAt DATETIME2 NULL,
                IsDeleted BIT NOT NULL CONSTRAINT DF_GpsCommandSchedules_IsDeleted DEFAULT 0
            );
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsCommandSchedules_Due')
                CREATE INDEX IX_GpsCommandSchedules_Due ON GpsCommandSchedules(NextRunUtc)
                    WHERE IsEnabled = 1 AND IsDeleted = 0 AND NextRunUtc IS NOT NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsCommandSchedules_Tenant')
                CREATE INDEX IX_GpsCommandSchedules_Tenant ON GpsCommandSchedules(TenantId) WHERE IsDeleted = 0;
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'GpsCommandAutomations')
            CREATE TABLE GpsCommandAutomations (
                Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsCommandAutomations PRIMARY KEY,
                TenantId INT NOT NULL,
                Name NVARCHAR(100) NOT NULL,
                TriggerType NVARCHAR(30) NOT NULL,
                AlertTypes NVARCHAR(400) NULL,
                GeofenceId INT NULL,
                WindowStart TIME(0) NULL,
                WindowEnd TIME(0) NULL,
                OfflineHours INT NULL,
                RentalGraceHours INT NOT NULL CONSTRAINT DF_GpsCommandAutomations_Grace DEFAULT 24,
                BranchId INT NULL,
                CommandType NVARCHAR(50) NOT NULL,
                RepeatEveryMinutes INT NULL,
                RepeatForMinutes INT NULL,
                NotifySupervisors BIT NOT NULL CONSTRAINT DF_GpsCommandAutomations_Notify DEFAULT 0,
                IsEnabled BIT NOT NULL CONSTRAINT DF_GpsCommandAutomations_Enabled DEFAULT 1,
                CreatedBy INT NULL,
                CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsCommandAutomations_CreatedAt DEFAULT SYSUTCDATETIME(),
                UpdatedAt DATETIME2 NULL,
                IsDeleted BIT NOT NULL CONSTRAINT DF_GpsCommandAutomations_IsDeleted DEFAULT 0
            );
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsCommandAutomations_Active')
                CREATE INDEX IX_GpsCommandAutomations_Active ON GpsCommandAutomations(TriggerType, TenantId)
                    WHERE IsEnabled = 1 AND IsDeleted = 0;

            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'GpsCommandAutomationRuns')
            CREATE TABLE GpsCommandAutomationRuns (
                Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsCommandAutomationRuns PRIMARY KEY,
                TenantId INT NOT NULL,
                AutomationId INT NOT NULL,
                TriggerKey NVARCHAR(60) NOT NULL,
                Sequence INT NOT NULL,
                VehicleId INT NOT NULL,
                GpsDeviceId INT NULL,
                TriggerAtUtc DATETIME2 NULL,
                DueAtUtc DATETIME2 NOT NULL,
                Status NVARCHAR(20) NOT NULL,
                CommandId INT NULL,
                Message NVARCHAR(300) NULL,
                CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsCommandAutomationRuns_CreatedAt DEFAULT SYSUTCDATETIME(),
                ProcessedAt DATETIME2 NULL,
                CONSTRAINT UQ_GpsCommandAutomationRuns_Trigger UNIQUE (AutomationId, TriggerKey, Sequence)
            );
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsCommandAutomationRuns_Due')
                CREATE INDEX IX_GpsCommandAutomationRuns_Due ON GpsCommandAutomationRuns(DueAtUtc) WHERE Status = N'Due';
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsCommandAutomationRuns_Automation')
                CREATE INDEX IX_GpsCommandAutomationRuns_Automation ON GpsCommandAutomationRuns(TenantId, AutomationId, CreatedAt DESC);
            """, cancellationToken: cancellationToken));

        // Platform-scope bookkeeping of the background worker (no company data in it).
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'GpsCommandJobCursors')
            CREATE TABLE GpsCommandJobCursors (
                Name NVARCHAR(40) NOT NULL CONSTRAINT PK_GpsCommandJobCursors PRIMARY KEY,
                Value BIGINT NOT NULL,
                UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsCommandJobCursors_UpdatedAt DEFAULT SYSUTCDATETIME()
            );

            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'GpsCommandAnnouncements')
            CREATE TABLE GpsCommandAnnouncements (
                CommandId INT NOT NULL,
                Status NVARCHAR(30) NOT NULL,
                TenantId INT NOT NULL,
                AnnouncedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsCommandAnnouncements_At DEFAULT SYSUTCDATETIME(),
                CONSTRAINT PK_GpsCommandAnnouncements PRIMARY KEY (CommandId, Status)
            );

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsDeviceCommands_Changed')
                CREATE INDEX IX_GpsDeviceCommands_Changed ON GpsDeviceCommands(UpdatedAt) WHERE IsDeleted = 0;
            """, cancellationToken: cancellationToken));

        // Start the alert cursor at the newest alert, so turning this on never replays history.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM GpsCommandJobCursors WHERE Name = N'alerts')
                INSERT INTO GpsCommandJobCursors (Name, Value)
                SELECT N'alerts', ISNULL(MAX(Id), 0) FROM GpsAlertEvents;
            IF NOT EXISTS (SELECT 1 FROM GpsCommandJobCursors WHERE Name = N'announce')
                INSERT INTO GpsCommandJobCursors (Name, Value)
                VALUES (N'announce', DATEDIFF_BIG(SECOND, '2000-01-01', SYSUTCDATETIME()));
            """, cancellationToken: cancellationToken));

        await SeedPermissionsAsync(connection, cancellationToken);
        logger.LogInformation("GpsCommandJobsMigration applied successfully.");
    }

    private static async Task SeedPermissionsAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        var catalog = new (string Code, string Description)[]
        {
            (GpsPermissions.CommandSchedule, "Create, change and delete recurring GPS command schedules"),
            (GpsPermissions.CommandAutomate, "Create, change and delete GPS command automations")
        };
        foreach (var (code, description) in catalog)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Permissions')
                AND NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
                INSERT INTO Permissions (ModuleName, PermissionCode, Description)
                VALUES (N'GPS', @Code, @Desc);
                """, new { Code = code, Desc = description }, cancellationToken: ct));
        }

        // Super admins hold every command permission.
        await TenantRolePermissionSeeder.AssignRolePermissionsForAllTenantsAsync(
            connection, "SUPER_ADMIN", catalog.Select(c => c.Code), ct);

        // Roles an administrator already trusted with commands get the matching new right:
        // whoever may send commands may schedule them; whoever may approve them may automate them.
        await GrantToHoldersAsync(connection, GpsPermissions.CommandSend, GpsPermissions.CommandSchedule, ct);
        await GrantToHoldersAsync(connection, GpsPermissions.CommandApprove, GpsPermissions.CommandAutomate, ct);
    }

    private static Task GrantToHoldersAsync(System.Data.IDbConnection connection, string held, string granted, CancellationToken ct)
        => connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO RolePermissions (RoleId, PermissionId)
            SELECT DISTINCT rp.RoleId, pNew.Id
            FROM RolePermissions rp
            INNER JOIN Permissions pHeld ON pHeld.Id = rp.PermissionId AND pHeld.PermissionCode = @Held
            CROSS JOIN Permissions pNew
            WHERE pNew.PermissionCode = @Granted
              AND NOT EXISTS (SELECT 1 FROM RolePermissions x WHERE x.RoleId = rp.RoleId AND x.PermissionId = pNew.Id);
            """, new { Held = held, Granted = granted }, cancellationToken: ct));
}
