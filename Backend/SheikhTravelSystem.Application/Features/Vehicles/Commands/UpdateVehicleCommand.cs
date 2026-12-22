using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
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
        RuleFor(x => x.Vehicle.Name).NotEmpty().MaximumLength(VehicleFieldLimits.Name);
        RuleFor(x => x.Vehicle.RegistrationNumber)
            .NotEmpty()
            .MaximumLength(VehicleFieldLimits.RegistrationNumber)
            .When(x => x.Vehicle.Status != VehicleStatus.Draft);
        RuleFor(x => x.Vehicle.RegistrationNumber)
            .MaximumLength(VehicleFieldLimits.RegistrationNumber)
            .When(x => x.Vehicle.Status == VehicleStatus.Draft);
        RuleFor(x => x.Vehicle.FuelAverage).GreaterThan(0);
        RuleFor(x => x.Vehicle.SeatingCapacity).GreaterThan(0);
        RuleFor(x => x.Vehicle.CurrentMileage)
            .InclusiveBetween(0m, VehicleFieldLimits.MaxMileage)
            .WithMessage(VehicleFieldRules.MileageMessage);

        // Same sizes and characters as create (VehicleFieldRules): the columns are the hard limit.
        RuleFor(x => x.Vehicle.Name).Must(VehicleFieldRules.IsPlainText).WithMessage(VehicleFieldRules.PlainTextMessage("Vehicle name"));
        RuleFor(x => x.Vehicle.RegistrationNumber).Must(VehicleFieldRules.IsPlainPlate).WithMessage(VehicleFieldRules.PlainTextMessage("Registration number"));
        RuleFor(x => x.Vehicle.VehicleCode).VehicleText("Vehicle code", VehicleFieldLimits.VehicleCode);
        RuleFor(x => x.Vehicle.Make).VehicleText("Make", VehicleFieldLimits.Make);
        RuleFor(x => x.Vehicle.Model).VehicleText("Model", VehicleFieldLimits.Model);
        RuleFor(x => x.Vehicle.Color).VehicleText("Color", VehicleFieldLimits.Color);
        RuleFor(x => x.Vehicle.VehicleType).VehicleText("Vehicle type", VehicleFieldLimits.VehicleType);
        RuleFor(x => x.Vehicle.PurchaseCurrencyCode).VehicleText("Currency", VehicleFieldLimits.PurchaseCurrencyCode);
        RuleFor(x => x.Vehicle.VIN).VehicleIdentityNumber("VIN", VehicleFieldLimits.Vin);
        RuleFor(x => x.Vehicle.EngineNo).VehicleIdentityNumber("Engine number", VehicleFieldLimits.EngineNo);
        RuleFor(x => x.Vehicle.ChassisNo).VehicleIdentityNumber("Chassis number", VehicleFieldLimits.ChassisNo);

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
    IPlatformScope platformScope)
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

        await vehicleRepository.PersistVehicleAsync(
            request.Id, currentTenantId.Value, targetTenantId, dto, cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true, "Vehicle updated successfully.");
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
