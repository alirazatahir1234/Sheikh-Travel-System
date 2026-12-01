using FluentValidation;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Auth.Commands;
using SheikhTravelSystem.Application.Features.Bookings.Commands;
using SheikhTravelSystem.Application.Features.DriverApp.DTOs;
using SheikhTravelSystem.Application.Features.FuelLogs.Commands;
using SheikhTravelSystem.Application.Features.FuelLogs.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Commands;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;
using System.Security.Cryptography;

namespace SheikhTravelSystem.Application.Features.DriverApp.Commands;

public record DriverLoginCommand(string Phone, string Password) : IRequest<ApiResponse<DriverAuthResultDto>>;

public class DriverLoginCommandValidator : AbstractValidator<DriverLoginCommand>
{
    public DriverLoginCommandValidator()
    {
        RuleFor(x => x.Phone).NotEmpty();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public class DriverLoginCommandHandler(
    IDriverAppRepository repository,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService,
    IAuthSessionService authSessions,
    ITenantContext tenantContext)
    : IRequestHandler<DriverLoginCommand, ApiResponse<DriverAuthResultDto>>
{
    public async Task<ApiResponse<DriverAuthResultDto>> Handle(DriverLoginCommand request, CancellationToken cancellationToken)
    {
        // Anonymous driver login needs a resolved tenant (X-Tenant-Slug). Without it
        // GetRequiredTenantId throws → opaque 500; fail clearly instead.
        if (tenantContext.TenantId is not int tenantId)
        {
            return ApiResponse<DriverAuthResultDto>.FailResponse(
                "Company is required for driver login. Update the app or contact support.");
        }

        var row = await repository.GetDriverLoginByPhoneAsync(request.Phone, tenantId, cancellationToken);

        if (row is null || !passwordHasher.Verify(request.Password, row.PasswordHash))
            return ApiResponse<DriverAuthResultDto>.FailResponse("Invalid phone or password.");

        var refreshToken = jwtTokenService.GenerateRefreshToken();
        var refreshExpiry = DateTime.UtcNow.AddDays(30);
        // Tenant-wide AuthSessions cap (web + driver share; 0 = unlimited).
        var session = await authSessions.CreateSessionAsync(
            row.TenantId,
            row.UserId,
            refreshToken,
            refreshExpiry,
            AuthSessionLimits.ClientKindDriver,
            cancellationToken);
        if (session.LimitReached)
        {
            return ApiResponse<DriverAuthResultDto>.FailResponse(
                AuthSessionLimits.LimitReachedMessage,
                code: AuthSessionLimits.LimitReachedCode);
        }

        var accessToken = jwtTokenService.GenerateDriverAccessToken(
            row.DriverId, row.UserId, row.TenantId, row.FullName, row.Phone, session.SessionId);

        return ApiResponse<DriverAuthResultDto>.SuccessResponse(
            new DriverAuthResultDto(accessToken, refreshToken, row.DriverId, row.FullName, row.Phone),
            "Login successful.");
    }
}

public record DriverForgotPasswordCommand(string Phone) : IRequest<ApiResponse<object>>;

public class DriverForgotPasswordCommandValidator : AbstractValidator<DriverForgotPasswordCommand>
{
    public DriverForgotPasswordCommandValidator()
    {
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(30);
    }
}

/// <summary>
/// Phone-based driver password reset. Reuses Users password-reset token columns;
/// always returns a generic success message (no account enumeration).
/// </summary>
public class DriverForgotPasswordCommandHandler(
    IDriverAppRepository driverRepository,
    IAuthRepository authRepository,
    ITenantContext tenantContext,
    IEnumerable<INotificationChannelSender> channelSenders,
    IConfiguration configuration,
    ILogger<DriverForgotPasswordCommandHandler> logger)
    : IRequestHandler<DriverForgotPasswordCommand, ApiResponse<object>>
{
    public async Task<ApiResponse<object>> Handle(DriverForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        const string okMessage = "If a driver account exists for that phone, a reset code has been sent.";

        if (tenantContext.TenantId is not int tenantId)
            return ApiResponse<object>.SuccessResponse(new { }, okMessage);

        var row = await driverRepository.GetDriverLoginByPhoneAsync(request.Phone, tenantId, cancellationToken);
        if (row is null)
            return ApiResponse<object>.SuccessResponse(new { }, okMessage);

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
        var tokenHash = ForgotPasswordCommandHandler.Sha256(token);
        var expiry = DateTime.UtcNow.AddHours(2);
        await authRepository.SetPasswordResetTokenAsync(row.UserId, tokenHash, expiry, cancellationToken);

        var sms = channelSenders.FirstOrDefault(s =>
            string.Equals(s.Channel, NotificationChannels.Sms, StringComparison.OrdinalIgnoreCase));
        if (sms is not null)
        {
            var body = $"SheikhGo Fleet reset code: {token}. Expires in 2 hours.";
            var result = await sms.SendAsync(
                new ChannelSendRequest(0, row.UserId, row.TenantId, "Password reset", body, NotificationChannels.Sms, Phone: row.Phone),
                cancellationToken);
            if (!result.Success)
                logger.LogWarning("Driver password reset SMS failed for user {UserId}: {Detail}", row.UserId, result.Response);
        }
        else
        {
            logger.LogWarning("Driver password reset requested but SMS channel is unavailable for user {UserId}", row.UserId);
        }

        var devMode = configuration.GetValue("PortalAuth:DevMode", false);
        object payload = devMode ? new { debugToken = token } : new { };
        return ApiResponse<object>.SuccessResponse(payload, okMessage);
    }
}

public record DriverResetPasswordCommand(string Token, string NewPassword) : IRequest<ApiResponse<object>>;

public class DriverResetPasswordCommandValidator : AbstractValidator<DriverResetPasswordCommand>
{
    public DriverResetPasswordCommandValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(6);
    }
}

public class DriverResetPasswordCommandHandler(ISender mediator)
    : IRequestHandler<DriverResetPasswordCommand, ApiResponse<object>>
{
    public Task<ApiResponse<object>> Handle(DriverResetPasswordCommand request, CancellationToken cancellationToken)
        => mediator.Send(new ResetPasswordWithTokenCommand(request.Token, request.NewPassword), cancellationToken);
}

public record DriverStartTripCommand(int BookingId) : IRequest<ApiResponse<bool>>;
public record DriverCompleteTripCommand(int BookingId) : IRequest<ApiResponse<bool>>;
public record DriverRejectTripCommand(int BookingId, string Reason) : IRequest<ApiResponse<bool>>;

public class DriverStartTripCommandHandler(
    IDriverAppRepository repository,
    ICurrentUserService currentUser,
    ITenantContext tenantContext,
    IMediator mediator)
    : IRequestHandler<DriverStartTripCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DriverStartTripCommand request, CancellationToken cancellationToken)
    {
        if (!await OwnsBookingAsync(request.BookingId, cancellationToken))
            return ApiResponse<bool>.FailResponse("Trip not found or not assigned to you.");
        return await mediator.Send(new UpdateBookingStatusCommand(request.BookingId, BookingStatus.Started), cancellationToken);
    }

    private async Task<bool> OwnsBookingAsync(int bookingId, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue) return false;
        return await repository.OwnsBookingAsync(
            bookingId, driverId.Value, tenantContext.GetRequiredTenantId(), cancellationToken);
    }
}

