using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// SIM SMS &amp; Calls repairs (2026-12-22), idempotent:
/// 1. Seeds the global <c>jimi_ev26r</c> capability row. Without it every EV26R tracker fell back to
///    "no direct SMS, no call", so Sync via GPRS compiled 0 commands and no contact was ever synced.
/// 2. Renumbers duplicate SOS slots (all contacts were saved on slot 1 because the form defaulted to it).
/// 3. Adds <c>GpsAlerts.ContactTrackerSync</c>: which contact was pushed to which tracker. A fleet-wide
///    contact sits on several trackers, and one IsSyncedToTracker flag could not say which.
/// </summary>
public static class GpsSimAlertEv26rCapabilityMigration
{
    public const string Ev26rNotes =
        "Jimi EV26R (Operational Commands Manual V1.0). Direct SIM SMS field-tested 2026-12-21: the tracker SIM " +
        "SMSed its SOS numbers on ACC ON/OFF (firmware text \"Attention please, ACC ON\"). Auto-Call (P2 modes 2/3 on " +
        "POWERALM, PULLALM, MOVING, SOS) follows the manual and is not yet tested on a device. COLLIDE, ACCALM, SPEED, " +
        "SPEEDCHECK, SWERVE and FENCE accept SMS only.";

    /// <summary>Inserts the global jimi_ev26r capability row when it is missing. Params: @EventsJson, @Notes.</summary>
    public const string SeedEv26rCapabilitySql = """
            IF NOT EXISTS (
                SELECT 1 FROM GpsAlerts.DeviceAlertCapabilities
                WHERE TenantId IS NULL AND GpsDeviceId IS NULL AND CatalogKey = N'jimi_ev26r')
            INSERT INTO GpsAlerts.DeviceAlertCapabilities (
                TenantId, GpsDeviceId, CatalogKey, BrandName, ModelName, CommandProtocolFamily,
                SupportsDirectTrackerSms, SupportsDirectTrackerVoiceCall, SupportsPerEventSmsToggle,
                SupportsDeviceSideGeofence, MaxAuthorizedNumbers, FirmwareVerificationStatus,
                SupportedEventsJson, Notes)
            VALUES (
                NULL, NULL, N'jimi_ev26r', N'Jimi IoT', N'EV26R', N'JimiGt06',
                1, 1, 1,
                1, 3, N'Verified',
                @EventsJson, @Notes);
            """;

    /// <summary>
    /// Duplicate slots inside one scope (company + vehicle, or company fleet-wide): renumber that
    /// scope's active contacts 1, 2, 3… by (slot, Id). A scope without duplicates is left alone,
    /// so a second run changes nothing.
    /// </summary>
    public const string RenumberDuplicateSlotsSql = """
            ;WITH dupScopes AS (
                SELECT TenantId, ISNULL(VehicleId, 0) AS ScopeId
                FROM GpsAlerts.CustomerAlertContacts
                WHERE IsActive = 1
                GROUP BY TenantId, ISNULL(VehicleId, 0), SlotIndex
                HAVING COUNT(1) > 1
            ),
            ranked AS (
                SELECT c.Id, c.SlotIndex,
                       ROW_NUMBER() OVER (PARTITION BY c.TenantId, ISNULL(c.VehicleId, 0) ORDER BY c.SlotIndex, c.Id) AS NewSlot
                FROM GpsAlerts.CustomerAlertContacts c
                WHERE c.IsActive = 1
                  AND EXISTS (SELECT 1 FROM dupScopes s WHERE s.TenantId = c.TenantId AND s.ScopeId = ISNULL(c.VehicleId, 0))
            )
            UPDATE c
            SET SlotIndex = r.NewSlot, IsSyncedToTracker = 0, UpdatedAt = SYSUTCDATETIME()
            FROM GpsAlerts.CustomerAlertContacts c
            INNER JOIN ranked r ON r.Id = c.Id
            WHERE r.NewSlot <= 5 AND r.NewSlot <> c.SlotIndex;
            """;

    public const string AllEventsJson = """["ignition_on","ignition_off","geofence_enter","geofence_exit","collision","harsh_cornering","harsh_braking","harsh_acceleration","speed_exceeded","power_cut","device_tamper","low_battery","vehicle_movement","sos"]""";

    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var schemaReady = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID(N'GpsAlerts.DeviceAlertCapabilities', N'U') IS NOT NULL THEN 1 ELSE 0 END;",
            cancellationToken: cancellationToken));
        if (schemaReady == 0)
        {
            logger.LogInformation("GpsSimAlertEv26rCapabilityMigration skipped: GpsAlerts schema not present.");
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(SeedEv26rCapabilitySql, new { EventsJson = AllEventsJson, Notes = Ev26rNotes }, cancellationToken: cancellationToken));

        var renumbered = await connection.ExecuteAsync(new CommandDefinition(RenumberDuplicateSlotsSql, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'GpsAlerts.ContactTrackerSync', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.ContactTrackerSync (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_ContactTrackerSync PRIMARY KEY,
                    TenantId INT NOT NULL,
                    ContactId INT NOT NULL,
                    GpsDeviceId INT NOT NULL,
                    DeviceSlot INT NOT NULL,
                    SyncedAtUtc DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_ContactTrackerSync_At DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT UX_GpsAlerts_ContactTrackerSync UNIQUE (ContactId, GpsDeviceId),
                    CONSTRAINT FK_GpsAlerts_ContactTrackerSync_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
                CREATE INDEX IX_GpsAlerts_ContactTrackerSync_Device
                    ON GpsAlerts.ContactTrackerSync (TenantId, GpsDeviceId);
            END
            """, cancellationToken: cancellationToken));

        logger.LogInformation(
            "GpsSimAlertEv26rCapabilityMigration applied ({Renumbered} contact slot(s) renumbered).", renumbered);
    }
}
