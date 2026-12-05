using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.DriverApp.DTOs;
using SheikhTravelSystem.Application.Features.Trips;
using SheikhTravelSystem.Application.Features.Trips.Commands;
using SheikhTravelSystem.Application.Features.Trips.SmartAssignment;
using SheikhTravelSystem.Application.Features.WhatsApp.Automation;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Features.DriverApp.Commands;

/// <summary>
/// Driver-facing lifecycle actions mapped onto ERP <see cref="TripStatus"/>.
/// Accept → Started (driving to pickup)
/// Arrived → AtPickup
/// Onboard → Enroute
/// Complete → Completed
/// Reject → Cancelled
/// </summary>
public enum DriverTripAction
{
    Accept = 1,
    Arrived = 2,
    Onboard = 3,
    Complete = 4,
    Reject = 5
}

/// <summary>What the id in a driver trip action refers to.</summary>
public enum DriverTripIdKind
{
    /// <summary>Older apps: try a trip id first, then a booking id.</summary>
    Unknown = 0,
    Trip = 1,
    Booking = 2
}

/// <param name="Reason">Reject: the reason (required). Complete: optional driver remarks.</param>
public record DriverAdvanceTripCommand(
    int Id, DriverTripAction Action, string? Reason = null, DriverTripIdKind IdKind = DriverTripIdKind.Unknown)
    : IRequest<ApiResponse<bool>>;

public static class DriverTripCodes
{
    public const string OnActiveTrip = "DRIVER_ON_ACTIVE_TRIP";
}

public class DriverAdvanceTripCommandValidator : AbstractValidator<DriverAdvanceTripCommand>
{
    public DriverAdvanceTripCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Action).IsInEnum();
        RuleFor(x => x.Reason)
            .NotEmpty()
            .When(x => x.Action == DriverTripAction.Reject)
            .WithMessage("Rejection reason is required.");
        // Trip status notes are NVARCHAR(500) and carry a "Driver:Complete — " prefix.
        RuleFor(x => x.Reason)
            .MaximumLength(400)
            .WithMessage("Keep the note under 400 characters.");
    }
}

