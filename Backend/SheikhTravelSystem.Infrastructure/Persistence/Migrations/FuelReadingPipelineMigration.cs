using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Adds calibrated fuel columns to VehicleCurrentLocation + a tracking column on GpsPositions
/// for the fuel reading processor to know which positions have been processed.
/// </summary>
public static class FuelReadingPipelineMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        // ── Calibrated fuel fields on VehicleCurrentLocation ────────────────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('VehicleCurrentLocation', 'CalibratedFuelLiters') IS NULL
                ALTER TABLE VehicleCurrentLocation ADD CalibratedFuelLiters DECIMAL(10,2) NULL;
            IF COL_LENGTH('VehicleCurrentLocation', 'FuelPercentage') IS NULL
                ALTER TABLE VehicleCurrentLocation ADD FuelPercentage DECIMAL(6,2) NULL;
            IF COL_LENGTH('VehicleCurrentLocation', 'LastFuelReadingAt') IS NULL
                ALTER TABLE VehicleCurrentLocation ADD LastFuelReadingAt DATETIME2 NULL;
            """, cancellationToken: cancellationToken));

        // ── FuelReadingProcessed flag on GpsPositions ───────────────────────
        // The processor scans recent GpsPositions with FuelLevel IS NOT NULL
        // and FuelReadingProcessed = 0 to avoid reprocessing.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF COL_LENGTH('GpsPositions', 'FuelReadingProcessed') IS NULL
                ALTER TABLE GpsPositions ADD FuelReadingProcessed BIT NOT NULL DEFAULT 0;
            """, cancellationToken: cancellationToken));

        // ── Index for the processor to find unprocessed fuel positions ──────
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_GpsPositions_FuelUnprocessed')
                CREATE INDEX IX_GpsPositions_FuelUnprocessed
                ON GpsPositions (VehicleId, RecordedAt DESC)
                WHERE FuelLevel IS NOT NULL AND FuelReadingProcessed = 0;
            """, cancellationToken: cancellationToken));

        logger.LogInformation("FuelReadingPipelineMigration applied successfully.");
    }
}
