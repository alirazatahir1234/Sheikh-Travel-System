using System.Security.Cryptography;
using System.Text;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SheikhTravelSystem.API.Authorization;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts.Sms;

namespace SheikhTravelSystem.API.Controllers;

/// <summary>
/// SheikhGo Hybrid GPS Tracker → Customer SIM SMS &amp; Auto-Call Alert System API:
/// Delivery Dashboard, 14-Event Notification Rules, Customer Alert Contacts,
/// Tracker Firmware Capabilities (JM-VG03 / multi-tracker), GPRS Command Provisioning,
/// Templates, Test SMS / Test Auto-Call, and Traccar Event Webhook.
/// </summary>
[Authorize]
[RequireModule(TenantModuleCatalog.GpsModuleCode)]
[RequirePermission(GpsPermissions.AlertView)]
[Route("api/gps/sim-alerts")]
public sealed class GpsSimAlertsController : BaseApiController
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard(
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        CancellationToken ct)
        => Ok(await Mediator.Send(new GetSimAlertDashboardQuery(fromUtc, toUtc), ct));

    [HttpGet("jimi-inquiry-email")]
    public IActionResult GetJimiInquiryEmail([FromQuery] int vg03Count = 1)
        => Ok(new { emailBody = SimAlertEventCatalog.BuildJimiTechnicalInquiryEmail(vg03Count) });

    // ── Tracker Hardware & Firmware Capabilities ────────────────────────────
    [HttpGet("capabilities")]
    public async Task<IActionResult> GetCapabilities(CancellationToken ct)
        => Ok(await Mediator.Send(new GetSimDeviceCapabilitiesQuery(), ct));

    [RequirePermission(GpsPermissions.DeviceManage)]
    [HttpPut("capabilities")]
    public async Task<IActionResult> UpsertCapability(
        [FromBody] UpdateDeviceAlertCapabilityRequest body,
        CancellationToken ct)
        => Ok(await Mediator.Send(new UpsertSimDeviceCapabilityCommand(body), ct));

    // ── Customer Alert Contacts (SIM Numbers & Event Subscriptions) ─────────
    [HttpGet("contacts")]
    public async Task<IActionResult> GetContacts([FromQuery] int? vehicleId, CancellationToken ct)
        => Ok(await Mediator.Send(new GetSimAlertContactsQuery(vehicleId), ct));

    [RequirePermission(GpsPermissions.DeviceManage)]
    [HttpPost("contacts")]
    public async Task<IActionResult> UpsertContact(
        [FromBody] UpsertCustomerAlertContactRequest body,
        CancellationToken ct)
    {
        var id = await Mediator.Send(new UpsertSimAlertContactCommand(body), ct);
        return Ok(new { id });
    }

    [RequirePermission(GpsPermissions.DeviceManage)]
    [HttpDelete("contacts/{contactId:int}")]
    public async Task<IActionResult> DeleteContact(int contactId, CancellationToken ct)
    {
        var ok = await Mediator.Send(new DeleteSimAlertContactCommand(contactId), ct);
        return ok ? NoContent() : NotFound();
    }

    // ── 14-Event Rules & Auto-Call Preferences ──────────────────────────────
    [HttpGet("rules")]
    public async Task<IActionResult> GetRules([FromQuery] int? vehicleId, CancellationToken ct)
        => Ok(await Mediator.Send(new GetSimNotificationRulesQuery(vehicleId), ct));

    [RequirePermission(GpsPermissions.DeviceManage)]
    [HttpPut("rules")]
    public async Task<IActionResult> SaveRules(
        [FromBody] SaveSimNotificationRulesRequest body,
        CancellationToken ct)
    {
        await Mediator.Send(new SaveSimNotificationRulesCommand(body), ct);
        return NoContent();
    }

    // ── SMS & Voice Templates (English / Urdu + Google Maps Link) ───────────
    [HttpGet("templates")]
    public async Task<IActionResult> GetTemplates([FromQuery] string? language, CancellationToken ct)
        => Ok(await Mediator.Send(new GetSimNotificationTemplatesQuery(language), ct));

    [RequirePermission(GpsPermissions.DeviceManage)]
    [HttpPut("templates")]
    public async Task<IActionResult> UpsertTemplate(
        [FromBody] UpsertSimNotificationTemplateRequest body,
        CancellationToken ct)
    {
        var id = await Mediator.Send(new UpsertSimNotificationTemplateCommand(body), ct);
        return Ok(new { id });
    }

    // ── Delivery Audit Logs & Queue Retry ───────────────────────────────────
    [HttpGet("logs")]
    public async Task<IActionResult> GetLogs(
        [FromQuery] int? vehicleId,
        [FromQuery] string? channel,
        [FromQuery] string? status,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
        => Ok(await Mediator.Send(new GetSimNotificationLogsQuery(vehicleId, channel, status, limit), ct));

    [RequirePermission(GpsPermissions.DeviceManage)]
    [HttpPost("queue/retry")]
    public async Task<IActionResult> RetryFailedQueue(CancellationToken ct)
    {
        var count = await Mediator.Send(new RetrySimAlertQueueCommand(), ct);
        return Ok(new { retried = count });
    }

    // ── Direct Tracker SIM Provisioning (SOS,A,...#, ACCALM, POWERALM...) ───
    [RequirePermission(GpsPermissions.CommandSend)]
    [HttpPost("devices/{gpsDeviceId:int}/provision")]
    public async Task<IActionResult> ProvisionTrackerSim(
        int gpsDeviceId,
        [FromQuery] bool sendViaGprs = true,
        CancellationToken ct = default)
        => Ok(await Mediator.Send(new ProvisionTrackerSimRulesCommand(gpsDeviceId, sendViaGprs), ct));

    // Same as the per-tracker Sync via GPRS, for every Traccar-linked tracker of the company.
    [RequirePermission(GpsPermissions.CommandSend)]
    [HttpPost("devices/provision-all")]
    public async Task<IActionResult> ProvisionAllTrackerSims(CancellationToken ct = default)
        => Ok(await Mediator.Send(new ProvisionAllTrackerSimRulesCommand(), ct));

    // What the tracker answered ("OK!", "invalid command!") — read-only, AlertView.
    [HttpGet("devices/{gpsDeviceId:int}/command-replies")]
    public async Task<IActionResult> GetTrackerCommandReplies(
        int gpsDeviceId,
        [FromQuery] DateTime? sinceUtc,
        CancellationToken ct)
        => Ok(await Mediator.Send(new GetTrackerCommandRepliesQuery(gpsDeviceId, sinceUtc), ct));

    // ── Test SMS & Test Auto-Call ───────────────────────────────────────────
    [RequirePermission(GpsPermissions.DeviceManage)]
    [HttpPost("test-sms")]
    public async Task<IActionResult> TestSms([FromBody] TestSimAlertRequest body, CancellationToken ct)
        => Ok(await Mediator.Send(new SendTestSimSmsCommand(body), ct));

    [RequirePermission(GpsPermissions.DeviceManage)]
    [HttpPost("test-call")]
    public async Task<IActionResult> TestCall([FromBody] TestSimAlertRequest body, CancellationToken ct)
        => Ok(await Mediator.Send(new SendTestSimCallCommand(body), ct));

    // ── Real-Time Traccar Event Forwarder Webhook ───────────────────────────
    [AllowAnonymous]
    [HttpPost("webhook/traccar")]
    public async Task<IActionResult> ReceiveTraccarEventWebhook(
        [FromBody] TraccarWebhookPayloadDto payload,
        [FromServices] IConfiguration configuration,
        [FromServices] IDbConnectionFactory dbFactory,
        [FromServices] IGpsSimAlertService simAlertService,
        CancellationToken ct)
    {
        var expectedKey = configuration["GpsSettings:DeviceApiKey"];
        var providedKey = Request.Headers["X-Device-Api-Key"].FirstOrDefault()
                          ?? Request.Query["apiKey"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(expectedKey) || string.IsNullOrWhiteSpace(providedKey))
            return Unauthorized(new { message = "Valid X-Device-Api-Key is required." });

        var expectedBytes = Encoding.UTF8.GetBytes(expectedKey.Trim());
        var providedBytes = Encoding.UTF8.GetBytes(providedKey.Trim());
        if (expectedBytes.Length != providedBytes.Length
            || !CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
        {
            return Unauthorized(new { message = "Invalid webhook API key." });
        }

        if (payload.Event is null || string.IsNullOrWhiteSpace(payload.Event.Type))
            return Ok(new { accepted = false, reason = "Empty event type" });

        using var conn = dbFactory.CreateConnection();
        var deviceMatch = await conn.QueryFirstOrDefaultAsync<(int Id, int TenantId, int? VehicleId)>(
            new CommandDefinition("""
                SELECT TOP 1 Id, TenantId, VehicleId
                FROM dbo.GpsDevices
                WHERE IsDeleted = 0
                  AND ((@TraccarId IS NOT NULL AND TraccarDeviceId = @TraccarId)
                       OR (@UniqueId IS NOT NULL AND UniqueId = @UniqueId));
                """,
                new
                {
                    TraccarId = payload.Device?.Id ?? payload.Event.DeviceId,
                    UniqueId = payload.Device?.UniqueId
                }, cancellationToken: ct));

        if (deviceMatch.TenantId <= 0 || deviceMatch.VehicleId is null or <= 0)
            return Ok(new { accepted = false, reason = "Unlinked device" });

        string? rawAlarm = null;
        if (payload.Event.Attributes is not null
            && payload.Event.Attributes.TryGetValue("alarm", out var alarmObj)
            && alarmObj is not null)
        {
            rawAlarm = alarmObj.ToString();
        }

        var speedKmh = (decimal)((payload.Position?.Speed ?? 0) * 1.852);
        var dispatched = await simAlertService.ProcessInboundEventAsync(new InboundGpsAlertTrigger(
            TenantId: deviceMatch.TenantId,
            VehicleId: deviceMatch.VehicleId.Value,
            GpsDeviceId: deviceMatch.Id,
            AlertEventId: null,
            RawEventType: payload.Event.Type,
            RawAlarmAttribute: rawAlarm,
            Latitude: payload.Position?.Latitude ?? 0,
            Longitude: payload.Position?.Longitude ?? 0,
            SpeedKmh: speedKmh,
            LocationText: payload.Position?.Address,
            GeofenceName: null,
            TimestampUtc: (payload.Event.EventTime ?? DateTime.UtcNow).ToUniversalTime(),
            SourceType: "TraccarWebhook"), ct);

        return Ok(new { accepted = true, dispatched });
    }

    // ── SMS Delivery-Receipt (DLR) webhook ──────────────────────────────────
    // Provider pushes here after its carrier network confirms delivery / failure.
    // Only the DLR authoritatively moves a queue row from Sent → Delivered | Failed.
    // The adapter owns signature verification and payload parsing — the controller is thin.
    [AllowAnonymous]
    [HttpPost("webhooks/sms-dlr/{providerKey}")]
    public async Task<IActionResult> ReceiveSmsDlr(
        string providerKey,
        [FromServices] ISmsGatewayDispatcher dispatcher,
        [FromServices] IDbConnectionFactory dbFactory,
        CancellationToken ct)
    {
        var adapter = dispatcher.GetAdapter(providerKey);
        if (adapter is null)
            return NotFound(new { message = $"No SMS adapter registered for provider '{providerKey}'." });

        // Materialize the request into a provider-agnostic input for the Application layer.
        string? rawBody = null;
        if (Request.ContentLength is > 0)
        {
            Request.EnableBuffering();
            using var reader = new System.IO.StreamReader(Request.Body, leaveOpen: true);
            rawBody = await reader.ReadToEndAsync(ct);
            Request.Body.Position = 0;
        }
        var headers = Request.Headers.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.ToString(),
            StringComparer.OrdinalIgnoreCase);
        var query = Request.Query.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.ToString(),
            StringComparer.OrdinalIgnoreCase);
        var dlrInput = new SmsDlrInput(headers, query, rawBody, Request.ContentType);

        bool signatureOk;
        try
        {
            signatureOk = await adapter.VerifyDlrSignatureAsync(dlrInput, ct);
        }
        catch (NotImplementedException ex)
        {
            // Adapter is deliberately refusing to accept DLRs until its spec is confirmed.
            // Returning 501 (not 200) so the provider retries, and we don't silently drop DLR traffic.
            return StatusCode(StatusCodes.Status501NotImplemented, new { message = ex.Message });
        }

        if (!signatureOk)
            return Unauthorized(new { message = "DLR signature verification failed." });

        SmsDlrPayload? payload;
        try
        {
            payload = await adapter.ParseDlrAsync(dlrInput, ct);
        }
        catch (NotImplementedException ex)
        {
            return StatusCode(StatusCodes.Status501NotImplemented, new { message = ex.Message });
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.ProviderMessageId))
            return BadRequest(new { message = "DLR payload missing provider message id." });

        var terminalStatus = payload.DeliveryStatus switch
        {
            "Delivered" => "Delivered",
            "Failed" or "Expired" => "Failed",
            _ => null
        };
        if (terminalStatus is null)
            return BadRequest(new { message = $"Unknown DLR status '{payload.DeliveryStatus}'." });

        using var conn = dbFactory.CreateConnection();
        // Match on (ProviderName, ProviderMessageId) so one provider cannot deliver a DLR
        // for a message id that belongs to another provider's namespace.
        var affected = await conn.ExecuteAsync(new CommandDefinition("""
            UPDATE GpsAlerts.NotificationQueue
            SET Status = @FinalStatus,
                ProcessedAtUtc = SYSUTCDATETIME(),
                LastError = @Err
            WHERE ProviderMessageId = @ProviderMessageId
              AND ProviderName = @ProviderName
              AND Status IN (N'Sent', N'Processing', N'RetryScheduled');
            """,
            new
            {
                FinalStatus = terminalStatus,
                payload.ProviderMessageId,
                ProviderName = adapter.ProviderKey,
                Err = terminalStatus == "Failed" ? payload.FailReason : null
            }, cancellationToken: ct));

        return Ok(new { accepted = true, updated = affected, status = terminalStatus });
    }
}