public class DriverCompleteTripCommandHandler(
    IDriverAppRepository repository,
    ICurrentUserService currentUser,
    ITenantContext tenantContext,
    IMediator mediator)
    : IRequestHandler<DriverCompleteTripCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DriverCompleteTripCommand request, CancellationToken cancellationToken)
    {
        if (!await OwnsBookingAsync(request.BookingId, cancellationToken))
            return ApiResponse<bool>.FailResponse("Trip not found or not assigned to you.");
        return await mediator.Send(new UpdateBookingStatusCommand(request.BookingId, BookingStatus.Completed), cancellationToken);
    }

    private async Task<bool> OwnsBookingAsync(int bookingId, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue) return false;
        return await repository.OwnsBookingAsync(
            bookingId, driverId.Value, tenantContext.GetRequiredTenantId(), cancellationToken);
    }
}

public class DriverRejectTripCommandHandler(
    IDriverAppRepository repository,
    ICurrentUserService currentUser,
    ITenantContext tenantContext,
    IMediator mediator)
    : IRequestHandler<DriverRejectTripCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DriverRejectTripCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return ApiResponse<bool>.FailResponse("Rejection reason is required.");
        if (!await OwnsBookingAsync(request.BookingId, cancellationToken))
            return ApiResponse<bool>.FailResponse("Trip not found or not assigned to you.");
        return await mediator.Send(
            new UpdateBookingStatusCommand(request.BookingId, BookingStatus.Cancelled, request.Reason.Trim()),
            cancellationToken);
    }

    private async Task<bool> OwnsBookingAsync(int bookingId, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue) return false;
        return await repository.OwnsBookingAsync(
            bookingId, driverId.Value, tenantContext.GetRequiredTenantId(), cancellationToken);
    }
}

