using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using SheikhTravelSystem.Domain.Enums;
using static SheikhTravelSystem.Application.Features.Vehicles.VehicleDescriptiveTextRules;

namespace SheikhTravelSystem.Application.Features.Vehicles.Commands;

public record UpdateVehicleCommand(int Id, UpdateVehicleDto Vehicle) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "Vehicle";
    public int? AuditEntityId => Id;
}

public class UpdateVehicleCommandValidator : AbstractValidator<UpdateVehicleCommand>
{
    public UpdateVehicleCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Vehicle.Year)
            .Must(VehicleYearRule.IsValid)
            .When(x => x.Vehicle.Year.HasValue)
            .WithMessage(VehicleYearRule.Message);
        RuleFor(x => x.Vehicle.SeatingCapacity).LessThanOrEqualTo(100);
        RuleFor(x => x.Vehicle.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Vehicle.RegistrationNumber)
            .NotEmpty()
            .MaximumLength(20)
            .When(x => x.Vehicle.Status != VehicleStatus.Draft);
        RuleFor(x => x.Vehicle.RegistrationNumber)
            .MaximumLength(20)
            .When(x => x.Vehicle.Status == VehicleStatus.Draft);
        RuleFor(x => x.Vehicle.FuelAverage).GreaterThan(0);
        RuleFor(x => x.Vehicle.SeatingCapacity).GreaterThan(0);

        RuleFor(x => x.Vehicle.Name)
            .Must(IsValid)
            .When(x => !string.IsNullOrWhiteSpace(x.Vehicle.Name))
            .WithMessage("Vehicle name must be descriptive text, not numbers only.");
        RuleFor(x => x.Vehicle.Make)
            .Must(IsValid)
            .When(x => !string.IsNullOrWhiteSpace(x.Vehicle.Make))
            .WithMessage("Make must be a valid manufacturer name.");
        RuleFor(x => x.Vehicle.Model)
            .Must(IsValid)
            .When(x => !string.IsNullOrWhiteSpace(x.Vehicle.Model))
            .WithMessage("Model must be a valid model name.");
        RuleFor(x => x.Vehicle.Color)
            .Must(IsValid)
            .When(x => !string.IsNullOrWhiteSpace(x.Vehicle.Color))
            .WithMessage("Color must be a valid color name.");
    }
}

public class UpdateVehicleCommandHandler(
    IVehicleRepository vehicleRepository,
    IUserRepository userRepository,
    IPlatformScope platformScope,
    IGpsSimAlertService simAlertService,
    ICurrentUserService currentUser,
    IAuditService audit,
    ILogger<UpdateVehicleCommandHandler> logger)
    : IRequestHandler<UpdateVehicleCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateVehicleCommand request, CancellationToken cancellationToken)
    {
        var dto = request.Vehicle with
        {
            RegistrationNumber = PlateNumberNormalizer.Normalize(request.Vehicle.RegistrationNumber)
        };

        var currentTenantId = await vehicleRepository.GetTenantIdAsync(request.Id, cancellationToken);
        if (!currentTenantId.HasValue)
            throw new NotFoundException("Vehicle", request.Id);

        platformScope.EnsureTenantAccess(currentTenantId.Value);

        var targetTenantId = ResolveTargetTenantId(currentTenantId.Value, dto.CompanyId);
        if (targetTenantId != currentTenantId.Value)
            platformScope.EnsureTenantAccess(targetTenantId);

        await userRepository.EnsureOrgBelongsToTenantAsync(
            targetTenantId, dto.BranchId, dto.DepartmentId, cancellationToken);

        // Tenant transfer: clear tracker SOS/CENTER slots in the OLD tenant before
        // the vehicle moves, so the old owner's numbers stop receiving firmware SMS
        // from this vehicle. Non-blocking — a Traccar outage must not block the move.
        if (targetTenantId != currentTenantId.Value)
            await ClearOldTenantTrackersAsync(request.Id, currentTenantId.Value, targetTenantId, cancellationToken);

        await vehicleRepository.PersistVehicleAsync(
            request.Id, currentTenantId.Value, targetTenantId, dto, cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true, "Vehicle updated successfully.");
    }

    private async Task ClearOldTenantTrackersAsync(
        int vehicleId, int oldTenantId, int newTenantId, CancellationToken ct)
    {
        try
        {
            var result = await simAlertService.ClearDeviceAuthorizedNumbersAsync(
                oldTenantId, vehicleId, currentUser.UserId, ct);
            await audit.LogAsync(
                $"ClearedTrackerAuthorizedNumbers:old={oldTenantId},new={newTenantId},devices={result.DevicesAttempted},clearedGprs={result.DevicesClearedViaGprs},unsynced={result.ContactsMarkedUnsynced}",
                "Vehicle",
                vehicleId,
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "Clear authorized numbers failed for Vehicle {VehicleId} moving from tenant {OldTenantId} to {NewTenantId}",
                vehicleId, oldTenantId, newTenantId);
        }
    }

    private int ResolveTargetTenantId(int currentTenantId, int? companyId)
    {
        if (companyId is int cid && cid > 0 && cid != currentTenantId)
        {
            platformScope.EnsureTenantAccess(cid);
            return cid;
        }

        return currentTenantId;
    }
}
