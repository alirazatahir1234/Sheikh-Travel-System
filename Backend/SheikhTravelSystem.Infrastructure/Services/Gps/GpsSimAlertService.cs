using System.Data;
using System.Globalization;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms;
using SheikhTravelSystem.Application.Features.Notifications;
namespace SheikhTravelSystem.Infrastructure.Services.Gps;

public sealed class GpsSimAlertService(
    IDbConnectionFactory dbFactory,
    IGpsTransportRouter transportRouter,
    IEnumerable<INotificationChannelSender> channelSenders,
    IMemoryCache memoryCache,
    ILogger<GpsSimAlertService> logger,
    ISmsGatewayDispatcher? smsDispatcher = null,
    IAuditService? auditService = null) : IGpsSimAlertService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    // EV26R hardware limit: max 3 SOS numbers per tracker (operational commands manual §4.13).
    private const int MaxActiveContactsPerVehicle = 3;

    // Per-tenant test-SMS throttle to stop a dashboard button being used as a bulk SMS gun.
    private const int TestSmsMaxPerMinute = 5;

    /// <summary>
    /// Estimate the number of SMS parts a message will be billed as.
    /// GSM-7 (plain ASCII/Latin) packs 160 chars per part, UCS-2 (anything with non-ASCII, e.g. Urdu) packs 70.
    /// We can only estimate — the carrier decides the final split, and we never see the real part count.
    /// </summary>
    internal static int EstimateSmsParts(string? body)
    {
        if (string.IsNullOrEmpty(body)) return 0;
        var isUnicode = body.Any(c => c > 127);
        var perPart = isUnicode ? 70 : 160;
        return (int)Math.Ceiling(body.Length / (double)perPart);
    }

    public async Task<SimAlertDeliveryDashboardDto> GetDashboardAsync(
        int tenantId, DateTime? fromUtc, DateTime? toUtc, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var from = fromUtc ?? DateTime.UtcNow.AddDays(-30);
        var to = toUtc ?? DateTime.UtcNow.AddMinutes(5);

        const string kpiSql = """
            SELECT
                SUM(CASE WHEN DeliveryChannel IN (N'TrackerSimSms', N'ServerSms') THEN 1 ELSE 0 END) AS TotalSmsSent,
                SUM(CASE WHEN DeliveryChannel = N'TrackerSimSms' THEN 1 ELSE 0 END) AS TrackerSimSmsCount,
                SUM(CASE WHEN DeliveryChannel = N'ServerSms' THEN 1 ELSE 0 END) AS ServerSmsCount,
                SUM(CASE WHEN DeliveryChannel IN (N'TrackerSimSms', N'ServerSms')
                          AND Status IN (N'Sent', N'CommandSent', N'CommandAcked', N'Delivered',
                                         N'DeliveryUnknown', N'TrackerAutonomous', N'AlarmReceived')
                     THEN 1 ELSE 0 END) AS SmsDelivered,
                SUM(CASE WHEN DeliveryChannel IN (N'TrackerSimSms', N'ServerSms')
                          AND Status IN (N'Failed', N'Unconfigured') THEN 1 ELSE 0 END) AS SmsFailed,
                SUM(CASE WHEN DeliveryChannel IN (N'TrackerSimCall', N'ServerVoiceCall') THEN 1 ELSE 0 END) AS TotalCalls,
                SUM(CASE WHEN DeliveryChannel IN (N'TrackerSimCall', N'ServerVoiceCall')
                          AND Status IN (N'Answered', N'Sent', N'Delivered', N'TrackerAutonomous') THEN 1 ELSE 0 END) AS CallsAnswered,
                SUM(CASE WHEN DeliveryChannel IN (N'TrackerSimCall', N'ServerVoiceCall')
                          AND Status = N'Unanswered' THEN 1 ELSE 0 END) AS CallsUnanswered,
                SUM(CASE WHEN DeliveryChannel IN (N'TrackerSimCall', N'ServerVoiceCall')
                          AND Status IN (N'Failed', N'Unconfigured') THEN 1 ELSE 0 END) AS CallsFailed,
                SUM(CASE WHEN DeliveryChannel = N'TrackerCommand' AND Status = N'CommandSent' THEN 1 ELSE 0 END) AS TrackerCommandsSent,
                SUM(CASE WHEN DeliveryChannel = N'TrackerCommand' AND Status = N'Failed' THEN 1 ELSE 0 END) AS TrackerCommandsFailed
            FROM GpsAlerts.NotificationLogs
            WHERE TenantId = @TenantId AND SentAtUtc BETWEEN @From AND @To;

            SELECT COUNT(1)
            FROM GpsAlerts.NotificationQueue
            WHERE TenantId = @TenantId
              AND DeliveryChannel IN (N'TrackerSimSms', N'ServerSms')
              AND Status IN (N'Pending', N'Processing', N'RetryScheduled');
            """;

        using var multi = await conn.QueryMultipleAsync(new CommandDefinition(
            kpiSql, new { TenantId = tenantId, From = from, To = to }, cancellationToken: ct));

        var kpi = await multi.ReadFirstAsync<KpiAggRow>();
        var pendingSms = await multi.ReadFirstAsync<int>();

        var devices = await LoadDeviceSimStatusesAsync(conn, tenantId, ct);

        return new SimAlertDeliveryDashboardDto(
            TotalSmsSent: kpi.TotalSmsSent ?? 0,
            TrackerSimSmsCount: kpi.TrackerSimSmsCount ?? 0,
            ServerSmsCount: kpi.ServerSmsCount ?? 0,
            SmsDelivered: kpi.SmsDelivered ?? 0,
            SmsFailed: kpi.SmsFailed ?? 0,
            SmsPending: pendingSms,
            TotalCalls: kpi.TotalCalls ?? 0,
            CallsAnswered: kpi.CallsAnswered ?? 0,
            CallsUnanswered: kpi.CallsUnanswered ?? 0,
            CallsFailed: kpi.CallsFailed ?? 0,
            TotalFleetDevices: devices.Count,
            OnlineDeviceSims: devices.Count(d => d.IsOnline),
            OfflineDeviceSims: devices.Count(d => !d.IsOnline),
            SyncedSimDevices: devices.Count(d => d.SyncedContactsCount > 0),
            PendingFirmwareVerificationDevices: devices.Count(d =>
                string.Equals(d.FirmwareVerificationStatus, "PendingConfirmation", StringComparison.OrdinalIgnoreCase)),
            DeviceSimStatuses: devices,
            TrackerCommandsSent: kpi.TrackerCommandsSent ?? 0,
            TrackerCommandsFailed: kpi.TrackerCommandsFailed ?? 0);
    }

    public async Task<IReadOnlyList<DeviceAlertCapabilityDto>> GetCapabilitiesAsync(
        int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT Id, TenantId, GpsDeviceId, CatalogKey, BrandName, ModelName, CommandProtocolFamily,
                   SupportsDirectTrackerSms, SupportsDirectTrackerVoiceCall, SupportsPerEventSmsToggle,
                   SupportsDeviceSideGeofence, MaxAuthorizedNumbers, FirmwareVerificationStatus,
                   SupportedEventsJson, Notes, UpdatedAt
            FROM GpsAlerts.DeviceAlertCapabilities
            WHERE TenantId IS NULL OR TenantId = @TenantId
            ORDER BY CASE WHEN TenantId = @TenantId THEN 0 ELSE 1 END,
                     CASE WHEN GpsDeviceId IS NOT NULL THEN 0 ELSE 1 END,
                     BrandName, ModelName;
            """;

        var rows = (await conn.QueryAsync<CapabilityRow>(
            new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct))).ToList();

        // Deduplicate by (CatalogKey, GpsDeviceId) preferring tenant override over global seed
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<DeviceAlertCapabilityDto>();

        foreach (var r in rows)
        {
            var scopeKey = $"{r.CatalogKey}:{r.GpsDeviceId?.ToString() ?? "catalog"}";
            if (!seen.Add(scopeKey))
                continue;

            result.Add(MapCapability(r));
        }

        return result;
    }

    public async Task<DeviceAlertCapabilityDto> UpsertCapabilityAsync(
        int tenantId, int? userId, UpdateDeviceAlertCapabilityRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var catalogKey = request.CatalogKey.Trim().ToLowerInvariant();

        var baseRow = await conn.QueryFirstOrDefaultAsync<CapabilityRow>(new CommandDefinition("""
            SELECT TOP 1 Id, TenantId, GpsDeviceId, CatalogKey, BrandName, ModelName, CommandProtocolFamily,
                   SupportsDirectTrackerSms, SupportsDirectTrackerVoiceCall, SupportsPerEventSmsToggle,
                   SupportsDeviceSideGeofence, MaxAuthorizedNumbers, FirmwareVerificationStatus,
                   SupportedEventsJson, Notes, UpdatedAt
            FROM GpsAlerts.DeviceAlertCapabilities
            WHERE CatalogKey = @CatalogKey AND (TenantId = @TenantId OR TenantId IS NULL)
            ORDER BY CASE WHEN TenantId = @TenantId THEN 0 ELSE 1 END;
            """, new { CatalogKey = catalogKey, TenantId = tenantId }, cancellationToken: ct));

        var brand = baseRow?.BrandName ?? "Custom";
        var model = baseRow?.ModelName ?? catalogKey.ToUpperInvariant();
        var protocol = baseRow?.CommandProtocolFamily ?? "JimiGt06";
        var eventsJson = baseRow?.SupportedEventsJson
            ?? JsonSerializer.Serialize(SimAlertEventCatalog.All.Select(e => e.EventType), JsonOpts);

        var existingId = await conn.QueryFirstOrDefaultAsync<int?>(new CommandDefinition("""
            SELECT Id FROM GpsAlerts.DeviceAlertCapabilities
            WHERE TenantId = @TenantId
              AND CatalogKey = @CatalogKey
              AND ((@GpsDeviceId IS NULL AND GpsDeviceId IS NULL) OR GpsDeviceId = @GpsDeviceId);
            """, new { TenantId = tenantId, CatalogKey = catalogKey, request.GpsDeviceId }, cancellationToken: ct));

        int id;
        if (existingId.HasValue)
        {
            id = existingId.Value;
            await conn.ExecuteAsync(new CommandDefinition("""
                UPDATE GpsAlerts.DeviceAlertCapabilities
                SET SupportsDirectTrackerSms = @SupportsDirectTrackerSms,
                    SupportsDirectTrackerVoiceCall = @SupportsDirectTrackerVoiceCall,
                    SupportsPerEventSmsToggle = @SupportsPerEventSmsToggle,
                    SupportsDeviceSideGeofence = @SupportsDeviceSideGeofence,
                    MaxAuthorizedNumbers = @MaxAuthorizedNumbers,
                    FirmwareVerificationStatus = @FirmwareVerificationStatus,
                    Notes = @Notes,
                    UpdatedAt = SYSUTCDATETIME(),
                    UpdatedBy = @UserId
                WHERE Id = @Id AND TenantId = @TenantId;
                """,
                new
                {
                    Id = id,
                    TenantId = tenantId,
                    request.SupportsDirectTrackerSms,
                    request.SupportsDirectTrackerVoiceCall,
                    request.SupportsPerEventSmsToggle,
                    request.SupportsDeviceSideGeofence,
                    MaxAuthorizedNumbers = Math.Clamp(request.MaxAuthorizedNumbers, 1, 5),
                    request.FirmwareVerificationStatus,
                    request.Notes,
                    UserId = userId
                }, cancellationToken: ct));
        }
        else
        {
            id = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
                INSERT INTO GpsAlerts.DeviceAlertCapabilities (
                    TenantId, GpsDeviceId, CatalogKey, BrandName, ModelName, CommandProtocolFamily,
                    SupportsDirectTrackerSms, SupportsDirectTrackerVoiceCall, SupportsPerEventSmsToggle,
                    SupportsDeviceSideGeofence, MaxAuthorizedNumbers, FirmwareVerificationStatus,
                    SupportedEventsJson, Notes, UpdatedBy)
                OUTPUT INSERTED.Id
                VALUES (
                    @TenantId, @GpsDeviceId, @CatalogKey, @Brand, @Model, @Protocol,
                    @SupportsDirectTrackerSms, @SupportsDirectTrackerVoiceCall, @SupportsPerEventSmsToggle,
                    @SupportsDeviceSideGeofence, @MaxAuthorizedNumbers, @FirmwareVerificationStatus,
                    @EventsJson, @Notes, @UserId);
                """,
                new
                {
                    TenantId = tenantId,
                    request.GpsDeviceId,
                    CatalogKey = catalogKey,
                    Brand = brand,
                    Model = model,
                    Protocol = protocol,
                    request.SupportsDirectTrackerSms,
                    request.SupportsDirectTrackerVoiceCall,
                    request.SupportsPerEventSmsToggle,
                    request.SupportsDeviceSideGeofence,
                    MaxAuthorizedNumbers = Math.Clamp(request.MaxAuthorizedNumbers, 1, 5),
                    request.FirmwareVerificationStatus,
                    EventsJson = eventsJson,
                    request.Notes,
                    UserId = userId
                }, cancellationToken: ct));
        }

        var updated = await conn.QueryFirstAsync<CapabilityRow>(new CommandDefinition(
            "SELECT * FROM GpsAlerts.DeviceAlertCapabilities WHERE Id = @Id;", new { Id = id }, cancellationToken: ct));
        return MapCapability(updated);
    }

    public async Task<IReadOnlyList<CustomerAlertContactDto>> GetContactsAsync(
        int tenantId, int? vehicleId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT c.Id, c.VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber,
                   c.GpsDeviceId, c.ContactName, c.PhoneNumber, c.MobileOperator, c.SlotIndex,
                   c.PreferredLanguage, c.ReceiveDirectTrackerSms, c.ReceiveServerSmsFallback,
                   c.ReceiveAutoVoiceCall, c.ReceivePush, c.SubscribedEventsJson,
                   c.IsActive, c.IsSyncedToTracker, c.LastSyncedAt,
                   ISNULL(sy.SyncedCount, 0) AS SyncedTrackerCount,
                   ISNULL(tg.TargetCount, 0) AS TargetTrackerCount
            FROM GpsAlerts.CustomerAlertContacts c
            LEFT JOIN dbo.Vehicles v ON v.Id = c.VehicleId AND v.TenantId = c.TenantId AND v.IsDeleted = 0
            OUTER APPLY (
                SELECT COUNT(1) AS SyncedCount
                FROM GpsAlerts.ContactTrackerSync s
                INNER JOIN dbo.GpsDevices sd ON sd.Id = s.GpsDeviceId AND sd.TenantId = s.TenantId AND sd.IsDeleted = 0
                WHERE s.TenantId = c.TenantId AND s.ContactId = c.Id
            ) sy
            OUTER APPLY (
                SELECT COUNT(1) AS TargetCount
                FROM dbo.GpsDevices td
                WHERE td.TenantId = c.TenantId AND td.IsDeleted = 0
                  AND (c.VehicleId IS NULL OR td.VehicleId = c.VehicleId)
            ) tg
            WHERE c.TenantId = @TenantId
              AND (@VehicleId IS NULL OR c.VehicleId = @VehicleId OR c.VehicleId IS NULL)
            ORDER BY CASE WHEN c.VehicleId IS NULL THEN 1 ELSE 0 END, c.VehicleId, c.SlotIndex, c.Id;
            """;

        var rows = await conn.QueryAsync<ContactRow>(
            new CommandDefinition(sql, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct));

        return rows.Select(r => new CustomerAlertContactDto(
            r.Id,
            r.VehicleId,
            r.VehicleName,
            r.PlateNumber,
            r.GpsDeviceId,
            r.ContactName,
            r.PhoneNumber,
            r.MobileOperator,
            r.SlotIndex,
            r.PreferredLanguage,
            r.ReceiveDirectTrackerSms,
            r.ReceiveServerSmsFallback,
            r.ReceiveAutoVoiceCall,
            r.ReceivePush,
            ParseStringList(r.SubscribedEventsJson),
            r.IsActive,
            r.IsSyncedToTracker,
            r.LastSyncedAt,
            r.SyncedTrackerCount,
            r.TargetTrackerCount)).ToList();
    }

    public async Task<int> UpsertContactAsync(
        int tenantId, UpsertCustomerAlertContactRequest request, CancellationToken ct = default)
    {
        var normalizedPhone = SimAlertEventCatalog.NormalizeCustomerPhone(request.PhoneNumber);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
            throw new ConflictException("Please enter a valid mobile number (e.g. +923001234567 or 03001234567).");

        var carrier = SimAlertEventCatalog.DetectPakistaniOperator(normalizedPhone, request.MobileOperator);
        var lang = string.Equals(request.PreferredLanguage, "ur", StringComparison.OrdinalIgnoreCase) ? "ur" : "en";
        var slot = Math.Clamp(request.SlotIndex, 1, 5);
        var eventsJson = request.SubscribedEvents is { Count: > 0 }
            ? JsonSerializer.Serialize(request.SubscribedEvents, JsonOpts)
            : null;

        using var conn = dbFactory.CreateConnection();
        if (request.VehicleId.HasValue)
        {
            var vExists = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM dbo.Vehicles WHERE TenantId = @TenantId AND Id = @VehicleId AND IsDeleted = 0;",
                new { TenantId = tenantId, VehicleId = request.VehicleId.Value }, cancellationToken: ct));
            if (vExists == 0)
                throw new NotFoundException("Vehicle", request.VehicleId.Value);
        }

        if (request.IsActive)
            await EnsureSosSlotFreeAsync(conn, tenantId, request.Id > 0 ? request.Id : null, request.VehicleId, slot, ct);

        // GpsAlerts.OptOutNumbers may not exist yet on older environments; tolerate that.
        var isOptedOut = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            IF OBJECT_ID(N'GpsAlerts.OptOutNumbers', N'U') IS NULL
                SELECT 0;
            ELSE
                SELECT COUNT(1) FROM GpsAlerts.OptOutNumbers
                WHERE TenantId = @TenantId AND NormalizedPhone = @Phone;
            """,
            new { TenantId = tenantId, Phone = normalizedPhone }, cancellationToken: ct));
        if (isOptedOut > 0)
            throw new ConflictException(
                $"The number {normalizedPhone} is on the opt-out list and cannot receive alerts. " +
                "Remove it from the opt-out list first if the customer re-consents.");

        if (request.Id is > 0)
        {
            var updated = await conn.ExecuteAsync(new CommandDefinition("""
                UPDATE GpsAlerts.CustomerAlertContacts
                SET VehicleId = @VehicleId,
                    GpsDeviceId = @GpsDeviceId,
                    ContactName = @ContactName,
                    PhoneNumber = @PhoneNumber,
                    MobileOperator = @MobileOperator,
                    SlotIndex = @SlotIndex,
                    PreferredLanguage = @PreferredLanguage,
                    ReceiveDirectTrackerSms = @ReceiveDirectTrackerSms,
                    ReceiveServerSmsFallback = @ReceiveServerSmsFallback,
                    ReceiveAutoVoiceCall = @ReceiveAutoVoiceCall,
                    ReceivePush = @ReceivePush,
                    SubscribedEventsJson = @SubscribedEventsJson,
                    IsActive = @IsActive,
                    IsSyncedToTracker = 0,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE TenantId = @TenantId AND Id = @Id;
                """,
                new
                {
                    TenantId = tenantId,
                    Id = request.Id.Value,
                    request.VehicleId,
                    request.GpsDeviceId,
                    ContactName = request.ContactName.Trim(),
                    PhoneNumber = normalizedPhone,
                    MobileOperator = carrier,
                    SlotIndex = slot,
                    PreferredLanguage = lang,
                    request.ReceiveDirectTrackerSms,
                    request.ReceiveServerSmsFallback,
                    request.ReceiveAutoVoiceCall,
                    request.ReceivePush,
                    SubscribedEventsJson = eventsJson,
                    request.IsActive
                }, cancellationToken: ct));

            if (updated == 0)
                throw new NotFoundException("CustomerAlertContact", request.Id.Value);

            // Number, slot or scope may have changed: the trackers must be synced again.
            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM GpsAlerts.ContactTrackerSync WHERE TenantId = @TenantId AND ContactId = @Id;",
                new { TenantId = tenantId, Id = request.Id.Value }, cancellationToken: ct));
            return request.Id.Value;
        }

        return await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO GpsAlerts.CustomerAlertContacts (
                TenantId, VehicleId, GpsDeviceId, ContactName, PhoneNumber, MobileOperator,
                SlotIndex, PreferredLanguage, ReceiveDirectTrackerSms, ReceiveServerSmsFallback,
                ReceiveAutoVoiceCall, ReceivePush, SubscribedEventsJson, IsActive, IsSyncedToTracker)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @VehicleId, @GpsDeviceId, @ContactName, @PhoneNumber, @MobileOperator,
                @SlotIndex, @PreferredLanguage, @ReceiveDirectTrackerSms, @ReceiveServerSmsFallback,
                @ReceiveAutoVoiceCall, @ReceivePush, @SubscribedEventsJson, @IsActive, 0);
            """,
            new
            {
                TenantId = tenantId,
                request.VehicleId,
                request.GpsDeviceId,
                ContactName = request.ContactName.Trim(),
                PhoneNumber = normalizedPhone,
                MobileOperator = carrier,
                SlotIndex = slot,
                PreferredLanguage = lang,
                request.ReceiveDirectTrackerSms,
                request.ReceiveServerSmsFallback,
                request.ReceiveAutoVoiceCall,
                request.ReceivePush,
                SubscribedEventsJson = eventsJson,
                request.IsActive
            }, cancellationToken: ct));
    }

    public async Task<bool> DeleteContactAsync(int tenantId, int contactId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        await conn.ExecuteAsync(new CommandDefinition(
            "DELETE FROM GpsAlerts.ContactTrackerSync WHERE TenantId = @TenantId AND ContactId = @Id;",
            new { TenantId = tenantId, Id = contactId }, cancellationToken: ct));
        var rows = await conn.ExecuteAsync(new CommandDefinition(
            "DELETE FROM GpsAlerts.CustomerAlertContacts WHERE TenantId = @TenantId AND Id = @Id;",
            new { TenantId = tenantId, Id = contactId }, cancellationToken: ct));
        return rows > 0;
    }

    /// <summary>
    /// A tracker holds fleet-wide contacts plus its own vehicle's contacts, in at most 3 SOS slots.
    /// So a contact's slot must be free among those peers, and the peers plus it must fit in 3.
    /// For a fleet-wide contact the peers are every active contact of the company.
    /// </summary>
    private static async Task EnsureSosSlotFreeAsync(
        IDbConnection conn, int tenantId, int? contactId, int? vehicleId, int slot, CancellationToken ct)
    {
        var peers = (await conn.QueryAsync<SlotPeerRow>(new CommandDefinition("""
            SELECT c.Id, c.VehicleId, c.ContactName, c.PhoneNumber, c.SlotIndex, v.RegistrationNumber AS PlateNumber
            FROM GpsAlerts.CustomerAlertContacts c
            LEFT JOIN dbo.Vehicles v ON v.Id = c.VehicleId AND v.TenantId = c.TenantId
            WHERE c.TenantId = @TenantId AND c.IsActive = 1
              AND (@Id IS NULL OR c.Id <> @Id)
              AND (c.VehicleId IS NULL OR @VehicleId IS NULL OR c.VehicleId = @VehicleId);
            """, new { TenantId = tenantId, Id = contactId, VehicleId = vehicleId }, cancellationToken: ct))).ToList();

        var fleetWide = peers.Count(p => p.VehicleId is null);
        var busiestVehicle = vehicleId.HasValue
            ? peers.Count(p => p.VehicleId == vehicleId)
            : peers.Where(p => p.VehicleId is not null).GroupBy(p => p.VehicleId).Select(g => g.Count()).DefaultIfEmpty(0).Max();
        if (fleetWide + busiestVehicle + 1 > MaxActiveContactsPerVehicle)
            throw new ConflictException(
                $"A tracker holds at most {MaxActiveContactsPerVehicle} SOS numbers, and " +
                (vehicleId.HasValue ? "this vehicle's tracker" : "a tracker in this fleet") +
                $" already has {fleetWide + busiestVehicle} (fleet-wide contacts count on every tracker). " +
                "Turn off an existing contact before adding another.");

        var holder = peers.FirstOrDefault(p => p.SlotIndex == slot);
        if (holder is null)
            return;

        var used = peers.Select(p => p.SlotIndex).ToHashSet();
        var free = Enumerable.Range(1, MaxActiveContactsPerVehicle).Where(n => !used.Contains(n)).ToList();
        var where = holder.VehicleId is null ? "all fleet vehicles" : (holder.PlateNumber ?? $"vehicle #{holder.VehicleId}");
        throw new ConflictException(
            $"SOS slot {slot} is already used by {holder.ContactName} ({holder.PhoneNumber}, {where}). " +
            (free.Count > 0 ? $"Pick a free slot: {string.Join(", ", free)}." : "No slot is free."));
    }

    private sealed class SlotPeerRow
    {
        public int Id { get; init; }
        public int? VehicleId { get; init; }
        public string ContactName { get; init; } = string.Empty;
        public string PhoneNumber { get; init; } = string.Empty;
        public int SlotIndex { get; init; }
        public string? PlateNumber { get; init; }
    }

    public async Task<IReadOnlyList<SimNotificationRuleDto>> GetRulesAsync(
        int tenantId, int? vehicleId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var saved = (await conn.QueryAsync<RuleRow>(new CommandDefinition("""
            SELECT Id, VehicleId, EventType, Priority, IsEnabled, TrackerSimSmsEnabled,
                   ServerSmsFallbackEnabled, AutoCallMode, PushEnabled, GeofenceEvaluationMode,
                   CooldownSeconds, SpeedThresholdKmh, Language
            FROM GpsAlerts.NotificationRules
            WHERE TenantId = @TenantId
              AND (VehicleId IS NULL OR (@VehicleId IS NOT NULL AND VehicleId = @VehicleId));
            """, new { TenantId = tenantId, VehicleId = vehicleId }, cancellationToken: ct))).ToList();

        var tenantDefaults = saved.Where(r => r.VehicleId is null)
            .ToDictionary(r => r.EventType, StringComparer.OrdinalIgnoreCase);
        var vehicleOverrides = vehicleId.HasValue
            ? saved.Where(r => r.VehicleId == vehicleId.Value)
                .ToDictionary(r => r.EventType, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, RuleRow>(StringComparer.OrdinalIgnoreCase);

        var result = new List<SimNotificationRuleDto>(SimAlertEventCatalog.All.Count);
        foreach (var def in SimAlertEventCatalog.All)
        {
            var row = vehicleOverrides.GetValueOrDefault(def.EventType)
                      ?? tenantDefaults.GetValueOrDefault(def.EventType);

            result.Add(new SimNotificationRuleDto(
                Id: row?.Id ?? 0,
                VehicleId: row?.VehicleId ?? vehicleId,
                EventType: def.EventType,
                EventLabel: def.Label,
                EventSummary: def.DefaultSummary,
                Priority: row?.Priority ?? def.DefaultPriority,
                IsEnabled: row?.IsEnabled ?? true,
                TrackerSimSmsEnabled: row?.TrackerSimSmsEnabled ?? def.DefaultTrackerSimSms,
                ServerSmsFallbackEnabled: row?.ServerSmsFallbackEnabled ?? def.DefaultServerSmsFallback,
                AutoCallMode: row?.AutoCallMode ?? def.DefaultAutoCallMode,
                PushEnabled: row?.PushEnabled ?? true,
                GeofenceEvaluationMode: row?.GeofenceEvaluationMode ?? "ServerSide",
                CooldownSeconds: row?.CooldownSeconds ?? def.DefaultCooldownSeconds,
                SpeedThresholdKmh: row?.SpeedThresholdKmh ?? def.DefaultSpeedThresholdKmh,
                Language: row?.Language ?? "en",
                SupportsAutoCall: def.SupportsAutoCall));
        }

        return result;
    }

    public async Task SaveRulesAsync(
        int tenantId, int? userId, SaveSimNotificationRulesRequest request, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        if (request.VehicleId.HasValue)
        {
            var vExists = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM dbo.Vehicles WHERE TenantId = @TenantId AND Id = @VehicleId AND IsDeleted = 0;",
                new { TenantId = tenantId, VehicleId = request.VehicleId.Value }, tx, cancellationToken: ct));
            if (vExists == 0)
                throw new NotFoundException("Vehicle", request.VehicleId.Value);
        }

        foreach (var item in request.Rules)
        {
            var def = SimAlertEventCatalog.Find(item.EventType);
            if (def is null) continue;

            var priority = item.Priority is "Normal" or "Medium" or "High" or "Critical"
                ? item.Priority
                : def.DefaultPriority;
            var callMode = item.AutoCallMode is "Off" or "TrackerSim" or "ServerVoice" or "TrackerThenServerFallback"
                ? item.AutoCallMode
                : "Off";
            var geoMode = item.GeofenceEvaluationMode is "ServerSide" or "DeviceSide" or "HybridBoth"
                ? item.GeofenceEvaluationMode
                : "ServerSide";
            var lang = string.Equals(item.Language, "ur", StringComparison.OrdinalIgnoreCase) ? "ur" : "en";
            var cooldown = Math.Clamp(item.CooldownSeconds, 10, 86400);

            await conn.ExecuteAsync(new CommandDefinition("""
                MERGE GpsAlerts.NotificationRules WITH (HOLDLOCK) AS target
                USING (SELECT @TenantId AS TenantId, @VehicleId AS VehicleId, @EventType AS EventType) AS src
                ON target.TenantId = src.TenantId
                   AND ((target.VehicleId IS NULL AND src.VehicleId IS NULL) OR target.VehicleId = src.VehicleId)
                   AND target.EventType = src.EventType
                WHEN MATCHED THEN
                    UPDATE SET
                        Priority = @Priority,
                        IsEnabled = @IsEnabled,
                        TrackerSimSmsEnabled = @TrackerSimSmsEnabled,
                        ServerSmsFallbackEnabled = @ServerSmsFallbackEnabled,
                        AutoCallMode = @AutoCallMode,
                        PushEnabled = @PushEnabled,
                        GeofenceEvaluationMode = @GeofenceEvaluationMode,
                        CooldownSeconds = @CooldownSeconds,
                        SpeedThresholdKmh = @SpeedThresholdKmh,
                        Language = @Language,
                        UpdatedAt = SYSUTCDATETIME(),
                        UpdatedBy = @UserId
                WHEN NOT MATCHED THEN
                    INSERT (
                        TenantId, VehicleId, EventType, Priority, IsEnabled, TrackerSimSmsEnabled,
                        ServerSmsFallbackEnabled, AutoCallMode, PushEnabled, GeofenceEvaluationMode,
                        CooldownSeconds, SpeedThresholdKmh, Language, UpdatedBy)
                    VALUES (
                        @TenantId, @VehicleId, @EventType, @Priority, @IsEnabled, @TrackerSimSmsEnabled,
                        @ServerSmsFallbackEnabled, @AutoCallMode, @PushEnabled, @GeofenceEvaluationMode,
                        @CooldownSeconds, @SpeedThresholdKmh, @Language, @UserId);
                """,
                new
                {
                    TenantId = tenantId,
                    request.VehicleId,
                    def.EventType,
                    Priority = priority,
                    item.IsEnabled,
                    item.TrackerSimSmsEnabled,
                    item.ServerSmsFallbackEnabled,
                    AutoCallMode = callMode,
                    item.PushEnabled,
                    GeofenceEvaluationMode = geoMode,
                    CooldownSeconds = cooldown,
                    item.SpeedThresholdKmh,
                    Language = lang,
                    UserId = userId
                }, tx, cancellationToken: ct));
        }

        tx.Commit();
    }

    public async Task<IReadOnlyList<SimNotificationTemplateDto>> GetTemplatesAsync(
        int tenantId, string? language, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var rows = (await conn.QueryAsync<TemplateRow>(new CommandDefinition("""
            SELECT Id, TenantId, EventType, Language, Channel, TitleTemplate, BodyTemplate, UpdatedAt
            FROM GpsAlerts.NotificationTemplates
            WHERE IsActive = 1
              AND (TenantId IS NULL OR TenantId = @TenantId)
              AND (@Language IS NULL OR Language = @Language)
            ORDER BY CASE WHEN TenantId = @TenantId THEN 0 ELSE 1 END, EventType, Language, Channel;
            """,
            new
            {
                TenantId = tenantId,
                Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim().ToLowerInvariant()
            }, cancellationToken: ct))).ToList();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<SimNotificationTemplateDto>();
        foreach (var r in rows)
        {
            var key = $"{r.EventType}:{r.Language}:{r.Channel}";
            if (!seen.Add(key))
                continue;

            var label = SimAlertEventCatalog.Find(r.EventType)?.Label ?? r.EventType;
            list.Add(new SimNotificationTemplateDto(
                r.Id,
                r.TenantId,
                r.EventType,
                label,
                r.Language,
                r.Channel,
                r.TitleTemplate,
                r.BodyTemplate,
                r.TenantId == tenantId,
                r.UpdatedAt));
        }

        return list;
    }

    public async Task<int> UpsertTemplateAsync(
        int tenantId, UpsertSimNotificationTemplateRequest request, CancellationToken ct = default)
    {
        var def = SimAlertEventCatalog.Find(request.EventType)
            ?? throw new NotFoundException("SimAlertEventType", request.EventType);

        var lang = string.Equals(request.Language, "ur", StringComparison.OrdinalIgnoreCase) ? "ur" : "en";
        var channel = string.Equals(request.Channel, "VoiceCall", StringComparison.OrdinalIgnoreCase) ? "VoiceCall" : "SMS";

        using var conn = dbFactory.CreateConnection();
        return await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            MERGE GpsAlerts.NotificationTemplates WITH (HOLDLOCK) AS target
            USING (SELECT @TenantId AS TenantId, @EventType AS EventType, @Language AS Language, @Channel AS Channel) AS src
            ON target.TenantId = src.TenantId
               AND target.EventType = src.EventType
               AND target.Language = src.Language
               AND target.Channel = src.Channel
            WHEN MATCHED THEN
                UPDATE SET TitleTemplate = @Title, BodyTemplate = @Body, IsActive = 1, UpdatedAt = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT (TenantId, EventType, Language, Channel, TitleTemplate, BodyTemplate, IsActive)
                VALUES (@TenantId, @EventType, @Language, @Channel, @Title, @Body, 1)
            OUTPUT INSERTED.Id;
            """,
            new
            {
                TenantId = tenantId,
                def.EventType,
                Language = lang,
                Channel = channel,
                Title = request.TitleTemplate.Trim(),
                Body = request.BodyTemplate.Trim()
            }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<SimNotificationLogItemDto>> GetLogsAsync(
        int tenantId, int? vehicleId, string? channel, string? status, int limit = 100, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        const string sql = """
            SELECT TOP (@Limit)
                   l.Id, l.VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber,
                   l.RecipientName, l.RecipientPhone, l.EventType, l.DeliveryChannel, l.SenderSource,
                   l.TrackerSimNumber, l.Status, l.AttemptNumber, l.ProviderName, l.ProviderReference,
                   l.FailureReason, l.RenderedMessage, l.IsTest, l.SentAtUtc, l.ConfirmedAtUtc
            FROM GpsAlerts.NotificationLogs l
            LEFT JOIN dbo.Vehicles v ON v.Id = l.VehicleId AND v.TenantId = l.TenantId
            WHERE l.TenantId = @TenantId
              AND (@VehicleId IS NULL OR l.VehicleId = @VehicleId)
              AND (@Channel IS NULL OR l.DeliveryChannel = @Channel)
              AND (@Status IS NULL OR l.Status = @Status)
            ORDER BY l.SentAtUtc DESC, l.Id DESC;
            """;

        var rows = await conn.QueryAsync<SimNotificationLogItemDto>(new CommandDefinition(sql, new
        {
            TenantId = tenantId,
            VehicleId = vehicleId,
            Channel = string.IsNullOrWhiteSpace(channel) ? null : channel.Trim(),
            Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim(),
            Limit = Math.Clamp(limit, 1, 500)
        }, cancellationToken: ct));

        return rows.ToList();
    }

    public async Task<int> RetryFailedQueueItemsAsync(int tenantId, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        return await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsAlerts.NotificationQueue
            SET Status = N'Pending',
                AttemptCount = 0,
                NextAttemptAtUtc = SYSUTCDATETIME(),
                LastError = NULL
            WHERE TenantId = @TenantId AND Status IN (N'Failed', N'Unconfigured');
            """, new { TenantId = tenantId }, cancellationToken: ct));
    }

    public async Task<TrackerProvisioningResultDto> ProvisionDeviceSimRulesAsync(
        int tenantId, int? userId, int gpsDeviceId, bool sendViaGprs, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var device = await conn.QueryFirstOrDefaultAsync<DeviceTargetRow>(new CommandDefinition("""
            SELECT d.Id, d.VehicleId, d.Name, d.UniqueId, d.Model,
                   COALESCE(NULLIF(LTRIM(RTRIM(d.SimNumber)), N''), NULLIF(LTRIM(RTRIM(d.Phone)), N'')) AS SimNumber,
                   d.TraccarDeviceId,
                   COALESCE(d.TrackerModelKey, tm.CatalogKey, N'jimi_vg03') AS CatalogKey,
                   COALESCE(tb.Name, N'Jimi IoT') AS BrandName,
                   COALESCE(tm.Name, d.Model, N'JM-VG03') AS ModelName
            FROM dbo.GpsDevices d
            LEFT JOIN dbo.TrackerModels tm ON tm.Id = d.TrackerModelId
            LEFT JOIN dbo.TrackerBrands tb ON tb.Id = tm.TrackerBrandId
            WHERE d.TenantId = @TenantId AND d.Id = @GpsDeviceId AND d.IsDeleted = 0;
            """, new { TenantId = tenantId, GpsDeviceId = gpsDeviceId }, cancellationToken: ct));

        if (device is null)
            throw new NotFoundException("GpsDevice", gpsDeviceId);

        var warnings = new List<string>();
        var cap = await ResolveDeviceCapabilityAsync(conn, tenantId, device.Id, device.CatalogKey, ct);
        if (cap.Id == 0)
            warnings.Add(
                $"No capability profile exists for tracker model '{device.CatalogKey}', so no command can be built for it. " +
                "Add one under Tracker Firmware Capabilities, or set the tracker's model in Fleet → Devices.");
        else if (!cap.SupportsDirectTrackerSms && !cap.SupportsDirectTrackerVoiceCall)
            warnings.Add($"The {cap.ModelName} profile says the tracker can neither SMS nor call from its own SIM, so nothing is sent.");

        var rules = await GetRulesAsync(tenantId, device.VehicleId, ct);
        var contacts = (await GetContactsAsync(tenantId, device.VehicleId, ct))
            .Where(c => c.IsActive && (c.ReceiveDirectTrackerSms || c.ReceiveAutoVoiceCall))
            .ToList();

        var assignment = TrackerSimCommandCompiler.AssignSosSlots(
            contacts.Select(c => new SosSlotCandidate(c.Id, c.ContactName, c.PhoneNumber, c.SlotIndex, c.VehicleId.HasValue)),
            Math.Min(cap.MaxAuthorizedNumbers, MaxActiveContactsPerVehicle));
        foreach (var (moved, deviceSlot) in assignment.Moved)
            warnings.Add($"{moved.ContactName} asked for SOS slot {moved.SlotIndex}, which was taken: placed on slot {deviceSlot}.");
        foreach (var dropped in assignment.Dropped)
            warnings.Add($"{dropped.ContactName} ({dropped.PhoneNumber}) was not placed: all {assignment.Slots.Count} SOS slots are taken.");

        if (!cap.SupportsDirectTrackerVoiceCall && cap.SupportsDirectTrackerSms && contacts.Any(c => c.ReceiveAutoVoiceCall)
            && rules.Any(r => r.IsEnabled && r.AutoCallMode != "Off"))
            warnings.Add($"The {cap.ModelName} cannot place calls from its SIM: Auto-Call contacts get the SMS only.");

        var geofences = await LoadCircularGeofencesAsync(conn, tenantId, ct);

        var compiled = TrackerSimCommandCompiler.CompileProvisioningPlan(
            device.CatalogKey,
            cap.CommandProtocolFamily,
            cap.SupportsDirectTrackerSms,
            cap.SupportsDirectTrackerVoiceCall,
            cap.SupportsPerEventSmsToggle,
            cap.SupportsDeviceSideGeofence,
            cap.MaxAuthorizedNumbers,
            assignment.SlotPhones,
            rules,
            geofences);

        if (compiled.Count > 0 && assignment.Slots.All(s => s is null))
            warnings.Add("No active contact has Tracker SMS or Auto-Call on: only the alarm switches are sent, no SOS numbers.");

        var outcomes = new List<TrackerProvisionCommandOutcomeDto>(compiled.Count);
        var sentCount = 0;
        var numbersSent = false;
        var traccarConnected = device.TraccarDeviceId is > 0;
        var dispatchedAtUtc = DateTime.UtcNow;

        if (sendViaGprs && !traccarConnected && compiled.Count > 0)
            warnings.Add("This tracker is not linked to Traccar, so nothing can be sent over GPRS. Link it in Fleet → Devices, or SMS the payloads to the tracker SIM by hand.");

        foreach (var cmd in compiled)
        {
            var sent = false;
            var note = "Preview only (sendViaGprs = false)";

            if (sendViaGprs)
            {
                if (!traccarConnected)
                {
                    note = "Tracker not linked to Traccar yet — copy payload and send via direct SMS to tracker SIM.";
                }
                else
                {
                    var dispatch = await transportRouter.SendAsync(new GpsTransportSendRequest(
                        Transport: "Traccar",
                        TraccarDeviceId: device.TraccarDeviceId,
                        TraccarType: cmd.TraccarCommandType,
                        Payload: cmd.Payload,
                        Attributes: null,
                        SmsPhone: device.SimNumber), ct);

                    sent = dispatch.Success;
                    note = dispatch.Success
                        ? "Dispatched to tracker via Traccar GPRS"
                        : (dispatch.Error ?? "Traccar command send failed — use direct SMS fallback.");

                    if (sent)
                    {
                        sentCount++;
                        if (cmd.Purpose == "AuthorizeNumbers")
                            numbersSent = true;
                    }

                    await InsertLogAsync(conn, tenantId, null, null, device.VehicleId, device.Id, null,
                        device.Name, device.SimNumber ?? "", cmd.EventType, "TrackerCommand", "SheikhGoServer", device.SimNumber,
                        sent ? "CommandSent" : "Failed", 1, "TraccarGprsCommand", null, note,
                        sent ? null : note, cmd.Payload, isTest: false, ct);
                }
            }

            outcomes.Add(new TrackerProvisionCommandOutcomeDto(
                cmd.Purpose, cmd.EventType, cmd.Payload, cmd.Description, sent, note));
        }

        if (sendViaGprs && traccarConnected && compiled.Count > 0 && sentCount < compiled.Count)
            warnings.Add($"{compiled.Count - sentCount} of {compiled.Count} command(s) were refused by Traccar (see each row). Sync again when the tracker is online.");

        if (numbersSent)
        {
            // The tracker now holds exactly these numbers (SOS,D cleared the rest): replace this
            // tracker's sync rows, then refresh the contact-level flag the inbound path reads.
            var placed = assignment.Slots
                .Select((c, i) => (Contact: c, Slot: i + 1))
                .Where(x => x.Contact is not null)
                .Select(x => new { ContactId = x.Contact!.ContactId, DeviceSlot = x.Slot })
                .ToList();

            conn.Open();
            using var tx = conn.BeginTransaction();
            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM GpsAlerts.ContactTrackerSync WHERE TenantId = @TenantId AND GpsDeviceId = @GpsDeviceId;",
                new { TenantId = tenantId, GpsDeviceId = device.Id }, tx, cancellationToken: ct));
            foreach (var p in placed)
            {
                await conn.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO GpsAlerts.ContactTrackerSync (TenantId, ContactId, GpsDeviceId, DeviceSlot)
                    VALUES (@TenantId, @ContactId, @GpsDeviceId, @DeviceSlot);
                    """, new { TenantId = tenantId, p.ContactId, GpsDeviceId = device.Id, p.DeviceSlot }, tx, cancellationToken: ct));
            }
            await conn.ExecuteAsync(new CommandDefinition("""
                UPDATE c
                SET IsSyncedToTracker = CASE WHEN EXISTS (
                        SELECT 1 FROM GpsAlerts.ContactTrackerSync s
                        WHERE s.TenantId = c.TenantId AND s.ContactId = c.Id) THEN 1 ELSE 0 END,
                    LastSyncedAt = CASE WHEN c.Id IN @PlacedIds THEN SYSUTCDATETIME() ELSE c.LastSyncedAt END
                FROM GpsAlerts.CustomerAlertContacts c
                WHERE c.TenantId = @TenantId;
                """,
                new { TenantId = tenantId, PlacedIds = placed.Select(p => p.ContactId).DefaultIfEmpty(0).ToArray() },
                tx, cancellationToken: ct));
            tx.Commit();
        }

        var vg03Count = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1) FROM dbo.GpsDevices
            WHERE TenantId = @TenantId AND IsDeleted = 0
              AND (TrackerModelKey = N'jimi_vg03' OR Model LIKE N'%VG03%');
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return new TrackerProvisioningResultDto(
            GpsDeviceId: device.Id,
            DeviceName: device.Name,
            SimNumber: device.SimNumber,
            FirmwareVerificationStatus: cap.FirmwareVerificationStatus,
            TraccarConnected: traccarConnected,
            CommandsCompiled: compiled.Count,
            CommandsSentViaGprs: sentCount,
            Commands: outcomes,
            JimiTechnicalInquiryEmail: SimAlertEventCatalog.BuildJimiTechnicalInquiryEmail(vg03Count),
            DispatchedAtUtc: dispatchedAtUtc,
            Warnings: warnings);
    }

    public async Task<TrackerProvisionAllResultDto> ProvisionAllDevicesAsync(
        int tenantId, int? userId, CancellationToken ct = default)
    {
        List<(int Id, string Name, int? TraccarDeviceId)> devices;
        using (var conn = dbFactory.CreateConnection())
        {
            devices = (await conn.QueryAsync<(int Id, string Name, int? TraccarDeviceId)>(new CommandDefinition("""
                SELECT d.Id, d.Name, d.TraccarDeviceId
                FROM dbo.GpsDevices d
                WHERE d.TenantId = @TenantId AND d.IsDeleted = 0
                ORDER BY d.Name, d.Id;
                """, new { TenantId = tenantId }, cancellationToken: ct))).ToList();
        }

        var results = new List<TrackerProvisioningResultDto>();
        var skipped = new List<string>();
        foreach (var d in devices)
        {
            if (d.TraccarDeviceId is not > 0)
            {
                skipped.Add($"{d.Name}: not linked to Traccar.");
                continue;
            }
            try
            {
                results.Add(await ProvisionDeviceSimRulesAsync(tenantId, userId, d.Id, sendViaGprs: true, ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Sync all: tracker {GpsDeviceId} failed", d.Id);
                skipped.Add($"{d.Name}: {ex.Message}");
            }
        }

        return new TrackerProvisionAllResultDto(
            DevicesAttempted: results.Count,
            DevicesSynced: results.Count(r => r.CommandsSentViaGprs > 0),
            CommandsSentViaGprs: results.Sum(r => r.CommandsSentViaGprs),
            Results: results,
            Skipped: skipped);
    }

    public async Task<IReadOnlyList<TrackerCommandReplyDto>> GetTrackerCommandRepliesAsync(
        int tenantId, int gpsDeviceId, DateTime? sinceUtc, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();

        // Replies are stored per vehicle (GpsAlertEvents has no TenantId): resolve the
        // device inside the caller's tenant first, then read only that vehicle's rows,
        // joined back to Vehicles on the same tenant.
        var device = await conn.QueryFirstOrDefaultAsync<DeviceVehicleRow>(new CommandDefinition("""
            SELECT d.VehicleId
            FROM dbo.GpsDevices d
            WHERE d.TenantId = @TenantId AND d.Id = @GpsDeviceId AND d.IsDeleted = 0;
            """, new { TenantId = tenantId, GpsDeviceId = gpsDeviceId }, cancellationToken: ct))
            ?? throw new NotFoundException("GpsDevice", gpsDeviceId);

        if (device.VehicleId is not > 0)
            return [];

        DateTime? since = sinceUtc switch
        {
            null => null,
            { Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
            { } other => DateTime.SpecifyKind(other, DateTimeKind.Utc),
        };

        var rows = await conn.QueryAsync<CommandReplyRow>(new CommandDefinition("""
            SELECT TOP (50) e.Id, e.Message AS ReplyText, e.Timestamp AS ReceivedAtUtc
            FROM dbo.GpsAlertEvents e
            INNER JOIN dbo.Vehicles v ON v.Id = e.VehicleId AND v.TenantId = @TenantId
            WHERE e.VehicleId = @VehicleId
              AND e.EventType = N'command_result'
              AND e.IsDeleted = 0
              AND (@SinceUtc IS NULL OR e.Timestamp >= @SinceUtc)
            ORDER BY e.Timestamp DESC, e.Id DESC;
            """, new { TenantId = tenantId, device.VehicleId, SinceUtc = since }, cancellationToken: ct));

        return rows
            .OrderBy(r => r.ReceivedAtUtc).ThenBy(r => r.Id)
            .Select(r => new TrackerCommandReplyDto(
                r.Id,
                r.ReplyText,
                TrackerCommandReplyClassifier.Classify(r.ReplyText),
                DateTime.SpecifyKind(r.ReceivedAtUtc, DateTimeKind.Utc)))
            .ToList();
    }

    public async Task<TestSimAlertResultDto> SendTestSmsAsync(
        int tenantId, int? userId, TestSimAlertRequest request, CancellationToken ct = default)
    {
        var phone = SimAlertEventCatalog.NormalizeCustomerPhone(request.PhoneNumber)
            ?? throw new ConflictException("Enter a valid recipient mobile number (e.g. +923001234567).");

        EnforceTestSmsRateLimit(tenantId);

        using var conn = dbFactory.CreateConnection();
        var (vehicleName, plate, lat, lng, speed, simNumber, traccarId, catalogKey, gpsDeviceId) =
            await ResolveVehicleSnapshotAsync(conn, tenantId, request.VehicleId, request.GpsDeviceId, ct);

        var eventDef = SimAlertEventCatalog.Find(request.EventType) ?? SimAlertEventCatalog.Find("collision")!;
        var lang = string.Equals(request.Language, "ur", StringComparison.OrdinalIgnoreCase) ? "ur" : "en";
        var (title, body) = await RenderAlertContentAsync(
            conn, tenantId, eventDef.EventType, lang, "SMS", eventDef.DefaultPriority,
            vehicleName, plate, lat, lng, speed, "Lahore / Live Test Coordinates", "Test Zone", DateTime.UtcNow, ct);

        if (string.Equals(request.Mode, "TrackerSim", StringComparison.OrdinalIgnoreCase))
        {
            var cap = await ResolveDeviceCapabilityAsync(conn, tenantId, gpsDeviceId, catalogKey, ct);
            var trigger = TrackerSimCommandCompiler.CompileTestSmsTrigger(catalogKey, cap.CommandProtocolFamily);

            var sent = false;
            var details =
                $"Tracker is not linked to Traccar. From your own phone, SMS '{trigger.Payload}' to the tracker SIM: " +
                "the tracker answers that phone by SMS with its location.";
            if (traccarId is > 0)
            {
                var res = await transportRouter.SendAsync(new GpsTransportSendRequest(
                    Transport: "Traccar",
                    TraccarDeviceId: traccarId,
                    TraccarType: trigger.TraccarCommandType,
                    Payload: trigger.Payload,
                    Attributes: null,
                    SmsPhone: simNumber), ct);
                sent = res.Success;
                // A tracker answers on the channel the command came in on. This one went over
                // GPRS, so the location reply comes back to the server (Device replies), and no
                // SMS reaches any phone. The real SMS path is an alarm: ACCALM, POWERALM, …
                details = res.Success
                    ? $"Sent '{trigger.Payload}' to the tracker over GPRS. The tracker answers over GPRS, so its " +
                      "location reply appears under Device Replies (Dashboard tab) and no SMS is sent to the " +
                      "test number. To test the SMS itself, switch the vehicle's ignition ON or OFF: the tracker SIM " +
                      "then SMSes its SOS numbers (the tracker SIM needs SMS balance)."
                    : (res.Error ?? "Traccar command failed.");
            }

            await InsertLogAsync(conn, tenantId, null, null, request.VehicleId, gpsDeviceId, null,
                "Test Recipient", phone, eventDef.EventType, "TrackerSimSms", "TrackerSim", simNumber,
                sent ? "CommandSent" : "Failed", 1, "TraccarGprsCommand", trigger.Payload, details,
                sent ? null : details, body, isTest: true, ct);

            return new TestSimAlertResultDto(sent, "TrackerSim", sent ? "CommandSent" : "ManualFallback", body, trigger.Payload, details);
        }

        var smsSender = channelSenders.FirstOrDefault(s =>
            string.Equals(s.Channel, NotificationChannels.Sms, StringComparison.OrdinalIgnoreCase));

        if (smsSender is null)
            return new TestSimAlertResultDto(false, "ServerSms", "Failed", body, null, "No SMS channel sender registered.");

        var sendRes = await smsSender.SendAsync(new ChannelSendRequest(
            NotificationId: Random.Shared.Next(100000, 999999),
            UserId: userId,
            TenantId: tenantId,
            Title: title,
            Message: body,
            Channel: NotificationChannels.Sms,
            Email: null,
            Phone: phone,
            TypeName: eventDef.EventType,
            Module: "GpsSimAlerts",
            ReferenceId: request.VehicleId), ct);

        await InsertLogAsync(conn, tenantId, null, null, request.VehicleId, gpsDeviceId, null,
            "Test Recipient", phone, eventDef.EventType, "ServerSms", "SheikhGoServer", simNumber,
            sendRes.Success ? "Sent" : sendRes.Status, 1, sendRes.Provider ?? "SmsGateway", null, sendRes.Response,
            sendRes.Success ? null : sendRes.Response, body, isTest: true, ct);

        return new TestSimAlertResultDto(sendRes.Success, "ServerSms", sendRes.Status, body, null, sendRes.Response);
    }

    public async Task<TestSimAlertResultDto> SendTestCallAsync(
        int tenantId, int? userId, TestSimAlertRequest request, CancellationToken ct = default)
    {
        var phone = SimAlertEventCatalog.NormalizeCustomerPhone(request.PhoneNumber)
            ?? throw new ConflictException("Enter a valid recipient mobile number (e.g. +923001234567).");

        using var conn = dbFactory.CreateConnection();
        var (vehicleName, plate, lat, lng, speed, simNumber, _, _, gpsDeviceId) =
            await ResolveVehicleSnapshotAsync(conn, tenantId, request.VehicleId, request.GpsDeviceId, ct);

        var eventDef = SimAlertEventCatalog.Find(request.EventType) ?? SimAlertEventCatalog.Find("collision")!;
        var (_, voiceScript) = await RenderAlertContentAsync(
            conn, tenantId, eventDef.EventType, "en", "VoiceCall", "Critical",
            vehicleName, plate, lat, lng, speed, "Live Test Location", null, DateTime.UtcNow, ct);

        // Voice calls are the tracker SIM's job (device Auto-Call on P2 modes 2/3).
        // The server does not place calls — no Twilio path from this module.
        const string reason =
            "Server-side voice-call test is not supported. The tracker SIM places the Auto-Call " +
            "directly from the vehicle when an alarm fires (EV26R P2 reporting mode 2/3).";

        await InsertLogAsync(conn, tenantId, null, null, request.VehicleId, gpsDeviceId, null,
            "Test Recipient", phone, eventDef.EventType, "ServerVoiceCall", "SheikhGoServer", simNumber,
            "Unconfigured", 1, "NotApplicable", null, reason,
            reason, voiceScript, isTest: true, ct);

        var callRes = (Success: false, Status: "Unconfigured", ProviderReference: (string?)null, Details: reason);

        return new TestSimAlertResultDto(
            callRes.Success,
            "ServerVoiceCall",
            callRes.Status,
            voiceScript,
            null,
            callRes.Details);
    }

    public async Task<int> ProcessInboundEventAsync(InboundGpsAlertTrigger trigger, CancellationToken ct = default)
    {
        var canonical = SimAlertEventCatalog.MapToCatalogEventType(trigger.RawEventType, trigger.RawAlarmAttribute);
        if (canonical is null)
            return 0;

        var def = SimAlertEventCatalog.Find(canonical);
        if (def is null)
            return 0;

        using var conn = dbFactory.CreateConnection();
        var schemaReady = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID(N'GpsAlerts.DeviceEventLogs', N'U') IS NOT NULL THEN 1 ELSE 0 END;",
            cancellationToken: ct)) == 1;
        if (!schemaReady)
            return 0;

        var snapshot = await ResolveVehicleSnapshotAsync(conn, trigger.TenantId, trigger.VehicleId, trigger.GpsDeviceId, ct);
        var rules = await GetRulesAsync(trigger.TenantId, trigger.VehicleId, ct);
        var rule = rules.FirstOrDefault(r => string.Equals(r.EventType, canonical, StringComparison.OrdinalIgnoreCase));
        if (rule is null || !rule.IsEnabled)
            return 0;

        var dedupWindowSec = Math.Max(rule.CooldownSeconds, 15);
        var isDuplicate = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1)
            FROM GpsAlerts.DeviceEventLogs
            WHERE TenantId = @TenantId
              AND VehicleId = @VehicleId
              AND CanonicalEventType = @EventType
              AND IsDuplicate = 0
              AND EventTimestampUtc >= DATEADD(SECOND, -@WindowSec, @EventTime);
            """,
            new
            {
                trigger.TenantId,
                trigger.VehicleId,
                EventType = canonical,
                WindowSec = dedupWindowSec,
                EventTime = trigger.TimestampUtc
            }, cancellationToken: ct)) > 0;

        var simStatus = snapshot.traccarId is > 0 ? "Online" : "Unknown";
        var eventLogId = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO GpsAlerts.DeviceEventLogs (
                TenantId, VehicleId, GpsDeviceId, AlertEventId, SourceType, RawEventType,
                CanonicalEventType, Priority, Latitude, Longitude, SpeedKmh, LocationText,
                DeviceSimStatus, TrackerSimNumber, DeduplicationKey, IsDuplicate, EventTimestampUtc)
            OUTPUT INSERTED.Id
            VALUES (
                @TenantId, @VehicleId, @GpsDeviceId, @AlertEventId, @SourceType, @RawEventType,
                @CanonicalEventType, @Priority, @Latitude, @Longitude, @SpeedKmh, @LocationText,
                @DeviceSimStatus, @TrackerSimNumber, @DedupKey, @IsDuplicate, @EventTimestampUtc);
            """,
            new
            {
                trigger.TenantId,
                trigger.VehicleId,
                GpsDeviceId = snapshot.gpsDeviceId,
                trigger.AlertEventId,
                trigger.SourceType,
                trigger.RawEventType,
                CanonicalEventType = canonical,
                rule.Priority,
                Latitude = trigger.Latitude != 0 ? trigger.Latitude : snapshot.lat,
                Longitude = trigger.Longitude != 0 ? trigger.Longitude : snapshot.lng,
                SpeedKmh = trigger.SpeedKmh > 0 ? trigger.SpeedKmh : snapshot.speed,
                LocationText = trigger.LocationText,
                DeviceSimStatus = simStatus,
                TrackerSimNumber = snapshot.simNumber,
                DedupKey = $"{trigger.TenantId}:{trigger.VehicleId}:{canonical}:{trigger.TimestampUtc:yyyyMMddHHmm}",
                IsDuplicate = isDuplicate,
                EventTimestampUtc = trigger.TimestampUtc
            }, cancellationToken: ct));

        if (isDuplicate)
            return 0;

        var contacts = (await GetContactsAsync(trigger.TenantId, trigger.VehicleId, ct))
            .Where(c => c.IsActive && IsContactSubscribed(c, canonical))
            .ToList();

        if (contacts.Count == 0)
            return 0;

        var cap = await ResolveDeviceCapabilityAsync(conn, trigger.TenantId, snapshot.gpsDeviceId, snapshot.catalogKey, ct);
        // Contacts whose number this very tracker holds (its last Sync via GPRS sent SOS,A with them).
        var syncedOnThisTracker = snapshot.gpsDeviceId is int syncDeviceId
            ? (await conn.QueryAsync<int>(new CommandDefinition(
                "SELECT ContactId FROM GpsAlerts.ContactTrackerSync WHERE TenantId = @TenantId AND GpsDeviceId = @GpsDeviceId;",
                new { trigger.TenantId, GpsDeviceId = syncDeviceId }, cancellationToken: ct))).ToHashSet()
            : [];
        var trackerSmsVerified = cap.SupportsDirectTrackerSms
                                 && string.Equals(cap.FirmwareVerificationStatus, "Verified", StringComparison.OrdinalIgnoreCase);
        var trackerCallVerified = cap.SupportsDirectTrackerVoiceCall
                                  && string.Equals(cap.FirmwareVerificationStatus, "Verified", StringComparison.OrdinalIgnoreCase);

        var lat = trigger.Latitude != 0 ? trigger.Latitude : snapshot.lat;
        var lng = trigger.Longitude != 0 ? trigger.Longitude : snapshot.lng;
        var speed = trigger.SpeedKmh > 0 ? trigger.SpeedKmh : snapshot.speed;
        var location = !string.IsNullOrWhiteSpace(trigger.LocationText)
            ? trigger.LocationText!
            : $"{lat.ToString("0.0000", CultureInfo.InvariantCulture)}, {lng.ToString("0.0000", CultureInfo.InvariantCulture)}";

        var enqueuedOrHandled = 0;
        foreach (var contact in contacts)
        {
            var lang = !string.IsNullOrWhiteSpace(contact.PreferredLanguage) ? contact.PreferredLanguage : rule.Language;
            var (smsTitle, smsBody) = await RenderAlertContentAsync(
                conn, trigger.TenantId, canonical, lang, "SMS", rule.Priority,
                snapshot.vehicleName, snapshot.plate, lat, lng, speed, location, trigger.GeofenceName, trigger.TimestampUtc, ct);

            // 1. Direct Tracker SIM SMS + Server SMS Fallback
            var handledByTrackerSim = false;
            if (rule.TrackerSimSmsEnabled && contact.ReceiveDirectTrackerSms && trackerSmsVerified && syncedOnThisTracker.Contains(contact.Id))
            {
                handledByTrackerSim = true;
                await InsertLogAsync(conn, trigger.TenantId, null, eventLogId, trigger.VehicleId, snapshot.gpsDeviceId, contact.Id,
                    contact.ContactName, contact.PhoneNumber, canonical, "TrackerSimSms", "TrackerSim", snapshot.simNumber,
                    "TrackerAutonomous", 1, "DeviceFirmwareSim", null,
                    "Tracker SIM autonomous SMS active on synced SOS slot.", null, smsBody, isTest: false, ct);
                enqueuedOrHandled++;
            }

            var needsServerSms = contact.ReceiveServerSmsFallback && (
                (!handledByTrackerSim && (rule.ServerSmsFallbackEnabled || rule.TrackerSimSmsEnabled))
                || (handledByTrackerSim && rule.ServerSmsFallbackEnabled && string.Equals(rule.Priority, "Critical", StringComparison.OrdinalIgnoreCase)));

            if (needsServerSms)
            {
                await EnqueueAsync(conn, trigger.TenantId, eventLogId, trigger.VehicleId, snapshot.gpsDeviceId, contact.Id,
                    contact.ContactName, contact.PhoneNumber, canonical, "ServerSms", rule.Priority, smsTitle, smsBody, null, ct);
                enqueuedOrHandled++;
            }

            // 2. Automatic Calling (Tracker SIM Auto-Call vs Server Voice API Fallback)
            if (rule.AutoCallMode != "Off" && contact.ReceiveAutoVoiceCall)
            {
                var trackerHandledCall = false;
                if (rule.AutoCallMode is "TrackerSim" or "TrackerThenServerFallback"
                    && trackerCallVerified
                    && syncedOnThisTracker.Contains(contact.Id))
                {
                    trackerHandledCall = true;
                    await InsertLogAsync(conn, trigger.TenantId, null, eventLogId, trigger.VehicleId, snapshot.gpsDeviceId, contact.Id,
                        contact.ContactName, contact.PhoneNumber, canonical, "TrackerSimCall", "TrackerSim", snapshot.simNumber,
                        "TrackerAutonomous", 1, "DeviceFirmwareAutoDial", null,
                        "Tracker SIM autonomous voice call active (mode 2/3).", null, smsTitle, isTest: false, ct);
                    enqueuedOrHandled++;
                }

                if (rule.AutoCallMode == "ServerVoice"
                    || (rule.AutoCallMode == "TrackerThenServerFallback" && !trackerHandledCall))
                {
                    var (voiceTitle, voiceBody) = await RenderAlertContentAsync(
                        conn, trigger.TenantId, canonical, "en", "VoiceCall", rule.Priority,
                        snapshot.vehicleName, snapshot.plate, lat, lng, speed, location, trigger.GeofenceName, trigger.TimestampUtc, ct);

                    await EnqueueAsync(conn, trigger.TenantId, eventLogId, trigger.VehicleId, snapshot.gpsDeviceId, contact.Id,
                        contact.ContactName, contact.PhoneNumber, canonical, "ServerVoiceCall", rule.Priority, voiceTitle, voiceBody, null, ct);
                    enqueuedOrHandled++;
                }
            }
        }

        return enqueuedOrHandled;
    }

    public async Task<int> ProcessPendingQueueBatchAsync(int batchSize = 25, CancellationToken ct = default)
    {
        using var conn = dbFactory.CreateConnection();
        var exists = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN OBJECT_ID(N'GpsAlerts.NotificationQueue', N'U') IS NOT NULL THEN 1 ELSE 0 END;",
            cancellationToken: ct)) == 1;
        if (!exists)
            return 0;

        var items = (await conn.QueryAsync<QueueRow>(new CommandDefinition("""
            UPDATE TOP (@BatchSize) GpsAlerts.NotificationQueue
            SET Status = N'Processing',
                AttemptCount = AttemptCount + 1
            OUTPUT INSERTED.Id, INSERTED.TenantId, INSERTED.DeviceEventLogId, INSERTED.VehicleId,
                   INSERTED.GpsDeviceId, INSERTED.ContactId, INSERTED.RecipientName, INSERTED.RecipientPhone,
                   INSERTED.EventType, INSERTED.DeliveryChannel, INSERTED.Priority,
                   INSERTED.RenderedTitle, INSERTED.RenderedMessage, INSERTED.TrackerCommandPayload,
                   INSERTED.AttemptCount, INSERTED.MaxAttempts, INSERTED.IsTest
            WHERE Status IN (N'Pending', N'RetryScheduled')
              AND NextAttemptAtUtc <= SYSUTCDATETIME();
            """, new { BatchSize = Math.Clamp(batchSize, 1, 100) }, cancellationToken: ct))).ToList();

        if (items.Count == 0)
            return 0;

        var smsSender = channelSenders.FirstOrDefault(s =>
            string.Equals(s.Channel, NotificationChannels.Sms, StringComparison.OrdinalIgnoreCase));

        var processed = 0;
        foreach (var item in items)
        {
            var success = false;
            var status = "Failed";
            string? provider = null;
            string? providerRef = null;
            string? providerMessageId = null;
            string? responseText = null;
            var unconfigured = false;

            try
            {
                if (string.Equals(item.DeliveryChannel, "ServerSms", StringComparison.OrdinalIgnoreCase))
                {
                    if (smsDispatcher is not null)
                    {
                        // Phase 1 path: provider adapters; "Accepted by gateway" becomes Sent, not Delivered.
                        // A later DLR webhook moves Sent → Delivered | Failed.
                        var smsRes = await smsDispatcher.SendAsync(new SmsSendRequest(
                            QueueId: item.Id,
                            TenantId: item.TenantId,
                            ToPhone: item.RecipientPhone,
                            Body: string.IsNullOrWhiteSpace(item.RenderedMessage)
                                ? item.RenderedTitle
                                : $"{item.RenderedTitle}\n{item.RenderedMessage}",
                            SenderId: null,
                            Priority: item.Priority), ct);

                        success = smsRes.Accepted;
                        status = smsRes.Accepted ? "Sent" : smsRes.Status;
                        provider = smsRes.ProviderMessageId is not null ? "SmsGateway" : "SmsGateway";
                        providerMessageId = smsRes.ProviderMessageId;
                        responseText = smsRes.RawResponse ?? smsRes.FailReason;
                        unconfigured = string.Equals(smsRes.Status, "Unconfigured", StringComparison.OrdinalIgnoreCase);
                    }
                    else if (smsSender is null)
                    {
                        unconfigured = true;
                        status = "Unconfigured";
                        responseText = "SMS sender not registered.";
                    }
                    else
                    {
                        // Legacy generic HTTP sender. Treats res.Success as accepted-not-delivered.
                        var res = await smsSender.SendAsync(new ChannelSendRequest(
                            NotificationId: (int)Math.Clamp(item.Id, 1, int.MaxValue),
                            UserId: null,
                            TenantId: item.TenantId,
                            Title: item.RenderedTitle,
                            Message: item.RenderedMessage,
                            Channel: NotificationChannels.Sms,
                            Email: null,
                            Phone: item.RecipientPhone,
                            TypeName: item.EventType,
                            Module: "GpsSimAlerts",
                            ReferenceId: item.VehicleId), ct);

                        success = res.Success;
                        // Gateway accepted the SMS; carrier → handset delivery is not observed here.
                        status = res.Success ? "DeliveryUnknown" : res.Status;
                        provider = res.Provider ?? "SmsGateway";
                        providerMessageId = res.ProviderMessageId;
                        responseText = res.Response;
                        unconfigured = string.Equals(res.Status, "Unconfigured", StringComparison.OrdinalIgnoreCase);
                    }
                }
                else if (string.Equals(item.DeliveryChannel, "ServerVoiceCall", StringComparison.OrdinalIgnoreCase))
                {
                    // The tracker SIM places voice calls autonomously (EV26R Auto-Call, P2 mode 2/3).
                    // The server does not — any queued ServerVoiceCall row is closed as Unconfigured.
                    unconfigured = true;
                    status = "Unconfigured";
                    provider = "NotApplicable";
                    responseText =
                        "Server-side voice calls are not available in this module. " +
                        "Voice-call alerts are placed by the tracker SIM directly.";
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "GpsAlerts queue item #{Id} failed on attempt {Attempt}", item.Id, item.AttemptCount);
                responseText = ex.Message;
            }

            if (success)
            {
                // "Sent" means the gateway accepted the message; a later DLR will move it to Delivered.
                // "Delivered" is written only when the status came from an adapter path that confirms delivery
                // synchronously (e.g. voice-call "Sent" path or an SMS provider that is DLR-free).
                var finalStatus = string.Equals(status, "Delivered", StringComparison.OrdinalIgnoreCase)
                    ? "Delivered"
                    : "Sent";
                await conn.ExecuteAsync(new CommandDefinition("""
                    UPDATE GpsAlerts.NotificationQueue
                    SET Status = @FinalStatus,
                        ProcessedAtUtc = SYSUTCDATETIME(),
                        SentAtUtc = SYSUTCDATETIME(),
                        ProviderMessageId = COALESCE(@ProviderMessageId, ProviderMessageId),
                        ProviderName = COALESCE(@ProviderName, ProviderName),
                        LastError = NULL
                    WHERE Id = @Id;
                    """, new
                    {
                        item.Id,
                        FinalStatus = finalStatus,
                        ProviderMessageId = providerMessageId,
                        ProviderName = provider
                    }, cancellationToken: ct));
            }
            else if (unconfigured || item.AttemptCount >= item.MaxAttempts)
            {
                await conn.ExecuteAsync(new CommandDefinition("""
                    UPDATE GpsAlerts.NotificationQueue
                    SET Status = @FinalStatus, ProcessedAtUtc = SYSUTCDATETIME(), LastError = @Err
                    WHERE Id = @Id;
                    """,
                    new
                    {
                        item.Id,
                        FinalStatus = unconfigured ? "Unconfigured" : "Failed",
                        Err = Truncate(responseText, 480)
                    }, cancellationToken: ct));
            }
            else
            {
                var delayMin = item.AttemptCount switch { 1 => 1, 2 => 3, _ => 10 };
                await conn.ExecuteAsync(new CommandDefinition("""
                    UPDATE GpsAlerts.NotificationQueue
                    SET Status = N'RetryScheduled',
                        NextAttemptAtUtc = DATEADD(MINUTE, @DelayMin, SYSUTCDATETIME()),
                        LastError = @Err
                    WHERE Id = @Id;
                    """,
                    new { item.Id, DelayMin = delayMin, Err = Truncate(responseText, 480) },
                    cancellationToken: ct));
            }

            await InsertLogAsync(
                conn, item.TenantId, item.Id, item.DeviceEventLogId, item.VehicleId, item.GpsDeviceId, item.ContactId,
                item.RecipientName, item.RecipientPhone, item.EventType, item.DeliveryChannel, "SheikhGoServer", null,
                status, item.AttemptCount, provider, providerRef, responseText,
                success ? null : responseText, item.RenderedMessage, item.IsTest, ct);

            processed++;
        }

        return processed;
    }

    public async Task<int> SweepCriticalEscalationsAsync(
        TimeSpan? escalationAfter = null,
        int batchSize = 50,
        CancellationToken ct = default)
    {
        var window = escalationAfter ?? TimeSpan.FromMinutes(2);

        using var conn = dbFactory.CreateConnection();
        var schemaReady = await conn.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT CASE WHEN COL_LENGTH(N'GpsAlerts.DeviceEventLogs', N'EscalatedAtUtc') IS NOT NULL
                        AND OBJECT_ID(N'GpsAlerts.NotificationQueue', N'U') IS NOT NULL
                   THEN 1 ELSE 0 END;
            """, cancellationToken: ct)) == 1;
        if (!schemaReady)
            return 0;

        // A critical event needs escalation when:
        //  - It is Critical and not a duplicate.
        //  - It is older than the escalation window.
        //  - It has not been escalated yet.
        //  - No existing queue row for it has reached Delivered.
        // Claim via UPDATE ... OUTPUT so two concurrent workers don't both escalate the same event.
        var events = (await conn.QueryAsync<EscalationRow>(new CommandDefinition("""
            UPDATE TOP (@BatchSize) GpsAlerts.DeviceEventLogs
            SET EscalatedAtUtc = SYSUTCDATETIME(),
                EscalationReason = N'No channel delivered within window'
            OUTPUT INSERTED.Id, INSERTED.TenantId, INSERTED.VehicleId, INSERTED.GpsDeviceId,
                   INSERTED.CanonicalEventType, INSERTED.Priority, INSERTED.Latitude, INSERTED.Longitude,
                   INSERTED.SpeedKmh, INSERTED.LocationText, INSERTED.EventTimestampUtc
            WHERE Priority = N'Critical'
              AND IsDuplicate = 0
              AND EscalatedAtUtc IS NULL
              AND EventTimestampUtc <= DATEADD(SECOND, -@WindowSec, SYSUTCDATETIME())
              AND NOT EXISTS (
                  SELECT 1 FROM GpsAlerts.NotificationQueue q
                  WHERE q.DeviceEventLogId = GpsAlerts.DeviceEventLogs.Id
                    AND q.Status = N'Delivered'
              );
            """,
            new { BatchSize = Math.Clamp(batchSize, 1, 200), WindowSec = (int)window.TotalSeconds },
            cancellationToken: ct))).ToList();

        if (events.Count == 0)
            return 0;

        var escalated = 0;
        foreach (var ev in events)
        {
            try
            {
                var snapshot = await ResolveVehicleSnapshotAsync(conn, ev.TenantId, ev.VehicleId, ev.GpsDeviceId, ct);
                var contacts = (await GetContactsAsync(ev.TenantId, ev.VehicleId, ct))
                    .Where(c => c.IsActive && c.ReceiveAutoVoiceCall && IsContactSubscribed(c, ev.CanonicalEventType))
                    .ToList();

                var location = !string.IsNullOrWhiteSpace(ev.LocationText)
                    ? ev.LocationText!
                    : $"{ev.Latitude.ToString("0.0000", CultureInfo.InvariantCulture)}, {ev.Longitude.ToString("0.0000", CultureInfo.InvariantCulture)}";

                foreach (var contact in contacts)
                {
                    var (title, body) = await RenderAlertContentAsync(
                        conn, ev.TenantId, ev.CanonicalEventType, "en", "VoiceCall", ev.Priority,
                        snapshot.vehicleName, snapshot.plate,
                        ev.Latitude, ev.Longitude, ev.SpeedKmh, location, null, ev.EventTimestampUtc, ct);

                    await EnqueueAsync(conn, ev.TenantId, ev.Id, ev.VehicleId, ev.GpsDeviceId, contact.Id,
                        contact.ContactName, contact.PhoneNumber, ev.CanonicalEventType,
                        "ServerVoiceCall", ev.Priority, title, body, null, ct);
                }

                if (auditService is not null)
                {
                    try
                    {
                        await auditService.LogAsync(
                            action: $"SimAlert.CriticalEscalation:{ev.CanonicalEventType}",
                            entityName: "GpsAlerts.DeviceEventLogs",
                            entityId: (int)Math.Clamp(ev.Id, 1, int.MaxValue),
                            cancellationToken: ct);
                    }
                    catch (Exception auditEx)
                    {
                        logger.LogWarning(auditEx, "Audit write failed for escalation of event #{EventId}", ev.Id);
                    }
                }

                logger.LogWarning(
                    "SimAlert critical escalation fired: event #{EventId} ({Type}) tenant={TenantId} vehicle={VehicleId} " +
                    "— enqueued {ContactCount} server voice call(s) because no channel reached Delivered in {WindowSec}s.",
                    ev.Id, ev.CanonicalEventType, ev.TenantId, ev.VehicleId, contacts.Count, (int)window.TotalSeconds);

                escalated++;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "SimAlert escalation failed for event #{EventId}", ev.Id);
            }
        }

        return escalated;
    }

    private sealed class EscalationRow
    {
        public long Id { get; init; }
        public int TenantId { get; init; }
        public int? VehicleId { get; init; }
        public int? GpsDeviceId { get; init; }
        public string CanonicalEventType { get; init; } = "";
        public string Priority { get; init; } = "Critical";
        public double Latitude { get; init; }
        public double Longitude { get; init; }
        public decimal SpeedKmh { get; init; }
        public string? LocationText { get; init; }
        public DateTime EventTimestampUtc { get; init; }
    }

    private static bool IsContactSubscribed(CustomerAlertContactDto contact, string eventType)
    {
        if (contact.SubscribedEvents is not { Count: > 0 })
            return true;
        return contact.SubscribedEvents.Any(e => string.Equals(e, eventType, StringComparison.OrdinalIgnoreCase));
    }

    private static Task EnqueueAsync(
        IDbConnection conn,
        int tenantId,
        long eventLogId,
        int? vehicleId,
        int? gpsDeviceId,
        int? contactId,
        string? recipientName,
        string recipientPhone,
        string eventType,
        string channel,
        string priority,
        string title,
        string message,
        string? trackerCmd,
        CancellationToken ct) =>
        conn.ExecuteAsync(new CommandDefinition("""
            -- Dedup: skip when an identical (tenant, device, channel, event, recipient) row was
            -- enqueued or logged in the last hour. Prevents ignition-flap SMS storms.
            IF NOT EXISTS (
                SELECT 1 FROM GpsAlerts.NotificationQueue
                WHERE TenantId = @TenantId
                  AND ISNULL(GpsDeviceId, 0) = ISNULL(@GpsDeviceId, 0)
                  AND DeliveryChannel = @Channel
                  AND EventType = @EventType
                  AND RecipientPhone = @RecipientPhone
                  AND Status IN (N'Pending', N'Processing', N'RetryScheduled')
                  AND CreatedAtUtc > DATEADD(HOUR, -1, SYSUTCDATETIME()))
            INSERT INTO GpsAlerts.NotificationQueue (
                TenantId, DeviceEventLogId, VehicleId, GpsDeviceId, ContactId,
                RecipientName, RecipientPhone, EventType, DeliveryChannel, Priority,
                RenderedTitle, RenderedMessage, TrackerCommandPayload, Status, MaxAttempts)
            VALUES (
                @TenantId, @EventLogId, @VehicleId, @GpsDeviceId, @ContactId,
                @RecipientName, @RecipientPhone, @EventType, @Channel, @Priority,
                @Title, @Message, @TrackerCmd, N'Pending', 3);
            """,
            new
            {
                TenantId = tenantId,
                EventLogId = eventLogId,
                VehicleId = vehicleId,
                GpsDeviceId = gpsDeviceId,
                ContactId = contactId,
                RecipientName = recipientName,
                RecipientPhone = recipientPhone,
                EventType = eventType,
                Channel = channel,
                Priority = priority,
                Title = Truncate(title, 195),
                Message = Truncate(message, 1480),
                TrackerCmd = trackerCmd
            }, cancellationToken: ct));

    private static Task InsertLogAsync(
        IDbConnection conn,
        int tenantId,
        long? queueId,
        long? eventLogId,
        int? vehicleId,
        int? gpsDeviceId,
        int? contactId,
        string? recipientName,
        string recipientPhone,
        string eventType,
        string channel,
        string senderSource,
        string? trackerSimNumber,
        string status,
        int attempt,
        string? providerName,
        string? providerRef,
        string? providerResponse,
        string? failureReason,
        string? renderedMessage,
        bool isTest,
        CancellationToken ct) =>
        conn.ExecuteAsync(new CommandDefinition("""
            INSERT INTO GpsAlerts.NotificationLogs (
                TenantId, QueueId, DeviceEventLogId, VehicleId, GpsDeviceId, ContactId,
                RecipientName, RecipientPhone, EventType, DeliveryChannel, SenderSource,
                TrackerSimNumber, Status, AttemptNumber, ProviderName, ProviderReference,
                ProviderResponse, FailureReason, RenderedMessage, IsTest, ConfirmedAtUtc)
            VALUES (
                @TenantId, @QueueId, @EventLogId, @VehicleId, @GpsDeviceId, @ContactId,
                @RecipientName, @RecipientPhone, @EventType, @Channel, @SenderSource,
                @TrackerSimNumber, @Status, @Attempt, @ProviderName, @ProviderRef,
                @ProviderResponse, @FailureReason, @RenderedMessage, @IsTest,
                CASE WHEN @Status IN (N'Delivered', N'Sent', N'Answered', N'TrackerAutonomous') THEN SYSUTCDATETIME() ELSE NULL END);
            """,
            new
            {
                TenantId = tenantId,
                QueueId = queueId,
                EventLogId = eventLogId,
                VehicleId = vehicleId,
                GpsDeviceId = gpsDeviceId,
                ContactId = contactId,
                RecipientName = recipientName,
                RecipientPhone = recipientPhone,
                EventType = eventType,
                Channel = channel,
                SenderSource = senderSource,
                TrackerSimNumber = trackerSimNumber,
                Status = status,
                Attempt = attempt,
                ProviderName = providerName,
                ProviderRef = providerRef,
                ProviderResponse = Truncate(providerResponse, 980),
                FailureReason = Truncate(failureReason, 480),
                RenderedMessage = Truncate(renderedMessage, 1480),
                IsTest = isTest
            }, cancellationToken: ct));

    private static async Task<(string Title, string Body)> RenderAlertContentAsync(
        IDbConnection conn,
        int tenantId,
        string eventType,
        string language,
        string channel,
        string priority,
        string vehicleName,
        string plateNumber,
        double lat,
        double lng,
        decimal speedKmh,
        string location,
        string? geofenceName,
        DateTime timestampUtc,
        CancellationToken ct)
    {
        var tpl = await conn.QueryFirstOrDefaultAsync<(string TitleTemplate, string BodyTemplate)>(new CommandDefinition("""
            SELECT TOP 1 TitleTemplate, BodyTemplate
            FROM GpsAlerts.NotificationTemplates
            WHERE IsActive = 1
              AND EventType = @EventType
              AND Channel = @Channel
              AND Language IN (@Language, N'en')
              AND (TenantId = @TenantId OR TenantId IS NULL)
            ORDER BY CASE WHEN TenantId = @TenantId THEN 0 ELSE 1 END,
                     CASE WHEN Language = @Language THEN 0 ELSE 1 END;
            """,
            new { TenantId = tenantId, EventType = eventType, Language = language, Channel = channel },
            cancellationToken: ct));

        var pktTime = timestampUtc.AddHours(5).ToString("hh:mm tt", CultureInfo.InvariantCulture) + " PKT";
        var mapsUrl = SimAlertEventCatalog.BuildGoogleMapsUrl(lat, lng);
        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["priority"] = priority,
            ["vehicleName"] = vehicleName,
            ["plateNumber"] = plateNumber,
            ["time"] = pktTime,
            ["location"] = location,
            ["speed"] = Math.Round(speedKmh, 0).ToString(CultureInfo.InvariantCulture),
            ["mapsUrl"] = mapsUrl,
            ["geofenceName"] = string.IsNullOrWhiteSpace(geofenceName) ? "Assigned Zone" : geofenceName!
        };

        if (string.IsNullOrWhiteSpace(tpl.BodyTemplate))
        {
            var fallbackTitle = SimAlertEventCatalog.Find(eventType)?.Label ?? eventType;
            var fallbackBody =
                $"SheikhGo Vehicle Alert [{priority}]\n{fallbackTitle}\n- Vehicle: {vehicleName}\n- Registration: {plateNumber}\n- Time: {pktTime}\n- Speed: {Math.Round(speedKmh, 0)} km/h\nView Location: {mapsUrl}";
            return (fallbackTitle, fallbackBody);
        }

        return (
            SimAlertEventCatalog.RenderTemplate(tpl.TitleTemplate, vars),
            SimAlertEventCatalog.RenderTemplate(tpl.BodyTemplate, vars));
    }

    private static async Task<DeviceAlertCapabilityDto> ResolveDeviceCapabilityAsync(
        IDbConnection conn, int tenantId, int? gpsDeviceId, string? catalogKey, CancellationToken ct)
    {
        var key = string.IsNullOrWhiteSpace(catalogKey) ? "jimi_vg03" : catalogKey.Trim().ToLowerInvariant();
        var row = await conn.QueryFirstOrDefaultAsync<CapabilityRow>(new CommandDefinition("""
            SELECT TOP 1 Id, TenantId, GpsDeviceId, CatalogKey, BrandName, ModelName, CommandProtocolFamily,
                   SupportsDirectTrackerSms, SupportsDirectTrackerVoiceCall, SupportsPerEventSmsToggle,
                   SupportsDeviceSideGeofence, MaxAuthorizedNumbers, FirmwareVerificationStatus,
                   SupportedEventsJson, Notes, UpdatedAt
            FROM GpsAlerts.DeviceAlertCapabilities
            WHERE (GpsDeviceId IS NOT NULL AND GpsDeviceId = @GpsDeviceId AND TenantId = @TenantId)
               OR (GpsDeviceId IS NULL AND CatalogKey = @CatalogKey AND (TenantId = @TenantId OR TenantId IS NULL))
            ORDER BY CASE WHEN GpsDeviceId = @GpsDeviceId THEN 0 WHEN TenantId = @TenantId THEN 1 ELSE 2 END;
            """, new { TenantId = tenantId, GpsDeviceId = gpsDeviceId, CatalogKey = key }, cancellationToken: ct));

        if (row is not null)
            return MapCapability(row);

        return new DeviceAlertCapabilityDto(
            0, null, gpsDeviceId, key, "Generic", key.ToUpperInvariant(), "JimiGt06",
            SupportsDirectTrackerSms: false,
            SupportsDirectTrackerVoiceCall: false,
            SupportsPerEventSmsToggle: false,
            SupportsDeviceSideGeofence: false,
            MaxAuthorizedNumbers: 3,
            FirmwareVerificationStatus: "ServerFallbackOnly",
            SupportedEvents: SimAlertEventCatalog.All.Select(e => e.EventType).ToList(),
            Notes: "Unverified model — SheikhGo Server SMS & Voice fallback active.",
            UpdatedAt: DateTime.UtcNow);
    }

    private static async Task<IReadOnlyList<DeviceSimStatusItemDto>> LoadDeviceSimStatusesAsync(
        IDbConnection conn, int tenantId, CancellationToken ct)
    {
        const string sql = """
            SELECT d.Id AS GpsDeviceId, d.VehicleId, v.Name AS VehicleName, v.RegistrationNumber AS PlateNumber,
                   d.Name AS DeviceName, d.UniqueId,
                   COALESCE(d.TrackerModelKey, tm.CatalogKey, N'jimi_vg03') AS CatalogKey,
                   COALESCE(tb.Name, N'Jimi IoT') AS BrandName,
                   COALESCE(tm.Name, d.Model, N'JM-VG03') AS ModelName,
                   COALESCE(NULLIF(LTRIM(RTRIM(d.SimNumber)), N''), NULLIF(LTRIM(RTRIM(d.Phone)), N'')) AS SimNumber,
                   CASE WHEN d.LastSeenAt IS NOT NULL AND d.LastSeenAt > DATEADD(MINUTE, -30, GETUTCDATE())
                        THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsOnline,
                   CASE WHEN d.TraccarDeviceId IS NOT NULL THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsTraccarLinked,
                   d.LastSeenAt,
                   -- Same fallback as ResolveDeviceCapabilityAsync (what Sync via GPRS really uses):
                   -- no profile = no direct SMS, no call, ServerFallbackOnly.
                   COALESCE(cap.SupportsDirectTrackerSms, CAST(0 AS BIT)) AS SupportsDirectTrackerSms,
                   COALESCE(cap.SupportsDirectTrackerVoiceCall, CAST(0 AS BIT)) AS SupportsDirectTrackerVoiceCall,
                   COALESCE(cap.FirmwareVerificationStatus, N'ServerFallbackOnly') AS FirmwareVerificationStatus,
                   CASE WHEN cap.FirmwareVerificationStatus IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS HasCapabilityProfile,
                   ISNULL(cnt.SyncedCount, 0) AS SyncedContactsCount
            FROM dbo.GpsDevices d
            LEFT JOIN dbo.Vehicles v ON v.Id = d.VehicleId AND v.IsDeleted = 0
            LEFT JOIN dbo.TrackerModels tm ON tm.Id = d.TrackerModelId
            LEFT JOIN dbo.TrackerBrands tb ON tb.Id = tm.TrackerBrandId
            OUTER APPLY (
                SELECT TOP 1 c.SupportsDirectTrackerSms, c.SupportsDirectTrackerVoiceCall, c.FirmwareVerificationStatus
                FROM GpsAlerts.DeviceAlertCapabilities c
                WHERE (c.GpsDeviceId = d.Id AND c.TenantId = d.TenantId)
                   OR (c.GpsDeviceId IS NULL AND c.CatalogKey = COALESCE(d.TrackerModelKey, tm.CatalogKey, N'jimi_vg03')
                       AND (c.TenantId = d.TenantId OR c.TenantId IS NULL))
                ORDER BY CASE WHEN c.GpsDeviceId = d.Id THEN 0 WHEN c.TenantId = d.TenantId THEN 1 ELSE 2 END
            ) cap
            OUTER APPLY (
                SELECT COUNT(1) AS SyncedCount
                FROM GpsAlerts.ContactTrackerSync s
                INNER JOIN GpsAlerts.CustomerAlertContacts cc ON cc.Id = s.ContactId AND cc.TenantId = s.TenantId AND cc.IsActive = 1
                WHERE s.TenantId = d.TenantId AND s.GpsDeviceId = d.Id
            ) cnt
            WHERE d.TenantId = @TenantId AND d.IsDeleted = 0
            ORDER BY IsOnline DESC, d.Name;
            """;

        var rows = await conn.QueryAsync<DeviceSimRow>(new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct));
        return rows.Select(r => new DeviceSimStatusItemDto(
            r.GpsDeviceId,
            r.VehicleId,
            r.VehicleName,
            r.PlateNumber,
            r.DeviceName,
            r.UniqueId,
            r.CatalogKey,
            r.BrandName,
            r.ModelName,
            r.SimNumber,
            string.IsNullOrWhiteSpace(r.SimNumber) ? null : SimAlertEventCatalog.DetectPakistaniOperator(r.SimNumber),
            r.IsOnline,
            r.IsTraccarLinked,
            r.LastSeenAt,
            r.SupportsDirectTrackerSms,
            r.SupportsDirectTrackerVoiceCall,
            r.FirmwareVerificationStatus,
            r.SyncedContactsCount,
            r.HasCapabilityProfile)).ToList();
    }

    private static async Task<(string vehicleName, string plate, double lat, double lng, decimal speed, string? simNumber, int? traccarId, string? catalogKey, int? gpsDeviceId)>
        ResolveVehicleSnapshotAsync(IDbConnection conn, int tenantId, int? vehicleId, int? gpsDeviceId, CancellationToken ct)
    {
        var row = await conn.QueryFirstOrDefaultAsync<SnapshotRow>(new CommandDefinition("""
            SELECT TOP 1
                   COALESCE(v.Name, d.Name, N'Fleet Vehicle') AS VehicleName,
                   COALESCE(v.RegistrationNumber, d.UniqueId, N'N/A') AS PlateNumber,
                   COALESCE(vcl.Latitude, 31.5204) AS Latitude,
                   COALESCE(vcl.Longitude, 74.3587) AS Longitude,
                   CAST(COALESCE(vcl.Speed, d.LastSpeed, 0) AS DECIMAL(10,2)) AS SpeedKmh,
                   COALESCE(NULLIF(LTRIM(RTRIM(d.SimNumber)), N''), NULLIF(LTRIM(RTRIM(d.Phone)), N'')) AS SimNumber,
                   d.TraccarDeviceId,
                   COALESCE(d.TrackerModelKey, tm.CatalogKey, N'jimi_vg03') AS CatalogKey,
                   d.Id AS GpsDeviceId
            FROM dbo.Vehicles v
            FULL OUTER JOIN dbo.GpsDevices d ON d.VehicleId = v.Id AND d.IsDeleted = 0
            LEFT JOIN dbo.TrackerModels tm ON tm.Id = d.TrackerModelId
            LEFT JOIN dbo.VehicleCurrentLocation vcl ON vcl.VehicleId = v.Id
            WHERE (v.TenantId = @TenantId OR d.TenantId = @TenantId)
              AND (@VehicleId IS NULL OR v.Id = @VehicleId OR d.VehicleId = @VehicleId)
              AND (@GpsDeviceId IS NULL OR d.Id = @GpsDeviceId)
            ORDER BY CASE WHEN d.Id = @GpsDeviceId THEN 0 WHEN v.Id = @VehicleId THEN 1 ELSE 2 END;
            """, new { TenantId = tenantId, VehicleId = vehicleId, GpsDeviceId = gpsDeviceId }, cancellationToken: ct));

        return row is null
            ? ("SheikhGo Test Vehicle", "ABC-123", 31.5204, 74.3587, 65m, null, null, "jimi_vg03", gpsDeviceId)
            : (row.VehicleName, row.PlateNumber, row.Latitude, row.Longitude, row.SpeedKmh, row.SimNumber, row.TraccarDeviceId, row.CatalogKey, row.GpsDeviceId);
    }

    private static async Task<IReadOnlyList<TrackerGeofenceSpec>> LoadCircularGeofencesAsync(
        IDbConnection conn, int tenantId, CancellationToken ct)
    {
        var hasTenantCol = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH('dbo.Geofences', 'TenantId') IS NOT NULL THEN 1 ELSE 0 END;",
            cancellationToken: ct)) == 1;

        if (!hasTenantCol)
            return [];

        var rows = await conn.QueryAsync<(string Name, double CenterLat, double CenterLng, double RadiusMeters)>(
            new CommandDefinition("""
                SELECT TOP 3 Name, CenterLat, CenterLng, RadiusMeters
                FROM dbo.Geofences
                WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1 AND AreaType = N'circle'
                ORDER BY Id DESC;
                """, new { TenantId = tenantId }, cancellationToken: ct));

        return rows.Select(r => new TrackerGeofenceSpec(
            r.Name, r.CenterLat, r.CenterLng, Math.Max((int)Math.Round(r.RadiusMeters), 100))).ToList();
    }

    private static DeviceAlertCapabilityDto MapCapability(CapabilityRow r) => new(
        r.Id,
        r.TenantId,
        r.GpsDeviceId,
        r.CatalogKey,
        r.BrandName,
        r.ModelName,
        r.CommandProtocolFamily,
        r.SupportsDirectTrackerSms,
        r.SupportsDirectTrackerVoiceCall,
        r.SupportsPerEventSmsToggle,
        r.SupportsDeviceSideGeofence,
        r.MaxAuthorizedNumbers,
        r.FirmwareVerificationStatus,
        ParseStringList(r.SupportedEventsJson) ?? [],
        r.Notes,
        r.UpdatedAt);

    private static IReadOnlyList<string>? ParseStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<List<string>>(json, JsonOpts); }
        catch { return null; }
    }

    private static string Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? "" : (value.Length <= max ? value : value[..max]);

    private sealed class KpiAggRow
    {
        public int? TotalSmsSent { get; init; }
        public int? TrackerSimSmsCount { get; init; }
        public int? ServerSmsCount { get; init; }
        public int? SmsDelivered { get; init; }
        public int? SmsFailed { get; init; }
        public int? TotalCalls { get; init; }
        public int? CallsAnswered { get; init; }
        public int? CallsUnanswered { get; init; }
        public int? CallsFailed { get; init; }
        public int? TrackerCommandsSent { get; init; }
        public int? TrackerCommandsFailed { get; init; }
    }

    private sealed class CapabilityRow
    {
        public int Id { get; init; }
        public int? TenantId { get; init; }
        public int? GpsDeviceId { get; init; }
        public string CatalogKey { get; init; } = string.Empty;
        public string BrandName { get; init; } = string.Empty;
        public string ModelName { get; init; } = string.Empty;
        public string CommandProtocolFamily { get; init; } = "JimiGt06";
        public bool SupportsDirectTrackerSms { get; init; }
        public bool SupportsDirectTrackerVoiceCall { get; init; }
        public bool SupportsPerEventSmsToggle { get; init; }
        public bool SupportsDeviceSideGeofence { get; init; }
        public int MaxAuthorizedNumbers { get; init; }
        public string FirmwareVerificationStatus { get; init; } = "PendingConfirmation";
        public string? SupportedEventsJson { get; init; }
        public string? Notes { get; init; }
        public DateTime UpdatedAt { get; init; }
    }

    private sealed class ContactRow
    {
        public int Id { get; init; }
        public int? VehicleId { get; init; }
        public string? VehicleName { get; init; }
        public string? PlateNumber { get; init; }
        public int? GpsDeviceId { get; init; }
        public string ContactName { get; init; } = string.Empty;
        public string PhoneNumber { get; init; } = string.Empty;
        public string MobileOperator { get; init; } = "Jazz";
        public int SlotIndex { get; init; }
        public string PreferredLanguage { get; init; } = "en";
        public bool ReceiveDirectTrackerSms { get; init; }
        public bool ReceiveServerSmsFallback { get; init; }
        public bool ReceiveAutoVoiceCall { get; init; }
        public bool ReceivePush { get; init; }
        public string? SubscribedEventsJson { get; init; }
        public bool IsActive { get; init; }
        public bool IsSyncedToTracker { get; init; }
        public DateTime? LastSyncedAt { get; init; }
        public int SyncedTrackerCount { get; init; }
        public int TargetTrackerCount { get; init; }
    }

    private sealed class RuleRow
    {
        public int Id { get; init; }
        public int? VehicleId { get; init; }
        public string EventType { get; init; } = string.Empty;
        public string Priority { get; init; } = "High";
        public bool IsEnabled { get; init; }
        public bool TrackerSimSmsEnabled { get; init; }
        public bool ServerSmsFallbackEnabled { get; init; }
        public string AutoCallMode { get; init; } = "Off";
        public bool PushEnabled { get; init; }
        public string GeofenceEvaluationMode { get; init; } = "ServerSide";
        public int CooldownSeconds { get; init; }
        public int? SpeedThresholdKmh { get; init; }
        public string Language { get; init; } = "en";
    }

    private sealed class TemplateRow
    {
        public int Id { get; init; }
        public int? TenantId { get; init; }
        public string EventType { get; init; } = string.Empty;
        public string Language { get; init; } = "en";
        public string Channel { get; init; } = "SMS";
        public string TitleTemplate { get; init; } = string.Empty;
        public string BodyTemplate { get; init; } = string.Empty;
        public DateTime UpdatedAt { get; init; }
    }

    private sealed class DeviceTargetRow
    {
        public int Id { get; init; }
        public int? VehicleId { get; init; }
        public string Name { get; init; } = string.Empty;
        public string UniqueId { get; init; } = string.Empty;
        public string? Model { get; init; }
        public string? SimNumber { get; init; }
        public int? TraccarDeviceId { get; init; }
        public string CatalogKey { get; init; } = "jimi_vg03";
        public string BrandName { get; init; } = "Jimi IoT";
        public string ModelName { get; init; } = "JM-VG03";
    }

    private sealed class DeviceVehicleRow
    {
        public int? VehicleId { get; init; }
    }

    private sealed class CommandReplyRow
    {
        public int Id { get; init; }
        public string ReplyText { get; init; } = string.Empty;
        public DateTime ReceivedAtUtc { get; init; }
    }

    private sealed class DeviceSimRow
    {
        public int GpsDeviceId { get; init; }
        public int? VehicleId { get; init; }
        public string? VehicleName { get; init; }
        public string? PlateNumber { get; init; }
        public string DeviceName { get; init; } = string.Empty;
        public string UniqueId { get; init; } = string.Empty;
        public string? CatalogKey { get; init; }
        public string BrandName { get; init; } = "Jimi IoT";
        public string ModelName { get; init; } = "JM-VG03";
        public string? SimNumber { get; init; }
        public bool IsOnline { get; init; }
        public bool IsTraccarLinked { get; init; }
        public DateTime? LastSeenAt { get; init; }
        public bool SupportsDirectTrackerSms { get; init; }
        public bool SupportsDirectTrackerVoiceCall { get; init; }
        public string FirmwareVerificationStatus { get; init; } = "ServerFallbackOnly";
        public int SyncedContactsCount { get; init; }
        public bool HasCapabilityProfile { get; init; }
    }

    private sealed class SnapshotRow
    {
        public string VehicleName { get; init; } = string.Empty;
        public string PlateNumber { get; init; } = string.Empty;
        public double Latitude { get; init; }
        public double Longitude { get; init; }
        public decimal SpeedKmh { get; init; }
        public string? SimNumber { get; init; }
        public int? TraccarDeviceId { get; init; }
        public string? CatalogKey { get; init; }
        public int? GpsDeviceId { get; init; }
    }

    private sealed class QueueRow
    {
        public long Id { get; init; }
        public int TenantId { get; init; }
        public long? DeviceEventLogId { get; init; }
        public int? VehicleId { get; init; }
        public int? GpsDeviceId { get; init; }
        public int? ContactId { get; init; }
        public string? RecipientName { get; init; }
        public string RecipientPhone { get; init; } = string.Empty;
        public string EventType { get; init; } = string.Empty;
        public string DeliveryChannel { get; init; } = string.Empty;
        public string Priority { get; init; } = "High";
        public string RenderedTitle { get; init; } = string.Empty;
        public string RenderedMessage { get; init; } = string.Empty;
        public string? TrackerCommandPayload { get; init; }
        public int AttemptCount { get; init; }
        public int MaxAttempts { get; init; }
        public bool IsTest { get; init; }
    }

    private void EnforceTestSmsRateLimit(int tenantId)
    {
        var key = $"GpsSimAlert:TestSms:{tenantId}:{DateTime.UtcNow:yyyyMMddHHmm}";
        var count = memoryCache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2);
            return new TestSmsCounter();
        })!;

        var hits = Interlocked.Increment(ref count.Hits);
        if (hits > TestSmsMaxPerMinute)
            throw new ConflictException(
                $"Test SMS limit reached — this company already sent {TestSmsMaxPerMinute} test messages in the last minute. " +
                "Please wait a minute before sending another test.");
    }

    private sealed class TestSmsCounter
    {
        public int Hits;
    }
}