public record DriverPostLocationCommand(DriverLocationDto Location) : IRequest<ApiResponse<bool>>;

public class DriverPostLocationCommandHandler(
    IDriverAppRepository repository,
    ICurrentUserService currentUser,
    ITenantContext tenantContext,
    IMediator mediator)
    : IRequestHandler<DriverPostLocationCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DriverPostLocationCommand request, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue)
            return ApiResponse<bool>.FailResponse("Driver identity required.");

        var tenantId = tenantContext.GetRequiredTenantId();
        var loc = request.Location;
        var now = DateTime.UtcNow;

        // A fix time outside the accepted window used to be stamped with the
        // upload time, which put old backlog at "now" on the map. Refuse it.
        var fixTime = ClientReportedTime.Resolve(
            loc.RecordedAtUtc, now, ClientReportedTime.MaxGpsBacklogAge);
        if (loc.RecordedAtUtc is not null && fixTime is null)
            return ApiResponse<bool>.FailResponse(
                "GPS fix time is too old or in the future.", code: DriverLocationCodes.FixTimeOutOfRange);

        // Link backlog to the trip that was running when the point was
        // recorded, not to whatever trip is active at upload time.
        var isBacklog = fixTime is { } ft && now - ft > DriverLocationCodes.LiveWindow;
        var active = isBacklog
            ? await repository.GetTripVehicleAtAsync(driverId.Value, tenantId, fixTime!.Value, cancellationToken)
            : await repository.GetActiveTripVehicleAsync(driverId.Value, tenantId, cancellationToken)
              ?? await repository.GetActiveBookingVehicleAsync(driverId.Value, tenantId, cancellationToken);

        if (active is null)
            return ApiResponse<bool>.FailResponse(
                isBacklog ? "No trip was running when this point was recorded." : "No active started trip with a vehicle.",
                code: DriverLocationCodes.NoTrip);

        var heading = loc.Heading is >= 0 and < 360 ? loc.Heading : null;
        var dto = new IngestPositionDto(
            active.Value.VehicleId, driverId.Value, active.Value.BookingId, null,
            loc.Latitude, loc.Longitude, loc.Speed, heading, null, true);

        // Only the fix time is forwarded: the Traccar quality rules (zero
        // accuracy, LBS, outdated) are tuned for hardware trackers, and the app
        // already drops fixes worse than 50 m before sending.
        var source = fixTime is null
            ? null
            : new PositionIngestSourceContext(FixTimeUtc: fixTime);

        return await mediator.Send(new IngestPositionCommand(dto, source), cancellationToken);
    }
}

/// <summary>
/// Bounds a time reported by the mobile app (GPS fix time, offline check-in
/// time). Accepted when no older than <c>maxAge</c> and no more than
/// <see cref="MaxFutureSkew"/> ahead of the server clock (then clamped to now).
/// Anything else returns null so callers fall back to receive time.
/// </summary>
public static class DriverLocationCodes
{
    public const string FixTimeOutOfRange = "GPS_FIX_TIME_OUT_OF_RANGE";
    public const string NoTrip = "GPS_NO_TRIP";

    /// <summary>Fixes newer than this are live; older ones are backlog.</summary>
    public static readonly TimeSpan LiveWindow = TimeSpan.FromMinutes(2);
}

