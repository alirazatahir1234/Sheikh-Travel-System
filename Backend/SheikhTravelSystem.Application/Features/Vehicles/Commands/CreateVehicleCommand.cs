using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Vehicles.DTOs;
using static SheikhTravelSystem.Application.Features.Vehicles.VehicleDescriptiveTextRules;

namespace SheikhTravelSystem.Application.Features.Vehicles.Commands;

public record CreateVehicleCommand(CreateVehicleDto Vehicle, bool SaveAsDraft = false) : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "Create";
    public string AuditEntityName => "Vehicle";
    public int? AuditEntityId => null;
}

public class CreateVehicleCommandValidator : AbstractValidator<CreateVehicleCommand>
{
    public CreateVehicleCommandValidator()
    {
        var nameTooLong = VehicleFieldRules.LengthMessage("Vehicle name", VehicleFieldLimits.Name);
        var plateTooLong = VehicleFieldRules.LengthMessage("Registration number", VehicleFieldLimits.RegistrationNumber);
        When(x => !x.SaveAsDraft, () =>
        {
            RuleFor(x => x.Vehicle.Name).NotEmpty().MaximumLength(VehicleFieldLimits.Name).WithMessage(nameTooLong);
            RuleFor(x => x.Vehicle.RegistrationNumber).NotEmpty().MaximumLength(VehicleFieldLimits.RegistrationNumber).WithMessage(plateTooLong);
            RuleFor(x => x.Vehicle.FuelAverage).GreaterThan(0);
            RuleFor(x => x.Vehicle.SeatingCapacity).GreaterThan(0);
        });
        // A draft skips the required-field rules, not the sizes: an over-long value used to reach
        // SQL Server and come back as a truncation error (HTTP 500).
        When(x => x.SaveAsDraft, () =>
        {
            RuleFor(x => x.Vehicle.Name).MaximumLength(VehicleFieldLimits.Name).WithMessage(nameTooLong);
            RuleFor(x => x.Vehicle.RegistrationNumber).MaximumLength(VehicleFieldLimits.RegistrationNumber).WithMessage(plateTooLong);
        });
        RuleFor(x => x.Vehicle.Year)
            .Must(VehicleYearRule.IsValid)
            .When(x => x.Vehicle.Year.HasValue)
            .WithMessage(VehicleYearRule.Message);
        RuleFor(x => x.Vehicle.SeatingCapacity).LessThanOrEqualTo(100);
        RuleFor(x => x.Vehicle.CurrentMileage)
            .InclusiveBetween(0m, VehicleFieldLimits.MaxMileage)
            .WithMessage(VehicleFieldRules.MileageMessage);
        RuleFor(x => x.Vehicle.PayloadKg).Must(VehicleFieldRules.IsPayload).WithMessage(VehicleFieldRules.PayloadMessage);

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

/// <summary>Model year: 1950 up to next year (a 3050 typo used to be saved as is).</summary>
public static class VehicleYearRule
{
    public const string Message = "Year must be between 1950 and next year.";
    public static bool IsValid(int? year) => year is null || (year >= 1950 && year <= DateTime.UtcNow.Year + 1);
}

public class CreateVehicleCommandHandler(IVehicleRepository vehicleRepository, ITenantContext tenantContext)
    : IRequestHandler<CreateVehicleCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateVehicleCommand request, CancellationToken cancellationToken)
    {
        var vehicle = request.Vehicle with
        {
            RegistrationNumber = PlateNumberNormalizer.Normalize(request.Vehicle.RegistrationNumber)
        };
        var id = await vehicleRepository.CreateAsync(
            tenantContext.GetRequiredTenantId(), vehicle, request.SaveAsDraft, cancellationToken);
        var message = request.SaveAsDraft ? "Vehicle draft saved." : "Vehicle created successfully.";
        return ApiResponse<int>.SuccessResponse(id, message);
    }
}
