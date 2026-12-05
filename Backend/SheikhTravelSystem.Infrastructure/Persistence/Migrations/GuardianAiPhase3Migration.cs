using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Phase 3 Advanced Protection &amp; Recovery for SheikhGo Guardian AI:
/// DeviceHealthHistory, ImmobilizationCommands, and Guardian.Immobilize (SUPER_ADMIN only).
/// </summary>
public static class GuardianAiPhase3Migration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await CreateTablesAsync(connection, cancellationToken);
        await SeedPermissionsAsync(connection, cancellationToken);

        logger.LogInformation("GuardianAiPhase3Migration applied successfully.");
    }

    private static async Task CreateTablesAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('dbo.DeviceHealthHistory', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.DeviceHealthHistory (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    GpsDeviceId INT NULL,
                    IsOnline BIT NOT NULL,
                    GpsSignalValid BIT NOT NULL,
                    SatelliteCount INT NULL,
                    GsmSignal INT NULL,
                    ExternalPowerConnected BIT NULL,
                    BackupBatteryPercent INT NULL,
                    RecordedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    CreatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                );
                CREATE INDEX IX_DeviceHealthHistory_Vehicle_Time
                    ON dbo.DeviceHealthHistory (TenantId, VehicleId, RecordedAt DESC);
            END

            IF OBJECT_ID('dbo.ImmobilizationCommands', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ImmobilizationCommands (
                    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    GpsDeviceId INT NULL,
                    CommandType NVARCHAR(32) NOT NULL,
                    Status NVARCHAR(32) NOT NULL,
                    RequestedBy NVARCHAR(200) NOT NULL,
                    AuthorizedBy NVARCHAR(200) NULL,
                    Reason NVARCHAR(500) NULL,
                    VerifiedStationary BIT NOT NULL DEFAULT 0,
                    SpeedAtRequest DECIMAL(10,2) NULL,
                    IgnitionAtRequest BIT NULL,
                    TraccarCommandId INT NULL,
                    RejectionReason NVARCHAR(500) NULL,
                    RequestedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    ExecutedAt DATETIME2 NULL,
                    AcknowledgedAt DATETIME2 NULL,
                    IsDeleted BIT NOT NULL DEFAULT 0
                );
                CREATE INDEX IX_ImmobilizationCommands_Tenant_Time
                    ON dbo.ImmobilizationCommands (TenantId, RequestedAt DESC)
                    WHERE IsDeleted = 0;
            END
            """, cancellationToken: ct));
    }

    private static async Task SeedPermissionsAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        var hasRbac = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Permissions')
                         AND EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Roles')
                         AND EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'RolePermissions')
                THEN 1 ELSE 0 END
            """, cancellationToken: ct)) == 1;

        if (!hasRbac)
            return;

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = @Code)
            INSERT INTO Permissions (ModuleName, PermissionCode, Description)
            VALUES (N'GPS', @Code, N'Request and authorize safe remote vehicle immobilization commands');

            IF COL_LENGTH('Permissions', 'ModuleKey') IS NOT NULL
            UPDATE Permissions
            SET DisplayName = N'Guardian AI Immobilize',
                Category = N'Security',
                Action = N'Immobilize',
                ModuleKey = N'GPS',
                Visible = 1
            WHERE PermissionCode = @Code;
            """,
            new { Code = GuardianPermissions.Immobilize },
            cancellationToken: ct));

        // Reserved for SUPER_ADMIN only (safety-critical command).
        await TenantRolePermissionSeeder.AssignRolePermissionsForTenantAsync(
            connection, PlatformTenant.Id, PlatformRoles.SuperAdmin, [GuardianPermissions.Immobilize], ct);
    }
}