public static class ClientReportedTime
{
    public static readonly TimeSpan MaxGpsFixAge = TimeSpan.FromHours(24);

    /// <summary>
    /// Phone GPS backlog kept offline (queue holds up to 20k points) is accepted
    /// with its real fix time for this long.
    /// </summary>
    public static readonly TimeSpan MaxGpsBacklogAge = TimeSpan.FromDays(7);
    public static readonly TimeSpan MaxAttendanceAge = TimeSpan.FromHours(36);
    public static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(2);

    public static DateTime? Resolve(DateTime? reported, DateTime utcNow, TimeSpan maxAge)
    {
        if (reported is null) return null;
        var value = reported.Value.Kind switch
        {
            DateTimeKind.Local => reported.Value.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(reported.Value, DateTimeKind.Utc),
            _ => reported.Value,
        };
        if (value < utcNow - maxAge) return null;
        if (value > utcNow + MaxFutureSkew) return null;
        return value > utcNow ? utcNow : value;
    }
}

public record DriverSubmitFuelReceiptCommand(CreateFuelLogDto FuelLog) : IRequest<ApiResponse<int>>;

public class DriverSubmitFuelReceiptCommandHandler(IMediator mediator)
    : IRequestHandler<DriverSubmitFuelReceiptCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(DriverSubmitFuelReceiptCommand request, CancellationToken cancellationToken)
        => await mediator.Send(new CreateFuelLogCommand(request.FuelLog), cancellationToken);
}

/// <param name="OccurredAtUtc">When the driver tapped check-in/out on the phone.
/// Sent by the offline outbox so a check-in replayed hours later keeps its real
/// time; bounded by <see cref="ClientReportedTime"/>.</param>
public record DriverCheckInCommand(double? Latitude, double? Longitude, DateTime? OccurredAtUtc = null)
    : IRequest<ApiResponse<bool>>;
public record DriverCheckOutCommand(double? Latitude, double? Longitude, DateTime? OccurredAtUtc = null)
    : IRequest<ApiResponse<bool>>;

public class DriverCheckInCommandHandler(
    IDriverAppRepository repository,
    ICurrentUserService currentUser,
    ITenantContext tenantContext)
    : IRequestHandler<DriverCheckInCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DriverCheckInCommand request, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue) return ApiResponse<bool>.FailResponse("Driver identity required.");

        var now = ClientReportedTime.Resolve(
                      request.OccurredAtUtc, DateTime.UtcNow, ClientReportedTime.MaxAttendanceAge)
                  ?? DateTime.UtcNow;
        var tenantId = tenantContext.GetRequiredTenantId();
        var state = await repository.GetTodayAttendanceStateAsync(
            driverId.Value, tenantId, now.Date, cancellationToken);
        if (state.HasOpenCheckIn)
            return ApiResponse<bool>.FailResponse("Already checked in for today.", code: "ATTENDANCE_DUPLICATE_CHECKIN");

        var updated = await repository.UpdateCheckInAsync(
            driverId.Value, tenantId, now.Date, now, request.Latitude, request.Longitude, cancellationToken);
        if (updated == 0)
            await repository.InsertCheckInAsync(
                driverId.Value, tenantId, now.Date, now, request.Latitude, request.Longitude, cancellationToken);

        return ApiResponse<bool>.SuccessResponse(true, "Checked in successfully.");
    }
}

public class DriverCheckOutCommandHandler(
    IDriverAppRepository repository,
    ICurrentUserService currentUser,
    ITenantContext tenantContext)
    : IRequestHandler<DriverCheckOutCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DriverCheckOutCommand request, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue) return ApiResponse<bool>.FailResponse("Driver identity required.");

        var now = ClientReportedTime.Resolve(
                      request.OccurredAtUtc, DateTime.UtcNow, ClientReportedTime.MaxAttendanceAge)
                  ?? DateTime.UtcNow;
        var tenantId = tenantContext.GetRequiredTenantId();
        var state = await repository.GetTodayAttendanceStateAsync(
            driverId.Value, tenantId, now.Date, cancellationToken);
        if (!state.HasOpenCheckIn)
            return ApiResponse<bool>.FailResponse("Check in before checking out.", code: "ATTENDANCE_CHECKOUT_WITHOUT_CHECKIN");

        var updated = await repository.UpdateCheckOutAsync(
            driverId.Value, tenantId, now.Date, now, request.Latitude, request.Longitude, cancellationToken);
        if (updated == 0)
            return ApiResponse<bool>.FailResponse("Check in before checking out.", code: "ATTENDANCE_CHECKOUT_WITHOUT_CHECKIN");

        return ApiResponse<bool>.SuccessResponse(true, "Checked out successfully.");
    }
}

