using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoClearance;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;
using SheikhTravelSystem.Application.Features.Vehicles;

namespace SheikhTravelSystem.Application.Features.CargoTransport.Commands;

// ── Customers ───────────────────────────────────────────────────────────────

public sealed record CreateCargoPartyCommand(
    string Name, string? Phone, string City, string? Address, string? Ntn, double? Latitude, double? Longitude) : IRequest<CargoPartyDto>;

public sealed class CreateCargoPartyCommandValidator : AbstractValidator<CreateCargoPartyCommand>
{
    public CreateCargoPartyCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Enter the name.").MaximumLength(200);
        RuleFor(x => x.City).NotEmpty().WithMessage("Enter the city.").MaximumLength(100);
        RuleFor(x => x.Phone).PhoneRule();
        RuleFor(x => x.Address).MaximumLength(300);
        RuleFor(x => x.Ntn).MaximumLength(30);
        this.CoordinatesRule(x => x.Latitude, x => x.Longitude);
    }
}

public sealed class CreateCargoPartyCommandHandler(
    ICargoTransportRepository repository, ITenantContext tenantContext, ICurrentUserService currentUser, IAuditService auditService)
    : IRequestHandler<CreateCargoPartyCommand, CargoPartyDto>
{
    public async Task<CargoPartyDto> Handle(CreateCargoPartyCommand r, CancellationToken ct)
    {
        var party = await repository.CreatePartyAsync(tenantContext.GetRequiredTenantId(), currentUser.UserId, new CargoPartyDto
        {
            Name = r.Name.Trim(), Phone = Clean(r.Phone), City = r.City.Trim(), Address = Clean(r.Address), Ntn = Clean(r.Ntn),
            Latitude = r.Latitude, Longitude = r.Longitude
        }, ct);
        await auditService.LogAsync("Created", "CargoParty", party.Id, ct);
        return party;
    }

    internal static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

// ── Bilties ─────────────────────────────────────────────────────────────────

/// <summary>What the form asks. The currency is the company's own; it is sent only when the company has not set one.</summary>
public sealed record BiltyInput(
    int SenderId, int ReceiverId, string Goods, string Packing, int PackageCount, decimal WeightKg,
    decimal? GoodsValue, string? Reason, decimal Freight, FreightTerm PaymentTerm, string? CurrencyCode = null);

public sealed class BiltyInputValidator : AbstractValidator<BiltyInput>
{
    public const int MaxPackages = 5000;

    public BiltyInputValidator()
    {
        RuleFor(x => x.SenderId).GreaterThan(0).WithMessage("Choose the sender.");
        RuleFor(x => x.ReceiverId).GreaterThan(0).WithMessage("Choose the receiver.");
        RuleFor(x => x.ReceiverId).NotEqual(x => x.SenderId).WithMessage("The sender and the receiver must be different.");
        RuleFor(x => x.Goods).NotEmpty().WithMessage("Enter what is being sent.").MaximumLength(300);
        RuleFor(x => x.Packing).NotEmpty().WithMessage("Choose the packing.").MaximumLength(30);
        RuleFor(x => x.PackageCount).InclusiveBetween(1, MaxPackages).WithMessage($"Enter between 1 and {MaxPackages} packages.");
        RuleFor(x => x.WeightKg).GreaterThan(0).WithMessage("Enter the weight.").LessThanOrEqualTo(1_000_000);
        RuleFor(x => x.GoodsValue).GreaterThanOrEqualTo(0).When(x => x.GoodsValue.HasValue);
        RuleFor(x => x.Reason).MaximumLength(50);
        RuleFor(x => x.Freight).GreaterThanOrEqualTo(0).WithMessage("The freight cannot be less than zero.");
        RuleFor(x => x.PaymentTerm).IsInEnum();
        RuleFor(x => x.CurrencyCode).Matches("^[A-Za-z]{3}$").When(x => !string.IsNullOrEmpty(x.CurrencyCode))
            .WithMessage("Enter the currency as a 3-letter code.");
    }
}

public sealed record CreateBiltyCommand(Guid ClientRequestId, BiltyInput Bilty) : IRequest<SavedBilty>;

public sealed class CreateBiltyCommandValidator : AbstractValidator<CreateBiltyCommand>
{
    public CreateBiltyCommandValidator()
    {
        RuleFor(x => x.ClientRequestId).NotEmpty();
        RuleFor(x => x.Bilty).NotNull().SetValidator(new BiltyInputValidator());
    }
}

public sealed class CreateBiltyCommandHandler(
    ICargoTransportRepository repository, ICargoOperationsRepository company, ITenantContext tenantContext,
    ICurrentUserService currentUser, IAuditService auditService) : IRequestHandler<CreateBiltyCommand, SavedBilty>
{
    public async Task<SavedBilty> Handle(CreateBiltyCommand r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var saved = await repository.CreateBiltyAsync(
            tenantId, currentUser.UserId, r.ClientRequestId, await ToRequestAsync(company, tenantId, r.Bilty, ct), ct);
        if (saved.IsNew) await auditService.LogAsync("Created", "CargoBilty", saved.Id, ct);
        return saved;
    }

    internal static async Task<SaveBiltyRequest> ToRequestAsync(
        ICargoOperationsRepository company, int tenantId, BiltyInput b, CancellationToken ct)
    {
        var own = (await company.GetCompanyDefaultsAsync(tenantId, ct)).CurrencyCode;
        var currency = own ?? CreateCargoPartyCommandHandler.Clean(b.CurrencyCode)?.ToUpperInvariant()
            ?? throw new ConflictException("Set your company's currency in Settings first.", "company_currency_missing");
        return new SaveBiltyRequest(
            b.SenderId, b.ReceiverId, b.Goods.Trim(), b.Packing.Trim(), b.PackageCount, b.WeightKg, b.GoodsValue,
            CreateCargoPartyCommandHandler.Clean(b.Reason), b.Freight, currency, b.PaymentTerm);
    }
}

public sealed record UpdateBiltyCommand(int Id, BiltyInput Bilty) : IRequest<bool>;

public sealed class UpdateBiltyCommandValidator : AbstractValidator<UpdateBiltyCommand>
{
    public UpdateBiltyCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Bilty).NotNull().SetValidator(new BiltyInputValidator());
    }
}

