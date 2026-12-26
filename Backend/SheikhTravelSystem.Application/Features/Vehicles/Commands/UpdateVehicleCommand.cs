using System.Linq.Expressions;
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
        RuleFor(x => x.Vehicle.Name)
            .NotEmpty()
            .MaximumLength(VehicleFieldLimits.Name)
            .WithMessage(VehicleFieldRules.LengthMessage("Vehicle name", VehicleFieldLimits.Name));
        RuleFor(x => x.Vehicle.RegistrationNumber)
            .NotEmpty()
            .MaximumLength(VehicleFieldLimits.RegistrationNumber)
            .WithMessage(VehicleFieldRules.LengthMessage("Registration number", VehicleFieldLimits.RegistrationNumber))
            .When(x => x.Vehicle.Status != VehicleStatus.Draft);
        RuleFor(x => x.Vehicle.RegistrationNumber)
            .MaximumLength(VehicleFieldLimits.RegistrationNumber)
            .WithMessage(VehicleFieldRules.LengthMessage("Registration number", VehicleFieldLimits.RegistrationNumber))
            .When(x => x.Vehicle.Status == VehicleStatus.Draft);
        RuleFor(x => x.Vehicle.FuelAverage).GreaterThan(0);
        RuleFor(x => x.Vehicle.SeatingCapacity).GreaterThan(0);
        RuleFor(x => x.Vehicle.CurrentMileage)
            .LessThanOrEqualTo(VehicleFieldLimits.MaxMileage)
            .WithMessage(VehicleFieldRules.MileageMessage);
        RuleFor(x => x.Vehicle.PayloadKg).Must(VehicleFieldRules.IsPayload).WithMessage(VehicleFieldRules.PayloadMessage);

        // Sizes only here. They are the column sizes, so no stored row is over them. What a value may contain,
        // and the odometer floor, depend on the stored row: the handler checks them (UpdateVehicleChangedValueValidator).
        RuleFor(x => x.Vehicle.VehicleCode).VehicleLength("Vehicle code", VehicleFieldLimits.VehicleCode);
        RuleFor(x => x.Vehicle.Make).VehicleLength("Make", VehicleFieldLimits.Make);
        RuleFor(x => x.Vehicle.Model).VehicleLength("Model", VehicleFieldLimits.Model);
        RuleFor(x => x.Vehicle.Color).VehicleLength("Color", VehicleFieldLimits.Color);
        RuleFor(x => x.Vehicle.VehicleType).VehicleLength("Vehicle type", VehicleFieldLimits.VehicleType);
        RuleFor(x => x.Vehicle.PurchaseCurrencyCode).VehicleLength("Currency", VehicleFieldLimits.PurchaseCurrencyCode);
        RuleFor(x => x.Vehicle.VIN).VehicleLength("VIN", VehicleFieldLimits.Vin);
        RuleFor(x => x.Vehicle.EngineNo).VehicleLength("Engine number", VehicleFieldLimits.EngineNo);
        RuleFor(x => x.Vehicle.ChassisNo).VehicleLength("Chassis number", VehicleFieldLimits.ChassisNo);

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

/// <summary>An update beside the row it changes (<see cref="Stored"/> is null when the row is gone).</summary>
public sealed record UpdateVehicleChange(UpdateVehicleDto Vehicle, VehicleDto? Stored);

/// <summary>
/// What an updated value may contain (the create rules: no &lt; &gt; or control characters; letters, digits, space
/// and - / . in VIN, engine and chassis numbers) and the odometer floor, for the values the update changes.
/// A value equal to the stored one passes as it is: rows saved before these rules (an imported chassis number
/// with '#', a model with a pasted line break, a negative odometer) must stay editable, and Move to group
/// re-sends every stored field of each vehicle it moves.
/// The handler runs it after the tenant check, so a refusal says nothing about another company's row.
/// </summary>
public sealed class UpdateVehicleChangedValueValidator : AbstractValidator<UpdateVehicleChange>
{
    public UpdateVehicleChangedValueValidator()
    {
        PlainText(x => x.Vehicle.Name, s => s.Name, "Vehicle name");
        RuleFor(x => x.Vehicle.RegistrationNumber)
            .Must((c, plate) => VehicleFieldRules.IsStoredPlate(plate, c.Stored?.RegistrationNumber)
                                || VehicleFieldRules.IsPlainPlate(plate))
            .WithMessage(VehicleFieldRules.PlainTextMessage("Registration number"));
        PlainText(x => x.Vehicle.VehicleCode, s => s.VehicleCode, "Vehicle code");
        PlainText(x => x.Vehicle.Make, s => s.Make, "Make");
        PlainText(x => x.Vehicle.Model, s => s.Model, "Model");
        PlainText(x => x.Vehicle.Color, s => s.Color, "Color");
        PlainText(x => x.Vehicle.VehicleType, s => s.VehicleType, "Vehicle type");
        PlainText(x => x.Vehicle.PurchaseCurrencyCode, s => s.PurchaseCurrencyCode, "Currency");
        IdentityNumber(x => x.Vehicle.VIN, s => s.VIN, "VIN");
        IdentityNumber(x => x.Vehicle.EngineNo, s => s.EngineNo, "Engine number");
        IdentityNumber(x => x.Vehicle.ChassisNo, s => s.ChassisNo, "Chassis number");
        RuleFor(x => x.Vehicle.CurrentMileage)
            .Must((c, km) => km >= 0m || c.Stored?.CurrentMileage == km)
            .WithMessage(VehicleFieldRules.MileageMessage);
    }

    private void PlainText(
        Expression<Func<UpdateVehicleChange, string?>> field, Func<VehicleDto, string?> stored, string label)
        => RuleFor(field)
            .Must((c, value) => IsStored(value, c.Stored, stored) || VehicleFieldRules.IsPlainText(value))
            .WithMessage(VehicleFieldRules.PlainTextMessage(label));

    private void IdentityNumber(
        Expression<Func<UpdateVehicleChange, string?>> field, Func<VehicleDto, string?> stored, string label)
        => RuleFor(field)
            .Must((c, value) => IsStored(value, c.Stored, stored) || VehicleFieldRules.IsIdentityNumber(value))
            .WithMessage(VehicleFieldRules.IdentityNumberMessage(label));

    private static bool IsStored(string? value, VehicleDto? row, Func<VehicleDto, string?> stored)
        => row is not null && VehicleFieldRules.IsStored(value, stored(row));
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
    private static readonly UpdateVehicleChangedValueValidator ChangedValueRules = new();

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

        // Only now, with access checked, is the stored row read: the character rules apply to what this update changes.
        var stored = await vehicleRepository.GetByIdAsync(request.Id, currentTenantId.Value, cancellationToken);
        var changed = ChangedValueRules.Validate(new UpdateVehicleChange(request.Vehicle, stored));
        if (!changed.IsValid)
            throw new ValidationException(changed.Errors);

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