public record DriverAttendanceCorrectionCommand(DateTime AttendanceDate, string Notes, string? RequestedStatus)
    : IRequest<ApiResponse<bool>>;

public class DriverAttendanceCorrectionCommandValidator : AbstractValidator<DriverAttendanceCorrectionCommand>
{
    public DriverAttendanceCorrectionCommandValidator()
    {
        RuleFor(x => x.AttendanceDate).NotEmpty();
        RuleFor(x => x.Notes).NotEmpty().MaximumLength(500);
        RuleFor(x => x.RequestedStatus).MaximumLength(40).When(x => !string.IsNullOrWhiteSpace(x.RequestedStatus));
    }
}

public class DriverAttendanceCorrectionCommandHandler(
    IDriverAppRepository repository,
    ICurrentUserService currentUser,
    ITenantContext tenantContext)
    : IRequestHandler<DriverAttendanceCorrectionCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(
        DriverAttendanceCorrectionCommand request, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue) return ApiResponse<bool>.FailResponse("Driver identity required.");

        var now = DateTime.UtcNow;
        await repository.InsertCorrectionRequestAsync(
            driverId.Value,
            tenantContext.GetRequiredTenantId(),
            request.AttendanceDate,
            request.Notes,
            request.RequestedStatus,
            now,
            cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true, "Correction request submitted.");
    }
}

public record DriverPostLocationBatchCommand(List<DriverLocationDto> Positions)
    : IRequest<ApiResponse<DriverLocationBatchResultDto>>;

public class DriverPostLocationBatchCommandHandler(IMediator mediator)
    : IRequestHandler<DriverPostLocationBatchCommand, ApiResponse<DriverLocationBatchResultDto>>
{
    public async Task<ApiResponse<DriverLocationBatchResultDto>> Handle(
        DriverPostLocationBatchCommand request, CancellationToken cancellationToken)
    {
        // Oldest first, so the live position ends on the newest point.
        var ordered = request.Positions
            .Select((p, i) => (Position: p, Index: i))
            .OrderBy(x => x.Position.RecordedAtUtc ?? DateTime.MaxValue)
            .ToList();

        var accepted = 0;
        var rejected = new List<DriverLocationRejectionDto>();
        foreach (var (pos, index) in ordered)
        {
            // An exception (e.g. database down) fails the whole request so the
            // phone keeps the batch and retries; a refusal is per point.
            var result = await mediator.Send(new DriverPostLocationCommand(pos), cancellationToken);
            if (result.Success) accepted++;
            else rejected.Add(new DriverLocationRejectionDto(index, result.Code, result.Message));
        }

        return ApiResponse<DriverLocationBatchResultDto>.SuccessResponse(
            new DriverLocationBatchResultDto(accepted, rejected),
            $"{accepted} positions ingested, {rejected.Count} refused.");
    }
}

public record DriverSosCommand(double? Latitude, double? Longitude, string? Message)
    : IRequest<ApiResponse<DriverSosResultDto>>;

public class DriverSosCommandValidator : AbstractValidator<DriverSosCommand>
{
    public DriverSosCommandValidator()
    {
        RuleFor(x => x.Message).MaximumLength(500);
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90).When(x => x.Latitude.HasValue);
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180).When(x => x.Longitude.HasValue);
    }
}