public sealed class UpdateBiltyCommandHandler(
    ICargoTransportRepository repository, ICargoOperationsRepository company, ITenantContext tenantContext,
    ICurrentUserService currentUser, IAuditService auditService) : IRequestHandler<UpdateBiltyCommand, bool>
{
    public async Task<bool> Handle(UpdateBiltyCommand r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.UpdateBiltyAsync(
            tenantId, currentUser.UserId, r.Id, await CreateBiltyCommandHandler.ToRequestAsync(company, tenantId, r.Bilty, ct), ct);
        if (ok) await auditService.LogAsync("Updated", "CargoBilty", r.Id, ct);
        return ok;
    }
}

public sealed record CancelBiltyCommand(int Id, string Reason) : IRequest<bool>;

public sealed class CancelBiltyCommandValidator : AbstractValidator<CancelBiltyCommand>
{
    public CancelBiltyCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Say why the bilty is cancelled.").MaximumLength(300);
    }
}

public sealed class CancelBiltyCommandHandler(
    ICargoTransportRepository repository, ITenantContext tenantContext, ICurrentUserService currentUser, IAuditService auditService)
    : IRequestHandler<CancelBiltyCommand, bool>
{
    public async Task<bool> Handle(CancelBiltyCommand r, CancellationToken ct)
    {
        var ok = await repository.CancelBiltyAsync(tenantContext.GetRequiredTenantId(), currentUser.UserId, r.Id, r.Reason.Trim(), ct);
        if (ok) await auditService.LogAsync("Cancelled", "CargoBilty", r.Id, ct);
        return ok;
    }
}

// ── Loads ───────────────────────────────────────────────────────────────────

/// <param name="Driver">Who drives this trip; without it, the vehicle's usual driver.</param>
public sealed record CreateCargoLoadCommand(
    Guid ClientRequestId, int VehicleId, IReadOnlyList<int> BiltyIds, decimal? PayloadKg = null, CargoDriver? Driver = null) : IRequest<SavedLoad>;