public class DriverAdvanceTripCommandHandler(
    IDriverAppRepository repository,
    IBookingRepository bookingRepository,
    ICurrentUserService currentUser,
    ITenantContext tenantContext,
    IWhatsAppAutomationHooks automationHooks,
    ITripSmartAssignmentService smartAssignment,
    IMediator mediator,
    ILogger<DriverAdvanceTripCommandHandler> logger)
    : IRequestHandler<DriverAdvanceTripCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DriverAdvanceTripCommand request, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue)
            return ApiResponse<bool>.FailResponse("Driver identity required.");

        var tenantId = tenantContext.GetRequiredTenantId();
        var trip = request.IdKind switch
        {
            DriverTripIdKind.Trip => await repository.GetTripRefAsync(request.Id, driverId.Value, tenantId, cancellationToken),
            DriverTripIdKind.Booking => await repository.FindTripByBookingAsync(request.Id, driverId.Value, tenantId, cancellationToken),
            _ => await repository.FindDriverTripAsync(request.Id, driverId.Value, tenantId, cancellationToken)
        };

        if (trip is null && request.IdKind == DriverTripIdKind.Trip)
            return ApiResponse<bool>.FailResponse("Trip not found or not assigned to you.");

        if (trip is null)
        {
            var ownsBooking = await repository.OwnsBookingForTenantAsync(request.Id, driverId.Value, tenantId, cancellationToken);
            if (!ownsBooking)
                return ApiResponse<bool>.FailResponse("Trip not found or not assigned to you.");

            trip = await EnsureOperationalTripForBookingAsync(request.Id, driverId.Value, tenantId, cancellationToken);
            if (trip is null)
                return ApiResponse<bool>.FailResponse("Could not prepare trip for this booking.");
        }

        await repository.EnsureTripVehicleAsync(trip.Id, trip.BookingId, driverId.Value, tenantId, cancellationToken);
        trip = await repository.GetTripRefAsync(trip.Id, driverId.Value, tenantId, cancellationToken) ?? trip;

        await BootstrapTripIfBookingAlreadyStartedAsync(trip, cancellationToken);
        trip = await repository.GetTripRefAsync(trip.Id, driverId.Value, tenantId, cancellationToken) ?? trip;

        return await AdvanceOperationalTripAsync(trip, request, cancellationToken);
    }

    private async Task<ApiResponse<bool>> AdvanceOperationalTripAsync(
        DriverTripRef trip, DriverAdvanceTripCommand request, CancellationToken cancellationToken)
    {
        var current = (TripStatus)trip.Status;
        var started = trip.ActualStart.HasValue;
        var target = MapAction(current, request.Action, started);
        if (target is null)
        {
            if (request.Action == DriverTripAction.Accept &&
                (current is TripStatus.Started or TripStatus.AtPickup or TripStatus.Enroute
                 || (current == TripStatus.Delayed && started)))
                return ApiResponse<bool>.SuccessResponse(true, "Trip is already accepted.");

            if (request.Action == DriverTripAction.Arrived &&
                current is TripStatus.AtPickup or TripStatus.Enroute)
                return ApiResponse<bool>.SuccessResponse(true, "Already marked arrived at pickup.");

            if (request.Action == DriverTripAction.Onboard && current == TripStatus.Enroute)
                return ApiResponse<bool>.SuccessResponse(true, "Passenger already onboard.");

            if (request.Action == DriverTripAction.Complete && current == TripStatus.Completed)
                return ApiResponse<bool>.SuccessResponse(true, "Trip is already completed.");

            if (request.Action == DriverTripAction.Reject && current == TripStatus.Cancelled)
                return ApiResponse<bool>.SuccessResponse(true, "Trip is already cancelled.");

            return ApiResponse<bool>.FailResponse(
                $"Action {request.Action} is not allowed from status {DriverTripLabels.Name(current)}.");
        }

        if (!TripLifecycle.CanTransition(current, target.Value))
            return ApiResponse<bool>.FailResponse(
                $"Cannot transition from {DriverTripLabels.Name(current)} to {DriverTripLabels.Name(target.Value)}.");

        if (request.Action == DriverTripAction.Accept)
        {
            // One trip at a time: finish the trip in progress before taking another.
            var active = await repository.FindOtherActiveTripAsync(
                currentUser.DriverId!.Value, tenantContext.GetRequiredTenantId(), trip.Id, cancellationToken);
            if (active is not null)
                return ApiResponse<bool>.FailResponse(
                    "You are already on another trip. Complete it before accepting a new one.",
                    code: DriverTripCodes.OnActiveTrip);
        }

        if (request.Action == DriverTripAction.Reject)
        {
            var driverId = currentUser.DriverId!.Value;
            if (await smartAssignment.TryReassignAfterDriverRejectAsync(trip.Id, driverId, request.Reason, cancellationToken))
                return ApiResponse<bool>.SuccessResponse(true, "Assignment declined. Next driver has been notified.");
        }

        var result = await mediator.Send(
            new UpdateTripStatusCommand(
                trip.Id, target.Value, Note: StatusNote(request),
                CancellationReason: request.Action == DriverTripAction.Reject ? request.Reason : null),
            cancellationToken);

        if (!result.Success)
            return result;

        await SyncLinkedBookingAsync(trip.BookingId, target.Value, request.Reason, cancellationToken);

        try
        {
            var tenantId = tenantContext.GetRequiredTenantId();
            await automationHooks.OnTripStatusChangedAsync(
                tenantId, trip.Id, trip.BookingId, target.Value, cancellationToken);
        }
        catch
        {
            // Non-fatal
        }

        return ApiResponse<bool>.SuccessResponse(true, $"Trip updated to {DriverTripLabels.Name(target.Value)}.");
    }

    private async Task<DriverTripRef?> EnsureOperationalTripForBookingAsync(
        int bookingId, int driverId, int tenantId, CancellationToken cancellationToken)
    {
        var existing = await repository.FindTripByBookingAsync(bookingId, driverId, tenantId, cancellationToken);
        if (existing is not null)
            return existing;

        var create = await mediator.Send(new CreateTripFromBookingCommand(bookingId), cancellationToken);
        if (!create.Success || create.Data <= 0)
            return null;

        return await repository.GetTripRefAsync(create.Data, driverId, tenantId, cancellationToken);
    }

    private async Task BootstrapTripIfBookingAlreadyStartedAsync(DriverTripRef trip, CancellationToken cancellationToken)
    {
        if (!trip.BookingId.HasValue) return;
        var tenantId = tenantContext.GetRequiredTenantId();
        var bookingStatus = await repository.GetBookingStatusAsync(trip.BookingId.Value, tenantId, cancellationToken);
        if (bookingStatus != (int)BookingStatus.Started) return;
        var current = (TripStatus)trip.Status;
        if (current >= TripStatus.Started) return;
        await mediator.Send(new UpdateTripStatusCommand(trip.Id, TripStatus.Started, Note: "Driver:Bootstrap"), cancellationToken);
    }

    private async Task SyncLinkedBookingAsync(int? bookingId, TripStatus tripStatus, string? reason, CancellationToken cancellationToken)
    {
        if (!bookingId.HasValue) return;
        var bookingStatus = tripStatus switch
        {
            TripStatus.Started or TripStatus.AtPickup or TripStatus.Enroute or TripStatus.Delayed
                => BookingStatus.Started,
            TripStatus.Completed => BookingStatus.Completed,
            TripStatus.Cancelled or TripStatus.Failed => BookingStatus.Cancelled,
            _ => (BookingStatus?)null
        };
        if (bookingStatus is null) return;

        try
        {
            // Tenant filter + booking state machine + driver/vehicle sync live in BookingRepository.
            var sync = await bookingRepository.UpdateStatusAsync(
                bookingId.Value, bookingStatus.Value, reason, cancellationToken);
            if (!sync.Success)
                logger.LogWarning(
                    "Driver trip sync skipped booking {BookingId}: {Error}",
                    bookingId.Value, sync.ErrorMessage);
        }
        catch (NotFoundException ex)
        {
            logger.LogWarning(ex, "Driver trip sync: booking {BookingId} not found for current tenant", bookingId.Value);
        }
    }

    private static string StatusNote(DriverAdvanceTripCommand request)
    {
        var note = $"Driver:{request.Action}";
        if (request.Action == DriverTripAction.Complete && !string.IsNullOrWhiteSpace(request.Reason))
            note += " — " + request.Reason.Trim();
        return note;
    }

    /// <summary>
    /// Driver action → target status. A Delayed trip is either not yet accepted (no ActualStart:
    /// Accept/Reject only) or already under way (ActualStart set: Arrived/Onboard/Complete only),
    /// so a driver can never cancel a trip in progress by "rejecting" it.
    /// </summary>
    internal static TripStatus? MapAction(TripStatus current, DriverTripAction action, bool started)
    {
        var notYetAccepted = current is TripStatus.Scheduled or TripStatus.DriverAssigned or TripStatus.VehicleAssigned
            || (current == TripStatus.Delayed && !started);
        var delayedUnderWay = current == TripStatus.Delayed && started;
        return action switch
        {
            DriverTripAction.Accept when notYetAccepted => TripStatus.Started,
            DriverTripAction.Reject when notYetAccepted => TripStatus.Cancelled,
            DriverTripAction.Arrived when current is TripStatus.Started || delayedUnderWay
                => TripStatus.AtPickup,
            DriverTripAction.Onboard when current is TripStatus.AtPickup or TripStatus.Started || delayedUnderWay
                => TripStatus.Enroute,
            DriverTripAction.Complete when current is TripStatus.Enroute or TripStatus.Started || delayedUnderWay
                => TripStatus.Completed,
            _ => null
        };
    }
}

