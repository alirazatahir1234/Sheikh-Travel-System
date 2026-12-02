using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Maintenance redesign, phase 2 (idempotent): the tracker signals the predictions read (one row per vehicle, day and
/// signal — no positions, no coordinates), mechanics' "not accurate" feedback, and a per-vehicle warranty and resale
/// profile for the health screen and the repair-or-replace hint.
/// </summary>
public static class MaintenancePredictionsMigration
{
    public static async Task ApplyAsync(IDbConnectionFactory dbFactory, ILogger logger, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID('VehicleSignalDaily') IS NULL
            CREATE TABLE VehicleSignalDaily (
                TenantId INT NOT NULL,
                VehicleId INT NOT NULL,
                Day DATE NOT NULL,
                Signal NVARCHAR(30) NOT NULL,
                MinValue DECIMAL(12,2) NULL,
                MaxValue DECIMAL(12,2) NULL,
                LastValue DECIMAL(12,2) NULL,
                Codes NVARCHAR(400) NULL,
                Samples INT NOT NULL CONSTRAINT DF_VehicleSignalDaily_Samples DEFAULT (0),
                LastAt DATETIME2 NOT NULL,
                CONSTRAINT PK_VehicleSignalDaily PRIMARY KEY (VehicleId, Day, Signal),
                CONSTRAINT FK_VehicleSignalDaily_Vehicles FOREIGN KEY (VehicleId) REFERENCES Vehicles(Id)
            );
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_VehicleSignalDaily_Tenant_Day')
                CREATE INDEX IX_VehicleSignalDaily_Tenant_Day ON VehicleSignalDaily (TenantId, Day) INCLUDE (Signal);

            IF OBJECT_ID('MaintenancePredictionFeedback') IS NULL
            CREATE TABLE MaintenancePredictionFeedback (
                Id INT IDENTITY(1,1) PRIMARY KEY,
                TenantId INT NOT NULL,
                VehicleId INT NOT NULL,
                Component NVARCHAR(20) NOT NULL,
                Verdict NVARCHAR(20) NOT NULL,
                Note NVARCHAR(500) NULL,
                CreatedByUserId INT NULL,
                CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_MaintenancePredictionFeedback_At DEFAULT (SYSUTCDATETIME())
            );
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MaintenancePredictionFeedback_Vehicle')
                CREATE INDEX IX_MaintenancePredictionFeedback_Vehicle ON MaintenancePredictionFeedback (TenantId, VehicleId, CreatedAt);

            IF OBJECT_ID('VehicleMaintenanceProfile') IS NULL
            CREATE TABLE VehicleMaintenanceProfile (
                VehicleId INT NOT NULL PRIMARY KEY,
                TenantId INT NOT NULL,
                ResaleValue DECIMAL(18,2) NULL,
                WarrantyUntil DATE NULL,
                WarrantyKm DECIMAL(12,1) NULL,
                UpdatedAt DATETIME2 NULL,
                UpdatedBy NVARCHAR(100) NULL,
                CONSTRAINT FK_VehicleMaintenanceProfile_Vehicles FOREIGN KEY (VehicleId) REFERENCES Vehicles(Id)
            );
            """, cancellationToken: cancellationToken, commandTimeout: 120));
        logger.LogInformation("MaintenancePredictionsMigration applied (signals, feedback, vehicle profile).");
    }
}