public sealed class CreateCargoLoadCommandValidator : AbstractValidator<CreateCargoLoadCommand>
{
    public CreateCargoLoadCommandValidator()
    {
        RuleFor(x => x.ClientRequestId).NotEmpty();
        RuleFor(x => x.VehicleId).GreaterThan(0).WithMessage("Choose a vehicle.");
        RuleFor(x => x.BiltyIds).NotEmpty().WithMessage("Choose at least one bilty.")
            .Must(ids => ids is null || ids.Count <= 200).WithMessage("Load at most 200 bilties at once.");
        RuleFor(x => x.PayloadKg).Must(VehicleFieldRules.IsPayload).WithMessage(VehicleFieldRules.PayloadMessage);
        RuleFor(x => x.Driver!).SetValidator(new CargoDriverValidator()).When(x => x.Driver is not null);
    }
}

public sealed class CreateCargoLoadCommandHandler(
    ICargoTransportRepository repository, ITenantContext tenantContext, ICurrentUserService currentUser,
    IDataScopeEngine dataScope, IAuditService auditService) : IRequestHandler<CreateCargoLoadCommand, SavedLoad>
{
    public async Task<SavedLoad> Handle(CreateCargoLoadCommand r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var saved = await repository.CreateLoadAsync(
            tenantId, currentUser.UserId, await dataScope.ForCargoAsync(currentUser, tenantId, ct),
            new CreateLoadRequest(r.ClientRequestId, r.VehicleId, r.BiltyIds.Distinct().ToList(), r.PayloadKg, CargoVehicleInputValidator.Clean(r.Driver)), ct);
        if (saved.IsNew) await auditService.LogAsync("Loaded", "CargoLoad", saved.Id, ct);
        return saved;
    }
}

public sealed record UnloadCargoCommand(
    int LoadId, IReadOnlyList<int> BiltyIds, string Place, bool AtVehicle = false, double? Latitude = null, double? Longitude = null) : IRequest<bool>;

public sealed class UnloadCargoCommandValidator : AbstractValidator<UnloadCargoCommand>
{
    public UnloadCargoCommandValidator()
    {
        RuleFor(x => x.LoadId).GreaterThan(0);
        RuleFor(x => x.BiltyIds).NotEmpty().WithMessage("Choose at least one bilty.");
        RuleFor(x => x.Place).NotEmpty().WithMessage("Enter the place.").MaximumLength(300);
        this.CoordinatesRule(x => x.Latitude, x => x.Longitude);
    }
}

public sealed class UnloadCargoCommandHandler(
    ICargoTransportRepository repository, ITenantContext tenantContext, ICurrentUserService currentUser,
    IDataScopeEngine dataScope, IAuditService auditService) : IRequestHandler<UnloadCargoCommand, bool>
{
    public async Task<bool> Handle(UnloadCargoCommand r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.UnloadAsync(
            tenantId, currentUser.UserId, await dataScope.ForCargoAsync(currentUser, tenantId, ct), r.LoadId,
            new UnloadRequest(r.BiltyIds.Distinct().ToList(), r.Place.Trim(), r.AtVehicle, r.Latitude, r.Longitude), ct);
        if (ok) await auditService.LogAsync("Unloaded", "CargoLoad", r.LoadId, ct);
        return ok;
    }
}

public sealed record DeliverBiltyCommand(int Id, string ReceivedBy, string? Phone, string? Note) : IRequest<bool>;

public sealed class DeliverBiltyCommandValidator : AbstractValidator<DeliverBiltyCommand>
{
    public DeliverBiltyCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.ReceivedBy).NotEmpty().WithMessage("Enter the name of the person who received the goods.").MaximumLength(150);
        RuleFor(x => x.Phone).PhoneRule();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class DeliverBiltyCommandHandler(
    ICargoTransportRepository repository, ITenantContext tenantContext, ICurrentUserService currentUser,
    IDataScopeEngine dataScope, IAuditService auditService) : IRequestHandler<DeliverBiltyCommand, bool>
{
    public async Task<bool> Handle(DeliverBiltyCommand r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var ok = await repository.DeliverAsync(
            tenantId, currentUser.UserId, await dataScope.ForCargoAsync(currentUser, tenantId, ct), r.Id,
            new DeliverRequest(r.ReceivedBy.Trim(), CreateCargoPartyCommandHandler.Clean(r.Phone), CreateCargoPartyCommandHandler.Clean(r.Note)), ct);
        if (ok) await auditService.LogAsync("Delivered", "CargoBilty", r.Id, ct);
        return ok;
    }
}
