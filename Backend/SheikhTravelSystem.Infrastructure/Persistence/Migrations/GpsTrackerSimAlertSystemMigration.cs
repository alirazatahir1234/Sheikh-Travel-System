using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Persistence.Migrations;

/// <summary>
/// SheikhGo Hybrid GPS Tracker → Customer SIM SMS &amp; Auto-Call Alert System:
/// Creates isolated [GpsAlerts] schema with all 7 operational tables:
///   1. GpsAlerts.DeviceAlertCapabilities
///   2. GpsAlerts.CustomerAlertContacts
///   3. GpsAlerts.NotificationRules
///   4. GpsAlerts.NotificationTemplates
///   5. GpsAlerts.DeviceEventLogs
///   6. GpsAlerts.NotificationQueue
///   7. GpsAlerts.NotificationLogs
/// Seeds multi-tracker capabilities (Jimi JM-VG03, VL103M, VL802, GT06, Concox, Teltonika, Queclink, Sinotrack)
/// and English/Urdu SMS &amp; Voice templates for the full 14-event catalogue.
/// </summary>
public static class GpsTrackerSimAlertSystemMigration
{
    public static async Task ApplyAsync(
        IDbConnectionFactory dbFactory,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();

        await connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'GpsAlerts')
                EXEC(N'CREATE SCHEMA [GpsAlerts]');
            """, cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            IF OBJECT_ID(N'GpsAlerts.DeviceAlertCapabilities', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.DeviceAlertCapabilities (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_DeviceAlertCapabilities PRIMARY KEY,
                    TenantId INT NULL,
                    GpsDeviceId INT NULL,
                    CatalogKey NVARCHAR(50) NOT NULL,
                    BrandName NVARCHAR(100) NOT NULL,
                    ModelName NVARCHAR(100) NOT NULL,
                    CommandProtocolFamily NVARCHAR(40) NOT NULL CONSTRAINT DF_GpsAlerts_Cap_Protocol DEFAULT (N'JimiGt06'),
                    SupportsDirectTrackerSms BIT NOT NULL CONSTRAINT DF_GpsAlerts_Cap_Sms DEFAULT (0),
                    SupportsDirectTrackerVoiceCall BIT NOT NULL CONSTRAINT DF_GpsAlerts_Cap_Voice DEFAULT (0),
                    SupportsPerEventSmsToggle BIT NOT NULL CONSTRAINT DF_GpsAlerts_Cap_PerEvent DEFAULT (0),
                    SupportsDeviceSideGeofence BIT NOT NULL CONSTRAINT DF_GpsAlerts_Cap_DevGeo DEFAULT (0),
                    MaxAuthorizedNumbers INT NOT NULL CONSTRAINT DF_GpsAlerts_Cap_MaxNums DEFAULT (3),
                    FirmwareVerificationStatus NVARCHAR(40) NOT NULL CONSTRAINT DF_GpsAlerts_Cap_Verify DEFAULT (N'PendingConfirmation'),
                    SupportedEventsJson NVARCHAR(1000) NOT NULL,
                    Notes NVARCHAR(1000) NULL,
                    UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_Cap_UpdatedAt DEFAULT (SYSUTCDATETIME()),
                    UpdatedBy INT NULL,
                    CONSTRAINT CK_GpsAlerts_Cap_Verify CHECK (FirmwareVerificationStatus IN (N'Verified', N'PendingConfirmation', N'ServerFallbackOnly'))
                );
                CREATE INDEX IX_GpsAlerts_Cap_Catalog ON GpsAlerts.DeviceAlertCapabilities (CatalogKey, TenantId, GpsDeviceId);
            END

            IF OBJECT_ID(N'GpsAlerts.CustomerAlertContacts', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.CustomerAlertContacts (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_CustomerAlertContacts PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NULL,
                    GpsDeviceId INT NULL,
                    ContactName NVARCHAR(150) NOT NULL,
                    PhoneNumber NVARCHAR(40) NOT NULL,
                    MobileOperator NVARCHAR(40) NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_Op DEFAULT (N'Jazz'),
                    SlotIndex INT NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_Slot DEFAULT (1),
                    PreferredLanguage NVARCHAR(10) NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_Lang DEFAULT (N'en'),
                    ReceiveDirectTrackerSms BIT NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_TrkSms DEFAULT (1),
                    ReceiveServerSmsFallback BIT NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_SrvSms DEFAULT (1),
                    ReceiveAutoVoiceCall BIT NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_Call DEFAULT (1),
                    ReceivePush BIT NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_Push DEFAULT (1),
                    SubscribedEventsJson NVARCHAR(1000) NULL,
                    IsActive BIT NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_Active DEFAULT (1),
                    IsSyncedToTracker BIT NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_Synced DEFAULT (0),
                    LastSyncedAt DATETIME2 NULL,
                    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_Contacts_CreatedAt DEFAULT (SYSUTCDATETIME()),
                    UpdatedAt DATETIME2 NULL,
                    CONSTRAINT FK_GpsAlerts_Contacts_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT CK_GpsAlerts_Contacts_Slot CHECK (SlotIndex BETWEEN 1 AND 5)
                );
                CREATE INDEX IX_GpsAlerts_Contacts_Tenant_Vehicle
                    ON GpsAlerts.CustomerAlertContacts (TenantId, VehicleId, IsActive);
            END

            IF OBJECT_ID(N'GpsAlerts.NotificationRules', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.NotificationRules (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_NotificationRules PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NULL,
                    EventType NVARCHAR(50) NOT NULL,
                    Priority NVARCHAR(20) NOT NULL CONSTRAINT DF_GpsAlerts_Rules_Priority DEFAULT (N'High'),
                    IsEnabled BIT NOT NULL CONSTRAINT DF_GpsAlerts_Rules_Enabled DEFAULT (1),
                    TrackerSimSmsEnabled BIT NOT NULL CONSTRAINT DF_GpsAlerts_Rules_TrkSms DEFAULT (1),
                    ServerSmsFallbackEnabled BIT NOT NULL CONSTRAINT DF_GpsAlerts_Rules_SrvSms DEFAULT (1),
                    AutoCallMode NVARCHAR(40) NOT NULL CONSTRAINT DF_GpsAlerts_Rules_CallMode DEFAULT (N'Off'),
                    PushEnabled BIT NOT NULL CONSTRAINT DF_GpsAlerts_Rules_Push DEFAULT (1),
                    GeofenceEvaluationMode NVARCHAR(30) NOT NULL CONSTRAINT DF_GpsAlerts_Rules_GeoMode DEFAULT (N'ServerSide'),
                    CooldownSeconds INT NOT NULL CONSTRAINT DF_GpsAlerts_Rules_Cooldown DEFAULT (180),
                    SpeedThresholdKmh INT NULL,
                    Language NVARCHAR(10) NOT NULL CONSTRAINT DF_GpsAlerts_Rules_Lang DEFAULT (N'en'),
                    UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_Rules_UpdatedAt DEFAULT (SYSUTCDATETIME()),
                    UpdatedBy INT NULL,
                    CONSTRAINT FK_GpsAlerts_Rules_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT CK_GpsAlerts_Rules_Priority CHECK (Priority IN (N'Normal', N'Medium', N'High', N'Critical')),
                    CONSTRAINT CK_GpsAlerts_Rules_CallMode CHECK (AutoCallMode IN (N'Off', N'TrackerSim', N'ServerVoice', N'TrackerThenServerFallback')),
                    CONSTRAINT CK_GpsAlerts_Rules_GeoMode CHECK (GeofenceEvaluationMode IN (N'ServerSide', N'DeviceSide', N'HybridBoth'))
                );
                CREATE UNIQUE INDEX UQ_GpsAlerts_Rules_Scope
                    ON GpsAlerts.NotificationRules (TenantId, VehicleId, EventType);
            END

            IF OBJECT_ID(N'GpsAlerts.NotificationTemplates', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.NotificationTemplates (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_NotificationTemplates PRIMARY KEY,
                    TenantId INT NULL,
                    EventType NVARCHAR(50) NOT NULL,
                    Language NVARCHAR(10) NOT NULL CONSTRAINT DF_GpsAlerts_Tpl_Lang DEFAULT (N'en'),
                    Channel NVARCHAR(20) NOT NULL CONSTRAINT DF_GpsAlerts_Tpl_Channel DEFAULT (N'SMS'),
                    TitleTemplate NVARCHAR(200) NOT NULL,
                    BodyTemplate NVARCHAR(1500) NOT NULL,
                    IsActive BIT NOT NULL CONSTRAINT DF_GpsAlerts_Tpl_Active DEFAULT (1),
                    UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_Tpl_UpdatedAt DEFAULT (SYSUTCDATETIME())
                );
                CREATE INDEX IX_GpsAlerts_Tpl_Lookup
                    ON GpsAlerts.NotificationTemplates (TenantId, EventType, Language, Channel) WHERE IsActive = 1;
            END

            IF OBJECT_ID(N'GpsAlerts.DeviceEventLogs', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.DeviceEventLogs (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_DeviceEventLogs PRIMARY KEY,
                    TenantId INT NOT NULL,
                    VehicleId INT NOT NULL,
                    GpsDeviceId INT NULL,
                    AlertEventId INT NULL,
                    SourceType NVARCHAR(40) NOT NULL CONSTRAINT DF_GpsAlerts_Ev_Source DEFAULT (N'TraccarSync'),
                    RawEventType NVARCHAR(80) NOT NULL,
                    CanonicalEventType NVARCHAR(50) NOT NULL,
                    Priority NVARCHAR(20) NOT NULL,
                    Latitude FLOAT NOT NULL CONSTRAINT DF_GpsAlerts_Ev_Lat DEFAULT (0),
                    Longitude FLOAT NOT NULL CONSTRAINT DF_GpsAlerts_Ev_Lng DEFAULT (0),
                    SpeedKmh DECIMAL(10,2) NOT NULL CONSTRAINT DF_GpsAlerts_Ev_Speed DEFAULT (0),
                    LocationText NVARCHAR(300) NULL,
                    DeviceSimStatus NVARCHAR(30) NOT NULL CONSTRAINT DF_GpsAlerts_Ev_SimStatus DEFAULT (N'Unknown'),
                    TrackerSimNumber NVARCHAR(40) NULL,
                    DeduplicationKey NVARCHAR(160) NULL,
                    IsDuplicate BIT NOT NULL CONSTRAINT DF_GpsAlerts_Ev_Dup DEFAULT (0),
                    RawAttributesJson NVARCHAR(2000) NULL,
                    EventTimestampUtc DATETIME2 NOT NULL,
                    ReceivedAtUtc DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_Ev_Recv DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT FK_GpsAlerts_Ev_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
                CREATE INDEX IX_GpsAlerts_Ev_Tenant_Time
                    ON GpsAlerts.DeviceEventLogs (TenantId, EventTimestampUtc DESC);
                CREATE INDEX IX_GpsAlerts_Ev_Dedup
                    ON GpsAlerts.DeviceEventLogs (TenantId, VehicleId, CanonicalEventType, EventTimestampUtc DESC);
            END

            IF OBJECT_ID(N'GpsAlerts.NotificationQueue', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.NotificationQueue (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_NotificationQueue PRIMARY KEY,
                    TenantId INT NOT NULL,
                    DeviceEventLogId BIGINT NULL,
                    VehicleId INT NULL,
                    GpsDeviceId INT NULL,
                    ContactId INT NULL,
                    RecipientName NVARCHAR(150) NULL,
                    RecipientPhone NVARCHAR(40) NOT NULL,
                    EventType NVARCHAR(50) NOT NULL,
                    DeliveryChannel NVARCHAR(30) NOT NULL,
                    Priority NVARCHAR(20) NOT NULL,
                    RenderedTitle NVARCHAR(200) NOT NULL,
                    RenderedMessage NVARCHAR(1500) NOT NULL,
                    TrackerCommandPayload NVARCHAR(300) NULL,
                    Status NVARCHAR(30) NOT NULL CONSTRAINT DF_GpsAlerts_Queue_Status DEFAULT (N'Pending'),
                    AttemptCount INT NOT NULL CONSTRAINT DF_GpsAlerts_Queue_Attempts DEFAULT (0),
                    MaxAttempts INT NOT NULL CONSTRAINT DF_GpsAlerts_Queue_Max DEFAULT (3),
                    NextAttemptAtUtc DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_Queue_Next DEFAULT (SYSUTCDATETIME()),
                    LastError NVARCHAR(500) NULL,
                    IsTest BIT NOT NULL CONSTRAINT DF_GpsAlerts_Queue_Test DEFAULT (0),
                    CreatedAtUtc DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_Queue_Created DEFAULT (SYSUTCDATETIME()),
                    ProcessedAtUtc DATETIME2 NULL,
                    CONSTRAINT FK_GpsAlerts_Queue_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id),
                    CONSTRAINT CK_GpsAlerts_Queue_Channel CHECK (DeliveryChannel IN (N'TrackerSimSms', N'ServerSms', N'TrackerSimCall', N'ServerVoiceCall', N'Push'))
                );
                CREATE INDEX IX_GpsAlerts_Queue_Poll
                    ON GpsAlerts.NotificationQueue (Status, NextAttemptAtUtc)
                    WHERE Status IN (N'Pending', N'RetryScheduled');
                CREATE INDEX IX_GpsAlerts_Queue_Tenant
                    ON GpsAlerts.NotificationQueue (TenantId, CreatedAtUtc DESC);
            END

            IF OBJECT_ID(N'GpsAlerts.NotificationLogs', N'U') IS NULL
            BEGIN
                CREATE TABLE GpsAlerts.NotificationLogs (
                    Id BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GpsAlerts_NotificationLogs PRIMARY KEY,
                    TenantId INT NOT NULL,
                    QueueId BIGINT NULL,
                    DeviceEventLogId BIGINT NULL,
                    VehicleId INT NULL,
                    GpsDeviceId INT NULL,
                    ContactId INT NULL,
                    RecipientName NVARCHAR(150) NULL,
                    RecipientPhone NVARCHAR(40) NOT NULL,
                    EventType NVARCHAR(50) NOT NULL,
                    DeliveryChannel NVARCHAR(30) NOT NULL,
                    SenderSource NVARCHAR(30) NOT NULL CONSTRAINT DF_GpsAlerts_Logs_Source DEFAULT (N'SheikhGoServer'),
                    TrackerSimNumber NVARCHAR(40) NULL,
                    Status NVARCHAR(30) NOT NULL,
                    AttemptNumber INT NOT NULL CONSTRAINT DF_GpsAlerts_Logs_Attempt DEFAULT (1),
                    ProviderName NVARCHAR(80) NULL,
                    ProviderReference NVARCHAR(150) NULL,
                    ProviderResponse NVARCHAR(1000) NULL,
                    FailureReason NVARCHAR(500) NULL,
                    RenderedMessage NVARCHAR(1500) NULL,
                    IsTest BIT NOT NULL CONSTRAINT DF_GpsAlerts_Logs_Test DEFAULT (0),
                    SentAtUtc DATETIME2 NOT NULL CONSTRAINT DF_GpsAlerts_Logs_SentAt DEFAULT (SYSUTCDATETIME()),
                    ConfirmedAtUtc DATETIME2 NULL,
                    CONSTRAINT FK_GpsAlerts_Logs_Tenants FOREIGN KEY (TenantId) REFERENCES dbo.Tenants(Id)
                );
                CREATE INDEX IX_GpsAlerts_Logs_Tenant_Time
                    ON GpsAlerts.NotificationLogs (TenantId, SentAtUtc DESC);
                CREATE INDEX IX_GpsAlerts_Logs_Status
                    ON GpsAlerts.NotificationLogs (TenantId, DeliveryChannel, Status, SentAtUtc DESC);
            END
            """, cancellationToken: cancellationToken));

        await SeedCapabilitiesAsync(connection, cancellationToken);
        await SeedTemplatesAsync(connection, cancellationToken);
        await SeedMenuAndSettingsCategoryAsync(connection, cancellationToken);

        logger.LogInformation("GpsTrackerSimAlertSystemMigration applied successfully.");
    }

    private static async Task SeedCapabilitiesAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        const string allEvents = """["ignition_on","ignition_off","geofence_enter","geofence_exit","collision","harsh_cornering","harsh_braking","harsh_acceleration","speed_exceeded","power_cut","device_tamper","low_battery","vehicle_movement","sos"]""";
        const string basicGt06Events = """["ignition_on","ignition_off","geofence_enter","geofence_exit","collision","speed_exceeded","power_cut","device_tamper","low_battery","vehicle_movement","sos"]""";

        var models = new (string CatalogKey, string Brand, string Model, string Protocol, bool Sms, bool Voice, bool PerEvent, bool DevGeo, int MaxNums, string VerifyStatus, string EventsJson, string Notes)[]
        {
            ("jimi_vg03", "Jimi IoT", "JM-VG03", "JimiGt06", true, false, true, true, 3, "PendingConfirmation", allEvents,
                "Official spec includes ACC, collision, harsh cornering/braking/acceleration, power cut & tamper. Direct SIM SMS commands (SOS, ACCALM, SENALM, POWERALM, SPEED) prepared; outgoing GSM voice call is disabled by default pending Jimi IoT firmware confirmation."),
            ("jimi_vl103m", "Jimi IoT", "VL103M", "JimiGt06", true, false, true, true, 3, "PendingConfirmation", allEvents,
                "4G LTE fleet tracker with ACC, harsh driving, power cut & SOS number slots. Confirm direct voice auto-dial on installed firmware revision."),
            ("jimi_vl802", "Jimi IoT", "VL802", "JimiGt06", true, true, true, true, 3, "Verified", allEvents,
                "Supports SOS slots (1-3), direct tracker SIM SMS alarms (mode 1) and two-way/auto-dial GSM calling (mode 2)."),
            ("jimi_gt06", "Jimi IoT", "GT06", "JimiGt06", true, true, true, true, 3, "Verified", basicGt06Events,
                "Classic GT06 protocol supports SOS,A,n1,n2,n3# direct SIM SMS (mode 1) and SOS/power-cut auto-dial (mode 2)."),
            ("concox_gt06n", "Concox", "GT06N", "JimiGt06", true, true, true, true, 3, "Verified", basicGt06Events,
                "Supports 3 authorized SOS numbers, direct SIM SMS alerts, microphone/voice monitoring, and alarm auto-calling."),
            ("concox_at6", "Concox", "AT6", "JimiGt06", true, false, true, false, 3, "PendingConfirmation", basicGt06Events,
                "Asset tracker with tamper/power/low-battery SIM SMS support; no voice call hardware."),
            ("teltonika_fmb920", "Teltonika", "FMB920", "Teltonika", true, true, true, true, 5, "Verified", allEvents,
                "Supports FMB SMS event phonebook (up to 5 numbers), per-IO/crash/green-driving SMS text, and handsfree/auto-call action."),
            ("teltonika_fmc130", "Teltonika", "FMC130", "Teltonika", true, true, true, true, 5, "Verified", allEvents,
                "4G LTE advanced tracker with full per-event SIM SMS and outgoing call trigger support via setparam."),
            ("queclink_gv300", "Queclink", "GV300", "Queclink", true, true, true, true, 3, "Verified", allEvents,
                "Supports @Track AT+GTSOS / AT+GTSRI direct SIM SMS and voice call actions."),
            ("coban_tk103", "Coban", "TK103", "JimiGt06", true, true, true, true, 3, "Verified", basicGt06Events,
                "Supports admin123456 phone authorization, direct SIM SMS alerts, and alarm auto-dial."),
            ("sinotrack_st901", "Sinotrack", "ST-901", "SinotrackH02", true, false, false, false, 3, "PendingConfirmation", basicGt06Events,
                "H02 protocol unit; basic VIP number SMS supported via direct SMS commands, server fallback recommended.")
        };

        foreach (var m in models)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (
                    SELECT 1 FROM GpsAlerts.DeviceAlertCapabilities
                    WHERE TenantId IS NULL AND GpsDeviceId IS NULL AND CatalogKey = @CatalogKey
                )
                INSERT INTO GpsAlerts.DeviceAlertCapabilities (
                    TenantId, GpsDeviceId, CatalogKey, BrandName, ModelName, CommandProtocolFamily,
                    SupportsDirectTrackerSms, SupportsDirectTrackerVoiceCall, SupportsPerEventSmsToggle,
                    SupportsDeviceSideGeofence, MaxAuthorizedNumbers, FirmwareVerificationStatus,
                    SupportedEventsJson, Notes)
                VALUES (
                    NULL, NULL, @CatalogKey, @Brand, @Model, @Protocol,
                    @Sms, @Voice, @PerEvent,
                    @DevGeo, @MaxNums, @VerifyStatus,
                    @EventsJson, @Notes);
                """,
                new
                {
                    m.CatalogKey,
                    m.Brand,
                    m.Model,
                    m.Protocol,
                    m.Sms,
                    m.Voice,
                    m.PerEvent,
                    m.DevGeo,
                    m.MaxNums,
                    m.VerifyStatus,
                    m.EventsJson,
                    m.Notes
                }, cancellationToken: ct));
        }
    }

    private static async Task SeedTemplatesAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        var events = new (string EventType, string EnTitle, string EnLine, string UrTitle, string UrLine)[]
        {
            ("ignition_on", "Ignition ON — Vehicle Started", "Your vehicle engine/ACC has been turned ON.",
                "گاڑی اسٹارٹ ہو گئی (Ignition ON)", "آپ کی گاڑی کا انجن / اگنیشن آن کر دیا گیا ہے۔"),
            ("ignition_off", "Ignition OFF — Vehicle Stopped", "Your vehicle engine/ACC has been turned OFF.",
                "گاڑی بند ہو گئی (Ignition OFF)", "آپ کی گاڑی کا انجن / اگنیشن آف کر دیا گیا ہے۔"),
            ("geofence_enter", "Geofence Enter Alert", "Your vehicle entered zone {{geofenceName}}.",
                "جیو فینس میں داخلہ", "آپ کی گاڑی مقررہ زون {{geofenceName}} میں داخل ہوئی ہے۔"),
            ("geofence_exit", "Geofence Exit Alert!", "Your vehicle left permitted zone {{geofenceName}}.",
                "جیو فینس سے باہر نکلنے کا الرٹ!", "آپ کی گاڑی مقررہ علاقے {{geofenceName}} سے باہر نکل گئی ہے۔"),
            ("collision", "Collision Detected!", "Your vehicle may have experienced a collision or severe impact.",
                "حادثے کا الرٹ (Collision Detected)!", "آپ کی گاڑی کو شدید جھٹکا یا حادثہ پیش آیا ہے۔ فوری چیک کریں۔"),
            ("harsh_cornering", "Harsh Cornering Detected", "Unusual sharp turn detected on your vehicle.",
                "تیز موڑ (Sharp Turn) الرٹ", "گاڑی نے غیر معمولی تیز موڑ کاٹا ہے۔"),
            ("harsh_braking", "Harsh Braking Detected", "Sudden hard braking detected on your vehicle.",
                "اچانک بریک (Harsh Braking) الرٹ", "گاڑی میں اچانک تیز بریک لگائی گئی ہے۔"),
            ("harsh_acceleration", "Harsh Acceleration Detected", "Sudden rapid acceleration detected on your vehicle.",
                "تیز رفتاری کا آغاز (Harsh Acceleration)", "گاڑی کی رفتار اچانک بہت تیز بڑھائی گئی ہے۔"),
            ("speed_exceeded", "Overspeed Alert!", "Your vehicle exceeded the configured speed limit.",
                "حدِ رفتار سے تجاوز (Overspeed)!", "آپ کی گاڑی مقررہ حدِ رفتار سے تیز چل رہی ہے۔"),
            ("power_cut", "External Power Disconnected!", "Main vehicle battery power to the GPS tracker was disconnected!",
                "بیٹری کنکشن منقطع (Power Cut)!", "گاڑی کی مین بیٹری سے ٹریکر کی بجلی منقطع کر دی گئی ہے!"),
            ("device_tamper", "Device Tamper Alert!", "Possible GPS tracker removal or tampering detected!",
                "ٹریکر چھیڑ چھاڑ الرٹ (Device Tamper)!", "جی پی ایس ٹریکر کے ساتھ چھیڑ چھاڑ یا اتارنے کی کوشش ہوئی ہے!"),
            ("low_battery", "Tracker Backup Battery Low", "GPS tracker internal backup battery is running low.",
                "ٹریکر بیٹری کم ہے (Low Battery)", "جی پی ایس ٹریکر کی انٹرنل بیٹری کم ہو رہی ہے۔"),
            ("vehicle_movement", "Unexpected Vehicle Movement!", "Your parked vehicle moved unexpectedly (possible towing/theft).",
                "غیر متوقع حرکت (Unexpected Movement)!", "پارک شدہ گاڑی میں غیر متوقع حرکت ریکارڈ ہوئی ہے!"),
            ("sos", "SOS Emergency Alert!", "Emergency SOS panic trigger activated in your vehicle!",
                "ہنگامی الرٹ (SOS Emergency)!", "گاڑی سے ہنگامی SOS بٹن دبایا گیا ہے!")
        };

        foreach (var ev in events)
        {
            var enSmsBody =
                $"SheikhGo Vehicle Alert [{{{{priority}}}}]\n{ev.EnTitle}\n{ev.EnLine}\n" +
                "- Vehicle: {{vehicleName}}\n- Registration: {{plateNumber}}\n- Time: {{time}}\n- Location: {{location}}\n- Speed: {{speed}} km/h\n" +
                "View Location: {{mapsUrl}}";

            var urSmsBody =
                $"SheikhGo گاڑی الرٹ [{{{{priority}}}}]\n{ev.UrTitle}\n{ev.UrLine}\n" +
                "- گاڑی: {{vehicleName}} ({{plateNumber}})\n- وقت: {{time}}\n- مقام: {{location}}\n- رفتار: {{speed}} km/h\n" +
                "لوکیشن دیکھیں: {{mapsUrl}}";

            var enVoiceBody =
                $"Attention from SheikhGo Fleet Security. {ev.EnTitle}. {ev.EnLine} Vehicle {{vehicleName}}, registration {{plateNumber}}, near {{location}}, speed {{speed}} kilometers per hour.";

            await UpsertDefaultTemplateAsync(connection, ev.EventType, "en", "SMS", ev.EnTitle, enSmsBody, ct);
            await UpsertDefaultTemplateAsync(connection, ev.EventType, "ur", "SMS", ev.UrTitle, urSmsBody, ct);
            await UpsertDefaultTemplateAsync(connection, ev.EventType, "en", "VoiceCall", ev.EnTitle, enVoiceBody, ct);
        }
    }

    private static Task UpsertDefaultTemplateAsync(
        System.Data.IDbConnection connection,
        string eventType,
        string language,
        string channel,
        string title,
        string body,
        CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("""
            IF NOT EXISTS (
                SELECT 1 FROM GpsAlerts.NotificationTemplates
                WHERE TenantId IS NULL AND EventType = @EventType AND Language = @Language AND Channel = @Channel
            )
            INSERT INTO GpsAlerts.NotificationTemplates (TenantId, EventType, Language, Channel, TitleTemplate, BodyTemplate, IsActive)
            VALUES (NULL, @EventType, @Language, @Channel, @Title, @Body, 1);
            """,
            new { EventType = eventType, Language = language, Channel = channel, Title = title, Body = body },
            cancellationToken: ct));

    private static async Task SeedMenuAndSettingsCategoryAsync(System.Data.IDbConnection connection, CancellationToken ct)
    {
        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformMenus'
            ) AND EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'PlatformModules'
            ) THEN 1 ELSE 0 END
            """, cancellationToken: ct)) == 1)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                IF NOT EXISTS (SELECT 1 FROM PlatformMenus WHERE Route = N'/settings/AlertManagement')
                INSERT INTO PlatformMenus (
                    ModuleId, ParentId, Name, Route, Icon, PermissionCode, SortOrder, IsActive,
                    DisplayName, Description, Category, Visible, FeatureKey, ModuleKey,
                    IsMobileSupported, UpdatedAt)
                SELECT mod.Id, NULL, N'Alert & SIM SMS', N'/settings/AlertManagement', N'sms', @Perm, 55, 1,
                       N'Alert & SIM SMS', N'Tracker SIM SMS, Auto-Call & Delivery Dashboard', N'Settings', 1, N'gps-tracking', N'GPS', 0, SYSUTCDATETIME()
                FROM PlatformModules mod
                WHERE mod.ModuleKey IN (N'settings', N'system-settings', N'gps-tracking')
                  AND mod.Id = (
                      SELECT TOP 1 Id FROM PlatformModules
                      WHERE ModuleKey IN (N'settings', N'system-settings', N'gps-tracking')
                      ORDER BY CASE WHEN ModuleKey IN (N'settings', N'system-settings') THEN 0 ELSE 1 END, Id
                  );
                """, new { Perm = GpsPermissions.AlertView }, cancellationToken: ct));
        }
    }
}