internal static class DriverTripLabels
{
    public static string Name(TripStatus status) => status switch
    {
        TripStatus.Draft => "Draft",
        TripStatus.Scheduled => "Scheduled",
        TripStatus.DriverAssigned => "Assigned",
        TripStatus.VehicleAssigned => "Assigned",
        TripStatus.Started => "Driving to pickup",
        TripStatus.AtPickup => "Arrived at pickup",
        TripStatus.Enroute => "Enroute",
        TripStatus.Delayed => "Delayed",
        TripStatus.Completed => "Completed",
        TripStatus.Cancelled => "Cancelled",
        TripStatus.Failed => "Failed",
        _ => status.ToString()
    };

    public static IReadOnlyList<string> NextActions(TripStatus status, bool started = false) => status switch
    {
        // Reject only before acceptance. After Started, drivers use Arrived → Onboard → Complete.
        TripStatus.Scheduled or TripStatus.DriverAssigned or TripStatus.VehicleAssigned
            => ["Accept", "Reject"],
        TripStatus.Started => ["Arrived", "Onboard"],
        TripStatus.AtPickup => ["Onboard"],
        TripStatus.Enroute => ["Complete"],
        // Delayed before acceptance behaves like Assigned; once under way, like Started.
        TripStatus.Delayed when started => ["Arrived", "Onboard", "Complete"],
        TripStatus.Delayed => ["Accept", "Reject"],
        _ => []
    };

    public static IReadOnlyList<string> NextActionsFromBooking(BookingStatus status) => status switch
    {
        BookingStatus.Confirmed => ["Accept", "Reject"],
        // Booking already started — no Reject (mirrors post-accept trip lifecycle).
        BookingStatus.Started => ["Arrived", "Onboard", "Complete"],
        _ => []
    };
}
