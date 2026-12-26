using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Vehicles;

namespace SheikhTravelSystem.Application.Features.CargoTransport.Commands;

/// <summary>One vehicle of a company without GPS &amp; Fleet: its number, what it can carry and who usually drives it.</summary>
public sealed record CargoVehicleInput(string Plate, string VehicleType, decimal PayloadKg, CargoDriver? Driver = null);

public sealed class CargoDriverValidator : AbstractValidator<CargoDriver>
{
    public CargoDriverValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the driver's name.").MaximumLength(150)
            .Must(VehicleFieldRules.IsPlainText).WithMessage(VehicleFieldRules.PlainTextMessage("Name"));
        RuleFor(x => x.Phone).PhoneRule();
    }
}

public sealed class CargoVehicleInputValidator : AbstractValidator<CargoVehicleInput>
{
    public CargoVehicleInputValidator()
    {
        RuleFor(x => x.Plate).Must(p => PlateNumberNormalizer.Normalize(p).Length > 0).WithMessage("Enter the vehicle number.")
            .VehicleText("Vehicle number", VehicleFieldLimits.RegistrationNumber);
        RuleFor(x => x.VehicleType).NotEmpty().WithMessage("Choose the type of vehicle.").VehicleText("Type", VehicleFieldLimits.VehicleType);
        RuleFor(x => x.PayloadKg).Must(kg => VehicleFieldRules.IsPayload(kg)).WithMessage(VehicleFieldRules.PayloadMessage);
        RuleFor(x => x.Driver!).SetValidator(new CargoDriverValidator()).When(x => x.Driver is not null);
    }

    internal static SaveCargoVehicleRequest ToRequest(CargoVehicleInput v)
        => new(PlateNumberNormalizer.Normalize(v.Plate), v.VehicleType.Trim(), v.PayloadKg, Clean(v.Driver));

    internal static CargoDriver? Clean(CargoDriver? d) => d is null ? null : new(d.Name.Trim(), CreateCargoPartyCommandHandler.Clean(d.Phone));
}

public sealed record CreateCargoVehicleCommand(CargoVehicleInput Vehicle) : IRequest<int>;

public sealed class CreateCargoVehicleCommandValidator : AbstractValidator<CreateCargoVehicleCommand>
{
    public CreateCargoVehicleCommandValidator() => RuleFor(x => x.Vehicle).NotNull().SetValidator(new CargoVehicleInputValidator());
}

public sealed class CreateCargoVehicleCommandHandler(
    ICargoTransportRepository repository, IEntitlementService entitlements, ITenantContext tenantContext,
    ICurrentUserService currentUser, IDataScopeEngine dataScope, IAuditService auditService) : IRequestHandler<CreateCargoVehicleCommand, int>
{
    public async Task<int> Handle(CreateCargoVehicleCommand r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        await entitlements.RequireOwnVehicleListAsync(tenantId, ct);
        var id = await repository.CreateVehicleAsync(
            tenantId, currentUser.UserId, await dataScope.ForCargoAsync(currentUser, tenantId, ct), CargoVehicleInputValidator.ToRequest(r.Vehicle), ct);
        await auditService.LogAsync("Created", "CargoVehicle", id, ct);
        return id;
    }
}

public sealed record UpdateCargoVehicleCommand(int Id, CargoVehicleInput Vehicle) : IRequest<bool>;

public sealed class UpdateCargoVehicleCommandValidator : AbstractValidator<UpdateCargoVehicleCommand>
{
    public UpdateCargoVehicleCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Vehicle).NotNull().SetValidator(new CargoVehicleInputValidator());
    }
}

public sealed class UpdateCargoVehicleCommandHandler(
    ICargoTransportRepository repository, IEntitlementService entitlements, ITenantContext tenantContext,
    ICurrentUserService currentUser, IDataScopeEngine dataScope, IAuditService auditService) : IRequestHandler<UpdateCargoVehicleCommand, bool>
{
    public async Task<bool> Handle(UpdateCargoVehicleCommand r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        await entitlements.RequireOwnVehicleListAsync(tenantId, ct);
        var ok = await repository.UpdateVehicleAsync(
            tenantId, currentUser.UserId, await dataScope.ForCargoAsync(currentUser, tenantId, ct), r.Id, CargoVehicleInputValidator.ToRequest(r.Vehicle), ct);
        if (ok) await auditService.LogAsync("Updated", "CargoVehicle", r.Id, ct);
        return ok;
    }
}

public sealed record StopCargoVehicleCommand(int Id) : IRequest<bool>;

public sealed class StopCargoVehicleCommandHandler(
    ICargoTransportRepository repository, IEntitlementService entitlements, ITenantContext tenantContext,
    ICurrentUserService currentUser, IDataScopeEngine dataScope, IAuditService auditService) : IRequestHandler<StopCargoVehicleCommand, bool>
{
    public async Task<bool> Handle(StopCargoVehicleCommand r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        await entitlements.RequireOwnVehicleListAsync(tenantId, ct);
        var ok = await repository.StopVehicleAsync(tenantId, await dataScope.ForCargoAsync(currentUser, tenantId, ct), r.Id, ct);
        if (ok) await auditService.LogAsync("Stopped", "CargoVehicle", r.Id, ct);
        return ok;
    }
}
