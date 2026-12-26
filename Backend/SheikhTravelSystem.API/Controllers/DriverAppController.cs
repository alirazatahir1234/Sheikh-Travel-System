using SheikhTravelSystem.API.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using SheikhTravelSystem.API.Middleware;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Features.DriverApp.Commands;
using SheikhTravelSystem.Application.Features.DriverApp.DTOs;
using SheikhTravelSystem.Application.Features.DriverApp.Queries;
using SheikhTravelSystem.Application.Features.FuelLogs.DTOs;
using SheikhTravelSystem.Application.Features.Settlements.Queries;
using SheikhTravelSystem.Application.Features.DriverWallets;
using SheikhTravelSystem.Application.Features.DriverWallets.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Queries;
using SheikhTravelSystem.Application.Features.Fleet.EvAnomaly;
using SheikhTravelSystem.Application.Features.SosDispatch;
using SheikhTravelSystem.Application.Features.FatigueDetection;
using SheikhTravelSystem.Application.Features.FuelFraud;

namespace SheikhTravelSystem.API.Controllers;

[Authorize]
[RequireProduct(TenantModuleCatalog.FleetModuleCode)]
[ApiController]
[Route("api/driver-app")]
public class DriverAppController : BaseApiController
{
    // ── Auth ──────────────────────────────────────────────────────────────────

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("auth/login")]
    public async Task<IActionResult> Login([FromBody] DriverLoginRequest request)
        => Ok(await Mediator.Send(new DriverLoginCommand(request.Phone, request.Password, CompanyCodeOf(request.CompanyCode))));

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("auth/forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] DriverForgotPasswordRequest request)
        => Ok(await Mediator.Send(new DriverForgotPasswordCommand(request.Phone, CompanyCodeOf(request.CompanyCode))));

    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [HttpPost("auth/reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] DriverResetPasswordRequest request)
        => Ok(await Mediator.Send(new DriverResetPasswordCommand(request.Token, request.NewPassword)));

    /// <summary>
    /// The company the driver named: the body's company code, else the raw X-Tenant-Slug header
    /// (white-label and older app builds). An empty code, or a header of "default" (older builds
    /// send it on every request), means no company was named, so the handler finds the company
    /// from the phone. A typed body code of "default" is kept: it is Sheikh Travel's real slug.
    /// The resolved tenant on ITenantContext is not used: the anonymous fallback sets it even when
    /// no company was named.
    /// </summary>
    private string? CompanyCodeOf(string? bodyCode)
    {
        if (!string.IsNullOrWhiteSpace(bodyCode))
            return bodyCode.Trim();

        var header = Request.Headers[TenantResolutionMiddleware.TenantSlugHeader].FirstOrDefault()?.Trim();
        return string.IsNullOrEmpty(header) || string.Equals(header, "default", StringComparison.OrdinalIgnoreCase)
            ? null
            : header;
    }

    // ── Profile & Dashboard ──────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
        => Ok(await Mediator.Send(new GetDriverProfileQuery()));

    [Authorize(Roles = "Driver")]
    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
        => Ok(await Mediator.Send(new GetDriverDashboardQuery()));

    [Authorize(Roles = "Driver")]
    [HttpGet("performance/score")]
    public async Task<IActionResult> GetMyPerformanceScore(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
        => Ok(await Mediator.Send(new GetMyDriverPerformanceQuery(from, to)));

    [Authorize(Roles = "Driver")]
    [HttpGet("status")]
    public async Task<IActionResult> GetDriverStatus()
        => Ok(await Mediator.Send(new GetDriverStatusQuery()));

    [Authorize(Roles = "Driver")]
    [HttpPost("status")]
    public async Task<IActionResult> SetDriverStatus([FromBody] SetDriverStatusRequest request)
        => Ok(await Mediator.Send(new SetDriverStatusCommand(request.Status)));

    // ── Trips ────────────────────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("trips")]
    public async Task<IActionResult> GetTrips()
        => Ok(await Mediator.Send(new GetDriverTripsQuery()));

    /// <summary>Accept trip / start driving to pickup (TripStatus.Started).</summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("trips/{id:int}/accept")]
    public async Task<IActionResult> AcceptTrip(int id, [FromQuery] DriverTripIdKind kind = DriverTripIdKind.Unknown)
        => Ok(await Mediator.Send(new DriverAdvanceTripCommand(id, DriverTripAction.Accept, IdKind: kind)));

    /// <summary>Arrived at pickup (TripStatus.AtPickup).</summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("trips/{id:int}/arrived")]
    public async Task<IActionResult> ArrivedTrip(int id, [FromQuery] DriverTripIdKind kind = DriverTripIdKind.Unknown)
        => Ok(await Mediator.Send(new DriverAdvanceTripCommand(id, DriverTripAction.Arrived, IdKind: kind)));

    /// <summary>Passenger onboard / enroute (TripStatus.Enroute).</summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("trips/{id:int}/onboard")]
    public async Task<IActionResult> OnboardTrip(int id, [FromQuery] DriverTripIdKind kind = DriverTripIdKind.Unknown)
        => Ok(await Mediator.Send(new DriverAdvanceTripCommand(id, DriverTripAction.Onboard, IdKind: kind)));

    /// <summary>Legacy alias for Accept (driving to pickup).</summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("trips/{id:int}/start")]
    public async Task<IActionResult> StartTrip(int id, [FromQuery] DriverTripIdKind kind = DriverTripIdKind.Unknown)
        => Ok(await Mediator.Send(new DriverAdvanceTripCommand(id, DriverTripAction.Accept, IdKind: kind)));

    [Authorize(Roles = "Driver")]
    [HttpPost("trips/{id:int}/complete")]
    public async Task<IActionResult> CompleteTrip(
        int id,
        [FromQuery] DriverTripIdKind kind = DriverTripIdKind.Unknown,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] string? remarks = null)
        => Ok(await Mediator.Send(new DriverAdvanceTripCommand(id, DriverTripAction.Complete, remarks, kind)));

    [Authorize(Roles = "Driver")]
    [HttpPost("trips/{id:int}/reject")]
    public async Task<IActionResult> RejectTrip(
        int id, [FromBody] string reason, [FromQuery] DriverTripIdKind kind = DriverTripIdKind.Unknown)
        => Ok(await Mediator.Send(new DriverAdvanceTripCommand(id, DriverTripAction.Reject, reason, kind)));

    [Authorize(Roles = "Driver")]
    [HttpGet("trips/{id:int}/payment-summary")]
    public async Task<IActionResult> GetTripPaymentSummary(int id)
        => Ok(await Mediator.Send(new GetDriverTripPaymentSummaryQuery(id)));

    [Authorize(Roles = "Driver")]
    [HttpPost("trips/{id:int}/collect-payment")]
    public async Task<IActionResult> CollectTripPayment(int id, [FromBody] DriverCollectPaymentRequest request)
        => Ok(await Mediator.Send(new DriverCollectPaymentCommand(
            id, request.AmountReceived, request.PaymentMethod, request.ReferenceNumber, request.Notes)));

    [Authorize(Roles = "Driver")]
    [HttpPost("trips/location")]
    public async Task<IActionResult> PostLocation([FromBody] DriverLocationDto location)
        => Ok(await Mediator.Send(new DriverPostLocationCommand(location)));

    [Authorize(Roles = "Driver")]
    [HttpPost("location/batch")]
    public async Task<IActionResult> PostLocationBatch([FromBody] DriverLocationBatchDto batch)
        => Ok(await Mediator.Send(new DriverPostLocationBatchCommand(batch.Positions)));

    // ── Attendance ───────────────────────────────────────────────────────────
    // Policy Attendance.DriverSelf: authenticated DRIVER/Driver + driver_id claim
    // (covers legacy enum + RBAC code; does not remove auth — non-drivers still 403).

    [Authorize(Policy = AttendanceAuthPolicies.DriverSelf)]
    [HttpPost("attendance/check-in")]
    public async Task<IActionResult> CheckIn([FromBody] DriverCheckInRequest request)
        => Ok(await Mediator.Send(new DriverCheckInCommand(request.Latitude, request.Longitude, request.OccurredAtUtc)));

    [Authorize(Policy = AttendanceAuthPolicies.DriverSelf)]
    [HttpPost("attendance/check-out")]
    public async Task<IActionResult> CheckOut([FromBody] DriverCheckOutRequest request)
        => Ok(await Mediator.Send(new DriverCheckOutCommand(request.Latitude, request.Longitude, request.OccurredAtUtc)));

    [Authorize(Policy = AttendanceAuthPolicies.DriverSelf)]
    [HttpGet("attendance/history")]
    public async Task<IActionResult> GetAttendanceHistory(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30)
        => Ok(await Mediator.Send(new GetDriverAttendanceHistoryQuery(from, to, page, pageSize)));

    [Authorize(Policy = AttendanceAuthPolicies.DriverSelf)]
    [HttpPost("attendance/correction-request")]
    public async Task<IActionResult> RequestAttendanceCorrection(
        [FromBody] DriverAttendanceCorrectionRequest request)
        => Ok(await Mediator.Send(new DriverAttendanceCorrectionCommand(
            request.AttendanceDate, request.Notes, request.RequestedStatus)));

    // ── Fuel ─────────────────────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("fuel-receipts")]
    public async Task<IActionResult> GetFuelReceipts([FromQuery] int page = 1, [FromQuery] int pageSize = 30)
        => Ok(await Mediator.Send(new GetDriverFuelReceiptsQuery(page, pageSize)));

    /// <summary>Log liters ordered at the pump; OBD fuel level is verified after leaving the station.</summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("fuel/pump-order")]
    public async Task<IActionResult> SubmitFuelPumpOrder([FromBody] DriverSubmitFuelPumpOrderRequest body)
        => Ok(await Mediator.Send(new DriverSubmitFuelPumpOrderCommand(body)));

    [Authorize(Roles = "Driver")]
    [HttpPost("fuel-receipts")]
    [RequestSizeLimit(12_000_000)]
    public async Task<IActionResult> SubmitFuelReceipt(
        [FromForm] int vehicleId,
        [FromForm] decimal liters,
        [FromForm] decimal pricePerLiter,
        [FromForm] decimal odometerReading,
        [FromForm] string fuelType,
        [FromForm] DateTime? fuelDate,
        [FromForm] string? station,
        IFormFile? receipt)
    {
        if (!TryParseFuelType(fuelType, out var parsedType))
            return BadRequest(ApiResponse<object>.FailResponse("Invalid fuelType. Use Petrol, Diesel, or CNG."));

        DriverFuelReceiptUploadFile? file = null;
        if (receipt is { Length: > 0 })
        {
            file = new DriverFuelReceiptUploadFile(
                receipt.OpenReadStream(), receipt.FileName, receipt.ContentType, receipt.Length);
        }

        return Ok(await Mediator.Send(new DriverSubmitFuelReceiptFormCommand(
            vehicleId, liters, pricePerLiter, odometerReading, parsedType, fuelDate, station, file)));
    }

    /// <summary>Legacy JSON submit without receipt image.</summary>
    [Authorize(Roles = "Driver")]
    [HttpPost("fuel-receipts/json")]
    public async Task<IActionResult> SubmitFuelReceiptJson([FromBody] CreateFuelLogDto fuelLog)
        => Ok(await Mediator.Send(new DriverSubmitFuelReceiptCommand(fuelLog)));

    [Authorize(Roles = "Driver")]
    [HttpPost("fuel-receipts/scan")]
    [RequestSizeLimit(12_000_000)]
    public async Task<IActionResult> ScanFuelReceipt(IFormFile receipt)
    {
        if (receipt is null || receipt.Length <= 0)
            return BadRequest(ApiResponse<object>.FailResponse("Receipt image is required."));

        return Ok(await Mediator.Send(new ScanFuelReceiptOcrCommand(
            new DriverFuelReceiptUploadFile(
                receipt.OpenReadStream(), receipt.FileName, receipt.ContentType, receipt.Length))));
    }

    private static bool TryParseFuelType(string? value, out Domain.Enums.FuelType fuelType)
    {
        fuelType = Domain.Enums.FuelType.Petrol;
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (Enum.TryParse<Domain.Enums.FuelType>(value.Trim(), ignoreCase: true, out fuelType) &&
            Enum.IsDefined(fuelType))
            return true;
        return int.TryParse(value, out var n) && Enum.IsDefined(typeof(Domain.Enums.FuelType), n)
            && (fuelType = (Domain.Enums.FuelType)n) is not 0;
    }

    // ── Earnings ──────────────────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("settlements")]
    public async Task<IActionResult> GetMySettlements([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        => Ok(await Mediator.Send(new GetMyDriverSettlementsQuery(page, pageSize)));

    [Authorize(Roles = "Driver")]
    [HttpGet("earnings")]
    public async Task<IActionResult> GetEarnings([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await Mediator.Send(new GetDriverEarningsQuery(from, to)));

    // ── Wallet & cash-out ─────────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("wallet/policy")]
    public async Task<IActionResult> GetWalletPolicy()
        => Ok(await Mediator.Send(new GetDriverWalletPolicyQuery()));

    [Authorize(Roles = "Driver")]
    [HttpGet("wallet/preview")]
    public async Task<IActionResult> PreviewWalletCashOut([FromQuery] decimal grossAmount)
        => Ok(await Mediator.Send(new PreviewDriverCashOutQuery(grossAmount)));

    [Authorize(Roles = "Driver")]
    [HttpGet("wallet")]
    public async Task<IActionResult> GetMyWallet()
        => Ok(await Mediator.Send(new GetMyDriverWalletQuery()));

    [Authorize(Roles = "Driver")]
    [HttpPut("wallet/payout-details")]
    public async Task<IActionResult> UpdateMyWalletPayoutDetails([FromBody] UpdateDriverWalletPayoutDetailsDto details)
        => Ok(await Mediator.Send(new UpdateMyDriverWalletPayoutDetailsCommand(details)));

    [Authorize(Roles = "Driver")]
    [HttpGet("wallet/ledger")]
    public async Task<IActionResult> GetMyWalletLedger([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        => Ok(await Mediator.Send(new GetDriverWalletLedgerQuery(page, pageSize)));

    [Authorize(Roles = "Driver")]
    [HttpGet("wallet/cash-out-requests")]
    public async Task<IActionResult> GetMyCashOutRequests([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        => Ok(await Mediator.Send(new GetDriverCashOutRequestsQuery(page, pageSize)));

    [Authorize(Roles = "Driver")]
    [HttpPost("wallet/cash-out-requests")]
    public async Task<IActionResult> CreateCashOutRequest([FromBody] CreateDriverCashOutRequestDto body)
        => Ok(await Mediator.Send(new CreateDriverCashOutRequestCommand(body)));

    // ── Notifications (proxy to Notification Center) ─────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("notifications")]
    public async Task<IActionResult> GetNotifications(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30,
        [FromQuery] bool? unreadOnly = null,
        [FromQuery] string? module = null,
        [FromQuery] bool archived = false)
    {
        if (!TryGetCurrentUserId(out var userId) || !TryGetCurrentTenantId(out var tenantId))
            return Unauthorized();

        // Was Channel:"InApp" — but NotificationDecisionEngine only marks ONE row per
        // notification as IsInboxVisible, and when the user has InApp disabled in
        // AlertSettings that row's Channel becomes the next in priority (Push/Sms/Browser).
        // Filtering by Channel="InApp" dropped those rows on mobile while web showed them,
        // producing the "web and mobile disagree about what's in the inbox" bug.
        // Null tells the repository to fall back to AND n.IsInboxVisible = 1, which is the
        // same filter the Angular ERP uses.
        return Ok(await Mediator.Send(new SheikhTravelSystem.Application.Features.Notifications.Queries.GetNotificationsQuery(
            tenantId, userId, page, pageSize, unreadOnly, Channel: null, Module: module, Archived: archived)));
    }

    [Authorize(Roles = "Driver")]
    [HttpGet("notifications/unread-count")]
    public async Task<IActionResult> GetUnreadNotificationCount()
    {
        if (!TryGetCurrentUserId(out var userId) || !TryGetCurrentTenantId(out var tenantId))
            return Unauthorized();

        return Ok(await Mediator.Send(
            new SheikhTravelSystem.Application.Features.Notifications.Queries.GetUnreadNotificationCountQuery(
                tenantId, userId, Channel: "InApp")));
    }

    [Authorize(Roles = "Driver")]
    [HttpPut("notifications/read")]
    public async Task<IActionResult> MarkNotificationsRead([FromBody] List<int>? notificationIds)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        return Ok(await Mediator.Send(
            new SheikhTravelSystem.Application.Features.Notifications.Commands.MarkNotificationsReadCommand(
                userId, notificationIds)));
    }

    [Authorize(Roles = "Driver")]
    [HttpPost("notifications/archive")]
    public async Task<IActionResult> ArchiveNotifications(
        [FromBody] SheikhTravelSystem.Application.Features.Notifications.DTOs.NotificationLifecycleIdsRequest request)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        return Ok(await Mediator.Send(
            new SheikhTravelSystem.Application.Features.Notifications.Commands.ArchiveNotificationsCommand(
                userId, request.Ids ?? [])));
    }

    [Authorize(Roles = "Driver")]
    [HttpPost("notifications/restore")]
    public async Task<IActionResult> RestoreNotifications(
        [FromBody] SheikhTravelSystem.Application.Features.Notifications.DTOs.NotificationLifecycleIdsRequest request)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        return Ok(await Mediator.Send(
            new SheikhTravelSystem.Application.Features.Notifications.Commands.RestoreNotificationsCommand(
                userId, request.Ids ?? [])));
    }

    [Authorize(Roles = "Driver")]
    [HttpDelete("notifications/{id:int}")]
    public async Task<IActionResult> DeleteNotification(int id)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        return Ok(await Mediator.Send(
            new SheikhTravelSystem.Application.Features.Notifications.Commands.DeleteNotificationCommand(userId, id)));
    }

    private bool TryGetCurrentUserId(out int userId)
    {
        var claim = User.FindFirst("userId")?.Value
                    ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(claim, out userId);
    }

    private bool TryGetCurrentTenantId(out int tenantId)
    {
        var claim = User.FindFirst("tenantId")?.Value ?? User.FindFirst("tenant_id")?.Value;
        return int.TryParse(claim, out tenantId);
    }

    // ── Voice commands & offline sync ─────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpPost("voice/commands")]
    public async Task<IActionResult> SubmitVoiceCommand([FromBody] DriverVoiceCommandRequest request)
        => Ok(await Mediator.Send(new SubmitDriverVoiceCommand(
            request.Transcript,
            request.LanguageCode,
            request.Intent,
            request.ClientOpId,
            request.Latitude,
            request.Longitude)));

    [Authorize(Roles = "Driver")]
    [HttpPost("sync/batch")]
    public async Task<IActionResult> SyncBatch([FromBody] DriverSyncBatchRequest request)
    {
        var ops = (request.Operations ?? [])
            .Select(o => new DriverSyncOperationItemDto(o.ClientOpId, o.OpType, o.Payload))
            .ToList();
        return Ok(await Mediator.Send(new DriverSyncBatchCommand(ops)));
    }

    // ── SOS ───────────────────────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpPost("sos")]
    public async Task<IActionResult> SendSos([FromBody] DriverSosRequest? request)
        => Ok(await Mediator.Send(new DriverSosCommand(
            request?.Latitude,
            request?.Longitude,
            request?.Message)));

    [Authorize(Roles = "Driver")]
    [HttpGet("sos/{id:int}/status")]
    public async Task<IActionResult> GetSosStatus(int id)
        => Ok(await Mediator.Send(new GetDriverSosStatusQuery(id)));

    // ── Fatigue detection ─────────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("fatigue/active")]
    public async Task<IActionResult> GetActiveFatiguePrompt()
        => Ok(await Mediator.Send(new GetDriverActiveFatiguePromptQuery()));

    [Authorize(Roles = "Driver")]
    [HttpGet("fatigue/{id:int}/status")]
    public async Task<IActionResult> GetFatigueStatus(int id)
        => Ok(await Mediator.Send(new GetDriverFatigueStatusQuery(id)));

    [Authorize(Roles = "Driver")]
    [HttpPost("fatigue/{id:int}/ack")]
    public async Task<IActionResult> AckFatigue(int id)
        => Ok(await Mediator.Send(new DriverAckFatigueCommand(id)));

    [Authorize(Roles = "Driver")]
    [HttpPost("fatigue/signal")]
    public async Task<IActionResult> SubmitFatigueSignal([FromBody] IngestFatigueSignalRequest body)
        => Ok(await Mediator.Send(new IngestFatigueSignalCommand(body with { Source = string.IsNullOrWhiteSpace(body.Source) ? "mobile_camera_prototype" : body.Source })));

    // ── Timeline ──────────────────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("timeline")]
    public async Task<IActionResult> GetTimeline([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        => Ok(await Mediator.Send(new GetDriverTimelineQuery(page, pageSize)));

    // ── Inspections ───────────────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("inspection/template")]
    public async Task<IActionResult> GetInspectionTemplate()
        => Ok(await Mediator.Send(new GetDriverInspectionTemplateQuery()));

    [Authorize(Roles = "Driver")]
    [HttpGet("inspection/vehicles")]
    public async Task<IActionResult> GetInspectionVehicles()
        => Ok(await Mediator.Send(new GetDriverVehiclesForInspectionQuery()));

    [Authorize(Roles = "Driver")]
    [HttpGet("inspection/history")]
    public async Task<IActionResult> GetInspectionHistory([FromQuery] int page = 1, [FromQuery] int pageSize = 30)
        => Ok(await Mediator.Send(new GetDriverInspectionHistoryQuery(page, pageSize)));

    [Authorize(Roles = "Driver")]
    [HttpPost("inspection")]
    [RequestSizeLimit(40_000_000)]
    public async Task<IActionResult> SubmitInspection(
        [FromForm] int vehicleId,
        [FromForm] int? templateId,
        [FromForm] decimal? odometerReading,
        [FromForm] string? comments,
        [FromForm] string resultsJson,
        [FromForm] string? overallResult,
        List<IFormFile>? photos,
        IFormFile? signature)
    {
        List<InspectionResultItemDto> results;
        try
        {
            results = System.Text.Json.JsonSerializer.Deserialize<List<InspectionResultItemDto>>(
                resultsJson,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? [];
        }
        catch
        {
            return BadRequest(ApiResponse<object>.FailResponse("Invalid resultsJson."));
        }

        var photoFiles = new List<DriverInspectionUploadFile>();
        if (photos is not null)
        {
            foreach (var p in photos)
            {
                if (p.Length <= 0) continue;
                photoFiles.Add(new DriverInspectionUploadFile(
                    p.OpenReadStream(), p.FileName, p.ContentType, p.Length));
            }
        }

        DriverInspectionUploadFile? sig = null;
        if (signature is { Length: > 0 })
        {
            sig = new DriverInspectionUploadFile(
                signature.OpenReadStream(), signature.FileName, signature.ContentType, signature.Length);
        }

        return Ok(await Mediator.Send(new SubmitDriverInspectionCommand(
            vehicleId, templateId, odometerReading, comments, results, overallResult, photoFiles, sig)));
    }

    // ── Documents ─────────────────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("documents")]
    public async Task<IActionResult> GetDocuments()
        => Ok(await Mediator.Send(new GetDriverAppDocumentsQuery()));

    [Authorize(Roles = "Driver")]
    [HttpPost("documents/upload")]
    [RequestSizeLimit(20_000_000)]
    public async Task<IActionResult> UploadDocument(
        [FromForm] string documentType,
        [FromForm] DateTime? expiryDate,
        [FromForm] int? vehicleId,
        IFormFile file)
    {
        if (file is null || file.Length <= 0)
            return BadRequest(ApiResponse<object>.FailResponse("File is required."));

        return Ok(await Mediator.Send(new UploadDriverAppDocumentCommand(
            documentType,
            expiryDate,
            file.OpenReadStream(),
            file.FileName,
            file.ContentType,
            file.Length,
            vehicleId)));
    }

    // ── Device registration / security ───────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpPost("devices/register")]
    public async Task<IActionResult> RegisterDevice([FromBody] RegisterDriverDeviceRequest request)
        => Ok(await Mediator.Send(new RegisterDriverDeviceCommand(request)));

    // ── EV & vehicle documents ────────────────────────────────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("ev/status")]
    public async Task<IActionResult> GetEvStatus()
        => Ok(await Mediator.Send(new GetDriverEvStatusQuery()));

    [Authorize(Roles = "Driver")]
    [HttpGet("vehicle/documents/expiring")]
    public async Task<IActionResult> GetVehicleDocumentExpiries()
        => Ok(await Mediator.Send(new GetDriverVehicleDocumentExpiriesQuery()));

    // ── Maintenance (read-only, driver's primary vehicle) ─────────────────────

    [Authorize(Roles = "Driver")]
    [HttpGet("maintenance/upcoming")]
    public async Task<IActionResult> GetUpcomingMaintenance()
        => Ok(await Mediator.Send(new GetDriverUpcomingMaintenanceQuery()));

    // ── App Version ───────────────────────────────────────────────────────────

    [AllowAnonymous]
    [HttpGet("app-version")]
    public IActionResult GetAppVersion()
        => Ok(new { MinVersion = "1.0.0", LatestVersion = "1.0.0", ForceUpdate = false });
}

public record DriverCollectPaymentRequest(
    decimal AmountReceived,
    string PaymentMethod,
    string? ReferenceNumber,
    string? Notes);

public record SetDriverStatusRequest(string Status);
