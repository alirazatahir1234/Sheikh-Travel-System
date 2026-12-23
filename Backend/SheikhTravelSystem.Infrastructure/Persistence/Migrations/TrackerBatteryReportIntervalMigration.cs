using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// Configures battery-saving GPS report interval templates (default Ignition ON: 10s, Ignition OFF: 1800s / 30 min)
/// across GT06/Jimi/Concox, Teltonika, and Sinotrack tracker models in the GPS Command Center.
/// </summary>
public static class TrackerBatteryReportIntervalMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        var hasTables = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN OBJECT_ID('GpsCommandDefinitions', 'U') IS NOT NULL
                         AND OBJECT_ID('GpsCommandParameterDefinitions', 'U') IS NOT NULL
                         AND OBJECT_ID('GpsCommandTemplates', 'U') IS NOT NULL
                         AND OBJECT_ID('TrackerModels', 'U') IS NOT NULL
                        THEN 1 ELSE 0 END;
            """, cancellationToken: cancellationToken)) == 1;

        if (!hasTables)
            return;

        // Ensure heartbeat command definition exists and has a clear label.
        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM GpsCommandDefinitions WHERE CommandKey = N'heartbeat')
                INSERT INTO GpsCommandDefinitions
                    (CommandKey, DisplayName, Category, RequiredCapabilityKey, DangerLevel, RequiresApproval, RequiresReason, SortOrder, IsActive)
                VALUES (N'heartbeat', N'Report Interval (Battery Saver)', N'Installation', NULL, N'Medium', 0, 0, 160, 1);
            ELSE
                UPDATE GpsCommandDefinitions
                SET DisplayName = N'Report Interval (Battery Saver)',
                    IsActive = 1,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE CommandKey = N'heartbeat';
            """, cancellationToken: cancellationToken));

        // Make legacy single intervalSeconds optional and add Ignition ON (10s) / Ignition OFF (1800s / 30 min) parameters.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsCommandParameterDefinitions
            SET IsRequired = 0, DefaultValue = N'1800'
            WHERE CommandKey = N'heartbeat' AND ParamKey = N'intervalSeconds';

            IF NOT EXISTS (SELECT 1 FROM GpsCommandParameterDefinitions WHERE CommandKey = N'heartbeat' AND ParamKey = N'ignitionOnSeconds')
                INSERT INTO GpsCommandParameterDefinitions
                    (CommandKey, ParamKey, DisplayName, DataType, IsRequired, DefaultValue, MinValue, MaxValue, SortOrder)
                VALUES (N'heartbeat', N'ignitionOnSeconds', N'Ignition ON interval (seconds)', N'int', 1, N'10', 5, 3600, 1);
            ELSE
                UPDATE GpsCommandParameterDefinitions
                SET DefaultValue = N'10', MinValue = 5, MaxValue = 3600, IsRequired = 1, SortOrder = 1
                WHERE CommandKey = N'heartbeat' AND ParamKey = N'ignitionOnSeconds';

            IF NOT EXISTS (SELECT 1 FROM GpsCommandParameterDefinitions WHERE CommandKey = N'heartbeat' AND ParamKey = N'ignitionOffSeconds')
                INSERT INTO GpsCommandParameterDefinitions
                    (CommandKey, ParamKey, DisplayName, DataType, IsRequired, DefaultValue, MinValue, MaxValue, SortOrder)
                VALUES (N'heartbeat', N'ignitionOffSeconds', N'Ignition OFF interval (seconds)', N'int', 1, N'1800', 60, 86400, 2);
            ELSE
                UPDATE GpsCommandParameterDefinitions
                SET DefaultValue = N'1800', MinValue = 60, MaxValue = 86400, IsRequired = 1, SortOrder = 2
                WHERE CommandKey = N'heartbeat' AND ParamKey = N'ignitionOffSeconds';
            """, cancellationToken: cancellationToken));

        // GT06 / Jimi / Concox / Coban / Eelink / Gmeet: TIMER,<ACC ON sec>,<ACC OFF sec># over Traccar custom/SMS.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE t
            SET Transport = N'Auto',
                PayloadTemplate = N'TIMER,{{ignitionOnSeconds}},{{ignitionOffSeconds}}#',
                TraccarType = N'custom',
                IsActive = 1,
                UpdatedAt = SYSUTCDATETIME()
            FROM GpsCommandTemplates t
            INNER JOIN TrackerModels m ON m.Id = t.TrackerModelId
            WHERE t.CommandKey = N'heartbeat'
              AND t.TemplateVersion = 1
              AND m.CatalogKey IN (
                  N'jimi_ev26r', N'jimi_vg03', N'jimi_gt06', N'jimi_vl802', N'jimi_vl103m',
                  N'concox_gt06n', N'concox_at6', N'concox_jm01',
                  N'coban_tk103', N'eelink_gpt06', N'gmeet_generic'
              );

            INSERT INTO GpsCommandTemplates
                (TrackerModelId, CommandKey, Transport, PayloadTemplate, TraccarType, TemplateVersion, IsActive)
            SELECT m.Id, N'heartbeat', N'Auto', N'TIMER,{{ignitionOnSeconds}},{{ignitionOffSeconds}}#', N'custom', 1, 1
            FROM TrackerModels m
            WHERE m.CatalogKey IN (
                  N'jimi_ev26r', N'jimi_vg03', N'jimi_gt06', N'jimi_vl802', N'jimi_vl103m',
                  N'concox_gt06n', N'concox_at6', N'concox_jm01',
                  N'coban_tk103', N'eelink_gpt06', N'gmeet_generic'
              )
              AND NOT EXISTS (
                  SELECT 1 FROM GpsCommandTemplates x
                  WHERE x.TrackerModelId = m.Id AND x.CommandKey = N'heartbeat' AND x.TemplateVersion = 1
              );
            """, cancellationToken: cancellationToken));

        // Teltonika FMB/FMC/FMM: On-Moving/Ignition ON + On-Stop/Ignition OFF + Deep Sleep (102:2).
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE t
            SET Transport = N'Auto',
                PayloadTemplate = N'setparam 10000:{{ignitionOnSeconds}};10004:{{ignitionOnSeconds}};10050:{{ignitionOffSeconds}};10054:{{ignitionOffSeconds}};102:2',
                TraccarType = N'custom',
                IsActive = 1,
                UpdatedAt = SYSUTCDATETIME()
            FROM GpsCommandTemplates t
            INNER JOIN TrackerModels m ON m.Id = t.TrackerModelId
            WHERE t.CommandKey = N'heartbeat'
              AND t.TemplateVersion = 1
              AND m.CatalogKey LIKE N'teltonika_%';

            INSERT INTO GpsCommandTemplates
                (TrackerModelId, CommandKey, Transport, PayloadTemplate, TraccarType, TemplateVersion, IsActive)
            SELECT m.Id, N'heartbeat', N'Auto',
                   N'setparam 10000:{{ignitionOnSeconds}};10004:{{ignitionOnSeconds}};10050:{{ignitionOffSeconds}};10054:{{ignitionOffSeconds}};102:2',
                   N'custom', 1, 1
            FROM TrackerModels m
            WHERE m.CatalogKey LIKE N'teltonika_%'
              AND NOT EXISTS (
                  SELECT 1 FROM GpsCommandTemplates x
                  WHERE x.TrackerModelId = m.Id AND x.CommandKey = N'heartbeat' AND x.TemplateVersion = 1
              );
            """, cancellationToken: cancellationToken));

        // Sinotrack H02: upload interval command.
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO GpsCommandTemplates
                (TrackerModelId, CommandKey, Transport, PayloadTemplate, TraccarType, TemplateVersion, IsActive)
            SELECT m.Id, N'heartbeat', N'Auto', N'8050000 {{ignitionOnSeconds}}', N'custom', 1, 1
            FROM TrackerModels m
            WHERE m.CatalogKey = N'sinotrack_st901'
              AND NOT EXISTS (
                  SELECT 1 FROM GpsCommandTemplates x
                  WHERE x.TrackerModelId = m.Id AND x.CommandKey = N'heartbeat' AND x.TemplateVersion = 1
              );
            """, cancellationToken: cancellationToken));

        logger.LogInformation(
            "TrackerBatteryReportIntervalMigration applied (default Ignition ON: 10s, Ignition OFF: 1800s / 30 min).");
    }
}