public class DriverSosCommandHandler(
    IDriverAppRepository repository,
    ISosDispatchRepository sosRepository,
    ISosAutoDispatchService sosAutoDispatch,
    ICurrentUserService currentUser,
    ITenantContext tenantContext,
    ILocationBroadcastService broadcaster,
    INotificationDecisionEngine decisionEngine)
    : IRequestHandler<DriverSosCommand, ApiResponse<DriverSosResultDto>>
{
    public async Task<ApiResponse<DriverSosResultDto>> Handle(DriverSosCommand request, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue)
            return ApiResponse<DriverSosResultDto>.FailResponse("Driver identity required.");

        var tenantId = tenantContext.GetRequiredTenantId();
        var driver = await repository.GetDriverNamePhoneAsync(driverId.Value, tenantId, cancellationToken);
        if (driver is null || driver.Value.FullName is null)
            return ApiResponse<DriverSosResultDto>.FailResponse("Driver not found.");

        var active = await repository.GetStartedBookingForSosAsync(driverId.Value, tenantId, cancellationToken);
        var vehicleId = active.VehicleId;
        var bookingId = active.BookingId;
        var createdAt = DateTime.UtcNow;
        var message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim();

        var plan = await sosAutoDispatch.BuildPlanAsync(
            tenantId, driverId.Value, vehicleId, request.Latitude, request.Longitude,
            driver.Value.FullName, cancellationToken);

        var id = await sosRepository.InsertSosAlertWithDispatchAsync(
            tenantId, driverId.Value, vehicleId, bookingId,
            request.Latitude, request.Longitude, message, plan, createdAt, cancellationToken);

        if (vehicleId.HasValue && request.Latitude.HasValue && request.Longitude.HasValue)
        {
            await broadcaster.BroadcastSosAlertAsync(
                vehicleId.Value, request.Latitude.Value, request.Longitude.Value, createdAt, cancellationToken);
        }

        var loc = request.Latitude.HasValue && request.Longitude.HasValue
            ? $" at {request.Latitude:F5},{request.Longitude:F5}" : "";
        var speedPart = plan.SpeedKmh is decimal sp ? $" Speed {sp:F0} km/h." : "";
        var routePart = plan.LastRouteSummary is not null ? $" {plan.LastRouteSummary}." : "";
        var title = $"SOS — {driver.Value.FullName}";
        var opsMessage =
            $"Driver {driver.Value.FullName} ({driver.Value.Phone}) triggered SOS{loc}.{speedPart}{routePart} " +
            $"Region {plan.RegionCode}. Mode: {plan.DispatchMode}." +
            (plan.AssignedTeamName is not null ? $" Team: {plan.AssignedTeamName} (~{plan.DistanceKm} km, ETA {plan.EtaMinutes} min)." : "");

        await decisionEngine.DispatchIfAllowedAsync(new NotificationDecisionRequest(
            "sos", title, opsMessage, NotificationType.Sos, ReferenceId: id, TenantId: tenantId,
            SuggestedPriority: 4,
            RequestedChannels: [NotificationChannels.InApp, NotificationChannels.Sms, NotificationChannels.Push],
            Broadcast: false), cancellationToken);

        if (plan.AssignedResponderUserId is int responderUserId)
        {
            await decisionEngine.DispatchIfAllowedAsync(new NotificationDecisionRequest(
                "sos_team_dispatch",
                "SOS — respond now",
                $"{driver.Value.FullName} needs help{loc}. You were auto-assigned (~{plan.DistanceKm} km, ETA ~{plan.EtaMinutes} min).",
                NotificationType.Sos,
                ReferenceId: id,
                TenantId: tenantId,
                TargetUserId: responderUserId,
                SuggestedPriority: 4,
                RequestedChannels: [NotificationChannels.InApp, NotificationChannels.Push, NotificationChannels.Sms]),
                cancellationToken);
        }

        var dto = new DriverSosResultDto(
            id,
            createdAt,
            "Open",
            plan.ConfirmationMessage,
            plan.DispatchMode,
            plan.AssignedTeamName,
            plan.EtaMinutes,
            plan.SpeedKmh,
            plan.LastRouteSummary);

        return ApiResponse<DriverSosResultDto>.SuccessResponse(dto, plan.ConfirmationMessage ?? "SOS alert sent.");
    }
}
