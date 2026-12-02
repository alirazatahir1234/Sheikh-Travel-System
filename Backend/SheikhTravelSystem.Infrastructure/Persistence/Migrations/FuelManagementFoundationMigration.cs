using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Foundation tables for the Fuel Management module:
/// FuelSensors, FuelReadings, FuelConfigurations + columns on Vehicles and FuelLogs.
/// </summary>
public static class FuelManagementFoundationMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        // ── 1. FuelSensors ──────────────────────────────────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'FuelSensors')
            BEGIN
                CREATE TABLE FuelSensors (
                    Id                    INT IDENTITY(1,1) PRIMARY KEY,
                    TenantId              INT NOT NULL,
                    VehicleId             INT NOT NULL,
                    SensorType            NVARCHAR(30)  NOT NULL,  -- Analog, DigitalRS232, CanObd, ManualOnly
                    SensorModel           NVARCHAR(100) NULL,
                    TankCapacityLiters    DECIMAL(10,2) NOT NULL,
                    CalibrationJson       NVARCHAR(MAX) NULL,      -- JSON: [{voltage, liters}, ...]
                    MinVoltage            DECIMAL(6,3)  NULL,      -- ADC empty-tank voltage
                    MaxVoltage            DECIMAL(6,3)  NULL,      -- ADC full-tank voltage
                    IsActive              BIT NOT NULL DEFAULT 1,
                    InstalledAt           DATETIME2     NULL,
                    CreatedAt             DATETIME2     NOT NULL DEFAULT GETUTCDATE(),
                    UpdatedAt             DATETIME2     NULL,
                    IsDeleted             BIT NOT NULL DEFAULT 0,
                    CONSTRAINT FK_FuelSensors_Tenants  FOREIGN KEY (TenantId)  REFERENCES Tenants(Id),
                    CONSTRAINT FK_FuelSensors_Vehicles FOREIGN KEY (VehicleId) REFERENCES Vehicles(Id)
                );

                CREATE UNIQUE INDEX IX_FuelSensors_Vehicle_Active
                    ON FuelSensors (VehicleId)
                    WHERE IsDeleted = 0 AND IsActive = 1;

                CREATE INDEX IX_FuelSensors_Tenant
                    ON FuelSensors (TenantId)
                    WHERE IsDeleted = 0;
            END
            """, cancellationToken: cancellationToken));

        // ── 2. FuelReadings (high-volume, BIGINT PK) ────────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'FuelReadings')
            BEGIN
                CREATE TABLE FuelReadings (
                    Id                 BIGINT IDENTITY(1,1) PRIMARY KEY,
                    TenantId           INT          NOT NULL,
                    VehicleId          INT          NOT NULL,
                    FuelSensorId       INT          NOT NULL,
                    RawValue           DECIMAL(10,3) NOT NULL,  -- raw ADC voltage or digital value
                    CalibratedLiters   DECIMAL(10,2) NULL,
                    FuelPercentage     DECIMAL(6,2)  NULL,
                    Latitude           FLOAT         NULL,
                    Longitude          FLOAT         NULL,
                    IgnitionStatus     BIT           NULL,
                    GpsPositionId      BIGINT        NULL,
                    ReadingSource      NVARCHAR(20)  NOT NULL DEFAULT N'Traccar',
                    DeviceTimestamp     DATETIME2     NOT NULL,
                    ServerTimestamp     DATETIME2     NOT NULL DEFAULT GETUTCDATE(),
                    IsDeleted          BIT           NOT NULL DEFAULT 0,
                    CONSTRAINT FK_FuelReadings_Tenants  FOREIGN KEY (TenantId)    REFERENCES Tenants(Id),
                    CONSTRAINT FK_FuelReadings_Vehicles FOREIGN KEY (VehicleId)   REFERENCES Vehicles(Id),
                    CONSTRAINT FK_FuelReadings_Sensors  FOREIGN KEY (FuelSensorId) REFERENCES FuelSensors(Id)
                );

                CREATE INDEX IX_FuelReadings_Vehicle_Time
                    ON FuelReadings (VehicleId, DeviceTimestamp DESC)
                    WHERE IsDeleted = 0;

                CREATE INDEX IX_FuelReadings_Tenant_Time
                    ON FuelReadings (TenantId, DeviceTimestamp DESC)
                    WHERE IsDeleted = 0;
            END
            """, cancellationToken: cancellationToken));

        // ── 3. FuelConfigurations (one per tenant) ──────────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'FuelConfigurations')
            BEGIN
                CREATE TABLE FuelConfigurations (
                    Id                          INT IDENTITY(1,1) PRIMARY KEY,
                    TenantId                    INT           NOT NULL,
                    RefillThresholdLiters       DECIMAL(10,2) NOT NULL DEFAULT 5.0,
                    RefillStabilitySeconds      INT           NOT NULL DEFAULT 300,
                    TheftDropThresholdLiters     DECIMAL(10,2) NOT NULL DEFAULT 5.0,
                    TheftIgnitionOffOnly        BIT           NOT NULL DEFAULT 0,
                    SensorNoiseToleranceLiters  DECIMAL(6,2)  NOT NULL DEFAULT 2.0,
                    ReadingRetentionDays        INT           NOT NULL DEFAULT 90,
                    SmoothingWindowSize         INT           NOT NULL DEFAULT 3,
                    CreatedAt                   DATETIME2     NOT NULL DEFAULT GETUTCDATE(),
                    UpdatedAt                   DATETIME2     NULL,
                    CONSTRAINT FK_FuelConfigurations_Tenants FOREIGN KEY (TenantId) REFERENCES Tenants(Id),
                    CONSTRAINT UQ_FuelConfigurations_Tenant UNIQUE (TenantId)
                );
            END
            """, cancellationToken: cancellationToken));

        // ── 4. Columns on Vehicles ──────────────────────────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('Vehicles', 'TankCapacityLiters') IS NULL
                ALTER TABLE Vehicles ADD TankCapacityLiters DECIMAL(10,2) NULL;
            IF COL_LENGTH('Vehicles', 'FuelSensorId') IS NULL
                ALTER TABLE Vehicles ADD FuelSensorId INT NULL;
            """, cancellationToken: cancellationToken));

        // ── 5. Columns on FuelLogs (location + verification) ────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'FuelLogs')
            BEGIN
                IF COL_LENGTH('FuelLogs', 'Latitude') IS NULL
                    ALTER TABLE FuelLogs ADD Latitude FLOAT NULL;
                IF COL_LENGTH('FuelLogs', 'Longitude') IS NULL
                    ALTER TABLE FuelLogs ADD Longitude FLOAT NULL;
                IF COL_LENGTH('FuelLogs', 'LocationAddress') IS NULL
                    ALTER TABLE FuelLogs ADD LocationAddress NVARCHAR(500) NULL;
                IF COL_LENGTH('FuelLogs', 'VerificationStatus') IS NULL
                    ALTER TABLE FuelLogs ADD VerificationStatus NVARCHAR(30) NOT NULL DEFAULT N'Pending';
            END
            """, cancellationToken: cancellationToken));

        // ── 6. Register FUEL_MANAGEMENT module ──────────────────────────────
        if (await TableExistsAsync(connection, "Modules", cancellationToken))
        {
            const string code = "FUEL_MANAGEMENT";
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (SELECT 1 FROM Modules WHERE ModuleCode = @Code)
                    INSERT INTO Modules (ModuleCode, ModuleName, DisplayName, Description, Category, Icon, Route, SortOrder,
                        DependenciesJson, Visible, IsMobileSupported, IsAISupported, IsGPSSupported, Status, LegacyKeysJson)
                    VALUES (@Code, N'Fuel Management', N'Fuel Management',
                        N'Real-time fuel monitoring with sensor integration, refill detection, theft alerts and consumption analytics',
                        N'Fleet', N'local_gas_station', N'/fuel-management', 216,
                        N'["GPS","fuel-logs"]', 1, 1, 0, 1, N'Active', N'["fuel-management","fuel-sensors"]');
                """, new { Code = code }, cancellationToken: cancellationToken));

            if (await TableExistsAsync(connection, "TenantModules", cancellationToken))
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO TenantModules (TenantId, ModuleId)
                    SELECT DISTINCT tm.TenantId, m.Id
                    FROM TenantModules tm
                    INNER JOIN Modules parent ON parent.Id = tm.ModuleId AND parent.ModuleCode = N'GPS'
                    CROSS JOIN Modules m
                    WHERE m.ModuleCode = @Code
                      AND NOT EXISTS (
                          SELECT 1 FROM TenantModules x
                          WHERE x.TenantId = tm.TenantId AND x.ModuleId = m.Id)
                    """, new { Code = code }, cancellationToken: cancellationToken));
            }
        }

        // ── 7. Permissions for fuel sensor management ───────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'Permissions')
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = N'FuelSensor.View')
                    INSERT INTO Permissions (ModuleName, PermissionCode, Description)
                    VALUES (N'Fuel', N'FuelSensor.View', N'View fuel sensor registrations and readings');
                IF NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = N'FuelSensor.Manage')
                    INSERT INTO Permissions (ModuleName, PermissionCode, Description)
                    VALUES (N'Fuel', N'FuelSensor.Manage', N'Register, configure and calibrate fuel sensors');
                IF NOT EXISTS (SELECT 1 FROM Permissions WHERE PermissionCode = N'FuelConfig.Manage')
                    INSERT INTO Permissions (ModuleName, PermissionCode, Description)
                    VALUES (N'Fuel', N'FuelConfig.Manage', N'Configure fuel detection thresholds');
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation("FuelManagementFoundationMigration applied successfully.");
    }

    private static async Task<bool> TableExistsAsync(
        System.Data.IDbConnection connection,
        string table,
        CancellationToken cancellationToken)
    {
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID(@Table, 'U') IS NOT NULL THEN 1 ELSE 0 END",
            new { Table = table },
            cancellationToken: cancellationToken)) == 1;
    }
}
