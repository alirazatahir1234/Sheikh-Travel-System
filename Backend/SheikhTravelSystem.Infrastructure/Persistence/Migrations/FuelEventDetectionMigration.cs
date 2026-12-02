using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Tables for fuel event detection: FuelRefillEvents, FuelTheftAlerts, FuelConsumptionRecords.
/// </summary>
public static class FuelEventDetectionMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        // ── 1. FuelRefillEvents ─────────────────────────────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'FuelRefillEvents')
            BEGIN
                CREATE TABLE FuelRefillEvents (
                    Id                   INT IDENTITY(1,1) PRIMARY KEY,
                    TenantId             INT           NOT NULL,
                    VehicleId            INT           NOT NULL,
                    DriverId             INT           NULL,
                    PreviousLevelLiters  DECIMAL(10,2) NOT NULL,
                    NewLevelLiters       DECIMAL(10,2) NOT NULL,
                    FuelAddedLiters      DECIMAL(10,2) NOT NULL,
                    Latitude             FLOAT         NULL,
                    Longitude            FLOAT         NULL,
                    LocationAddress      NVARCHAR(500) NULL,
                    DetectionMethod      NVARCHAR(30)  NOT NULL DEFAULT N'Automatic',
                    SensorReadingId      BIGINT        NULL,
                    FuelTransactionId    INT           NULL,
                    VerificationStatus   NVARCHAR(30)  NOT NULL DEFAULT N'Pending',
                    EventTime            DATETIME2     NOT NULL,
                    CreatedAt            DATETIME2     NOT NULL DEFAULT GETUTCDATE(),
                    IsDeleted            BIT           NOT NULL DEFAULT 0,
                    CONSTRAINT FK_FuelRefillEvents_Tenants  FOREIGN KEY (TenantId)  REFERENCES Tenants(Id),
                    CONSTRAINT FK_FuelRefillEvents_Vehicles FOREIGN KEY (VehicleId) REFERENCES Vehicles(Id)
                );

                CREATE INDEX IX_FuelRefillEvents_Vehicle_Time
                    ON FuelRefillEvents (VehicleId, EventTime DESC)
                    WHERE IsDeleted = 0;

                CREATE INDEX IX_FuelRefillEvents_Tenant_Time
                    ON FuelRefillEvents (TenantId, EventTime DESC)
                    WHERE IsDeleted = 0;
            END
            """, cancellationToken: cancellationToken));

        // ── 2. FuelTheftAlerts ──────────────────────────────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'FuelTheftAlerts')
            BEGIN
                CREATE TABLE FuelTheftAlerts (
                    Id                   INT IDENTITY(1,1) PRIMARY KEY,
                    TenantId             INT           NOT NULL,
                    VehicleId            INT           NOT NULL,
                    PreviousLevelLiters  DECIMAL(10,2) NOT NULL,
                    CurrentLevelLiters   DECIMAL(10,2) NOT NULL,
                    FuelLostLiters       DECIMAL(10,2) NOT NULL,
                    Latitude             FLOAT         NULL,
                    Longitude            FLOAT         NULL,
                    IgnitionAtEvent      BIT           NULL,
                    VehicleMoving        BIT           NULL,
                    Severity             NVARCHAR(20)  NOT NULL,
                    AlertStatus          NVARCHAR(30)  NOT NULL DEFAULT N'Open',
                    GpsAlertEventId      INT           NULL,
                    EventTime            DATETIME2     NOT NULL,
                    ResolvedAt           DATETIME2     NULL,
                    ResolvedBy           NVARCHAR(100) NULL,
                    Notes                NVARCHAR(1000) NULL,
                    CreatedAt            DATETIME2     NOT NULL DEFAULT GETUTCDATE(),
                    IsDeleted            BIT           NOT NULL DEFAULT 0,
                    CONSTRAINT FK_FuelTheftAlerts_Tenants  FOREIGN KEY (TenantId)  REFERENCES Tenants(Id),
                    CONSTRAINT FK_FuelTheftAlerts_Vehicles FOREIGN KEY (VehicleId) REFERENCES Vehicles(Id)
                );

                CREATE INDEX IX_FuelTheftAlerts_Tenant_Status
                    ON FuelTheftAlerts (TenantId, AlertStatus, EventTime DESC)
                    WHERE IsDeleted = 0;

                CREATE INDEX IX_FuelTheftAlerts_Vehicle
                    ON FuelTheftAlerts (VehicleId, EventTime DESC)
                    WHERE IsDeleted = 0;
            END
            """, cancellationToken: cancellationToken));

        // ── 3. FuelConsumptionRecords ───────────────────────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'FuelConsumptionRecords')
            BEGIN
                CREATE TABLE FuelConsumptionRecords (
                    Id                       INT IDENTITY(1,1) PRIMARY KEY,
                    TenantId                 INT           NOT NULL,
                    VehicleId                INT           NOT NULL,
                    DriverId                 INT           NULL,
                    TripId                   INT           NULL,
                    PeriodType               NVARCHAR(20)  NOT NULL,
                    PeriodStart              DATETIME2     NOT NULL,
                    PeriodEnd                DATETIME2     NOT NULL,
                    StartLevelLiters         DECIMAL(10,2) NULL,
                    EndLevelLiters           DECIMAL(10,2) NULL,
                    FuelConsumedLiters       DECIMAL(10,2) NULL,
                    DistanceKm               DECIMAL(12,2) NULL,
                    KmPerLiter               DECIMAL(8,2)  NULL,
                    LitersPer100Km           DECIMAL(8,2)  NULL,
                    FuelAddedDuringPeriod    DECIMAL(10,2) NOT NULL DEFAULT 0,
                    CalculationMethod        NVARCHAR(30)  NOT NULL DEFAULT N'SensorBased',
                    CreatedAt                DATETIME2     NOT NULL DEFAULT GETUTCDATE(),
                    IsDeleted                BIT           NOT NULL DEFAULT 0,
                    CONSTRAINT FK_FuelConsumptionRecords_Tenants  FOREIGN KEY (TenantId)  REFERENCES Tenants(Id),
                    CONSTRAINT FK_FuelConsumptionRecords_Vehicles FOREIGN KEY (VehicleId) REFERENCES Vehicles(Id)
                );

                CREATE INDEX IX_FuelConsumptionRecords_Vehicle_Period
                    ON FuelConsumptionRecords (VehicleId, PeriodType, PeriodStart DESC)
                    WHERE IsDeleted = 0;

                CREATE INDEX IX_FuelConsumptionRecords_Tenant_Period
                    ON FuelConsumptionRecords (TenantId, PeriodType, PeriodStart DESC)
                    WHERE IsDeleted = 0;
            END
            """, cancellationToken: cancellationToken));

        // ── 4. Tracking column for detection watermark ──────────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('FuelReadings', 'EventProcessed') IS NULL
                ALTER TABLE FuelReadings ADD EventProcessed BIT NOT NULL DEFAULT 0;
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_FuelReadings_EventUnprocessed')
                CREATE INDEX IX_FuelReadings_EventUnprocessed
                ON FuelReadings (VehicleId, DeviceTimestamp ASC)
                WHERE EventProcessed = 0 AND IsDeleted = 0;
            """, cancellationToken: cancellationToken));

        logger.LogInformation("FuelEventDetectionMigration applied successfully.");
    }
}
