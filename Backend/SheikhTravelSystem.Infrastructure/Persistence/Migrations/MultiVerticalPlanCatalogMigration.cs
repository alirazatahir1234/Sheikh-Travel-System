using System.Data;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Chunk B.2 — Additive schema for the multi-vertical plan catalog.
/// <para>
/// Adds two nullable columns to <c>SubscriptionPlanVersions</c> (<c>VerticalCode</c>,
/// <c>IncludedVerticalsJson</c>) and two to <c>Modules</c> (<c>OwningVerticalCode</c>, <c>Band</c>),
/// then backfills the four seeded plans and every module currently in <see cref="TenantModuleCatalog.All"/>.
/// </para>
/// <para>
/// <b>Non-destructive and idempotent.</b> No existing column is changed, no row is deleted. Every
/// <c>ALTER TABLE</c> is guarded by an <c>INFORMATION_SCHEMA.COLUMNS</c> existence check; every
/// backfill <c>UPDATE</c> targets rows whose new column is still <c>NULL</c> or whose new default
/// has not been populated yet. Re-running the migration is a no-op.
/// </para>
/// <para>
/// <b>Rollback.</b> To revert, drop the four columns:
/// <code>
/// ALTER TABLE Modules DROP COLUMN OwningVerticalCode;
/// ALTER TABLE Modules DROP COLUMN Band;
/// ALTER TABLE SubscriptionPlanVersions DROP COLUMN VerticalCode;
/// ALTER TABLE SubscriptionPlanVersions DROP COLUMN IncludedVerticalsJson;
/// </code>
/// Nothing else references the new columns until Chunk B.3 (/verticals endpoint) and B.4 (entitlement
/// wiring) land, so the drop is safe as long as neither of those is live in production.
/// </para>
/// </summary>
public static class MultiVerticalPlanCatalogMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open) connection.Open();

        await AddColumnsAsync(connection, cancellationToken);
        var planRows = await BackfillPlanVersionsAsync(connection, cancellationToken);
        var moduleRows = await BackfillModulesAsync(connection, cancellationToken);

        logger.LogInformation(
            "MultiVerticalPlanCatalogMigration applied ({Plans} plan versions tagged, {Modules} modules tagged).",
            planRows, moduleRows);
    }

    // ── Schema ───────────────────────────────────────────────────────────────────────────────

    private static async Task AddColumnsAsync(IDbConnection connection, CancellationToken ct)
    {
        await AddColumnIfMissingAsync(connection,
            "SubscriptionPlanVersions", "VerticalCode", "NVARCHAR(32) NULL", ct);
        await AddColumnIfMissingAsync(connection,
            "SubscriptionPlanVersions", "IncludedVerticalsJson", "NVARCHAR(512) NULL", ct);
        await AddColumnIfMissingAsync(connection,
            "Modules", "OwningVerticalCode", "NVARCHAR(32) NULL", ct);
        // Band carries a non-null default so existing rows read as 'VerticalOwned'; the backfill
        // below reclassifies Platform / Shared modules.
        await AddColumnIfMissingAsync(connection,
            "Modules", "Band",
            "NVARCHAR(16) NOT NULL CONSTRAINT DF_Modules_Band DEFAULT N'VerticalOwned'", ct);
    }

    private static async Task AddColumnIfMissingAsync(
        IDbConnection connection, string table, string column, string definition, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition($"""
            IF NOT EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_NAME = @Table AND COLUMN_NAME = @Column)
                ALTER TABLE [{table}] ADD [{column}] {definition};
            """,
            new { Table = table, Column = column },
            cancellationToken: ct));
    }

    // ── Backfill: SubscriptionPlanVersions ───────────────────────────────────────────────────

    /// <summary>
    /// Pre-vertical plans keyed by <c>PlanCode</c>. PRO is treated as an Enterprise that composes
    /// Fleet Tracking + Vehicle Rental + Travel & Visa — matches its current module set — while
    /// ENTERPRISE composes all four verticals. STARTER maps to Fleet Tracking and RENTAL to Vehicle
    /// Rental. An unknown <c>PlanCode</c> is left untagged (NULL); the Super Admin fills it in from
    /// the Plan Editor once the vertical UI lands.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, (string Vertical, string[]? Included)> PlanCodeBackfill =
        new Dictionary<string, (string, string[]?)>(StringComparer.OrdinalIgnoreCase)
        {
            ["STARTER"]    = (PlanVerticalCatalog.FleetTrackingCode, null),
            ["RENTAL"]     = (PlanVerticalCatalog.VehicleRentalCode, null),
            ["PRO"]        = (PlanVerticalCatalog.EnterpriseCode,
                [PlanVerticalCatalog.FleetTrackingCode,
                 PlanVerticalCatalog.VehicleRentalCode,
                 PlanVerticalCatalog.TravelVisaCode]),
            ["ENTERPRISE"] = (PlanVerticalCatalog.EnterpriseCode,
                [PlanVerticalCatalog.FleetTrackingCode,
                 PlanVerticalCatalog.VehicleRentalCode,
                 PlanVerticalCatalog.TravelVisaCode,
                 PlanVerticalCatalog.CargoLogisticsCode]),
        };

    private static async Task<int> BackfillPlanVersionsAsync(IDbConnection connection, CancellationToken ct)
    {
        var updated = 0;
        foreach (var (planCode, mapping) in PlanCodeBackfill)
        {
            var includedJson = mapping.Included is null
                ? null
                : JsonSerializer.Serialize(mapping.Included);

            // Only touch rows whose VerticalCode is still NULL (keeps a Super Admin's manual tag).
            var rows = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.SubscriptionPlanVersions
                SET VerticalCode = @VerticalCode,
                    IncludedVerticalsJson = @IncludedVerticalsJson
                WHERE PlanCode = @PlanCode
                  AND VerticalCode IS NULL;
                """,
                new { PlanCode = planCode, VerticalCode = mapping.Vertical, IncludedVerticalsJson = includedJson },
                cancellationToken: ct));
            updated += rows;
        }
        return updated;
    }

    // ── Backfill: Modules ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Module → (Band, OwningVerticalCode). Mirrors the taxonomy in <see cref="PlanVerticalCatalog"/>:
    /// Platform = app shell (always on), Shared = reusable across verticals (no owner),
    /// VerticalOwned = belongs to exactly one vertical.
    /// </summary>
    private static readonly IReadOnlyList<(string ModuleCode, string Band, string? OwningVertical)> ModuleBackfill =
    [
        // Platform shell
        ("DASHBOARD", "Platform", null),
        ("ACCESS",    "Platform", null),

        // Shared
        ("CRM",       "Shared", null),
        ("FINANCE",   "Shared", null),
        ("HR",        "Shared", null),
        ("ANALYTICS", "Shared", null),
        (TenantModuleCatalog.AiAssistantModuleCode, "Shared", null),

        // Fleet Tracking vertical
        ("GPS",    "VerticalOwned", PlanVerticalCatalog.FleetTrackingCode),
        ("FLEET",  "VerticalOwned", PlanVerticalCatalog.FleetTrackingCode),
        (AlertModuleCatalog.AlertsModuleCode, "VerticalOwned", PlanVerticalCatalog.FleetTrackingCode),

        // Vehicle Rental vertical
        ("RENTAL", "VerticalOwned", PlanVerticalCatalog.VehicleRentalCode),

        // Travel & Visa vertical
        (TenantModuleCatalog.TravelAgencyModuleCode, "VerticalOwned", PlanVerticalCatalog.TravelVisaCode),
        (TenantModuleCatalog.TravelRoutesModuleCode, "VerticalOwned", PlanVerticalCatalog.TravelVisaCode),
        (TenantModuleCatalog.BookingsModuleCode,     "VerticalOwned", PlanVerticalCatalog.TravelVisaCode),

        // Cargo & Logistics vertical
        (TenantModuleCatalog.CargoClearanceModuleCode, "VerticalOwned", PlanVerticalCatalog.CargoLogisticsCode),
    ];

    private static async Task<int> BackfillModulesAsync(IDbConnection connection, CancellationToken ct)
    {
        var updated = 0;

        foreach (var (moduleCode, band, owningVertical) in ModuleBackfill)
        {
            // Only touch rows that still carry the default Band and no OwningVerticalCode: an
            // operator who has already set these keeps their edit.
            var rows = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.Modules
                SET Band = @Band,
                    OwningVerticalCode = @OwningVerticalCode
                WHERE ModuleCode = @ModuleCode
                  AND Band = N'VerticalOwned'
                  AND OwningVerticalCode IS NULL;
                """,
                new { ModuleCode = moduleCode, Band = band, OwningVerticalCode = owningVertical },
                cancellationToken: ct));
            updated += rows;
        }

        // Alert-type codes vary (ALERT_SOS, ALERT_IGNITION_ON, …) and are generated from
        // AlertModuleCatalog; they all belong to Fleet Tracking as children of ALERTS.
        var alertRows = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.Modules
            SET Band = N'VerticalOwned',
                OwningVerticalCode = @OwningVerticalCode
            WHERE ModuleCode LIKE N'ALERT[_]%'
              AND OwningVerticalCode IS NULL;
            """,
            new { OwningVerticalCode = PlanVerticalCatalog.FleetTrackingCode },
            cancellationToken: ct));
        updated += alertRows;

        return updated;
    }
}
