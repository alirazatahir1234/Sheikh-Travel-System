using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Rentals.DTOs;

namespace SheikhTravelSystem.Application.Features.Rentals.Commands;

public record CreateRentalRateCommand(CreateRentalRateDto Rate)
    : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "Create";
    public string AuditEntityName => "RentalRate";
    public int? AuditEntityId => null;
}

public class CreateRentalRateCommandValidator : AbstractValidator<CreateRentalRateCommand>
{
    public CreateRentalRateCommandValidator()
    {
        RuleFor(x => x.Rate.RateType).Must(RentalRateTypes.IsValid).WithMessage("Rate type must be Hourly, Daily, Weekly, or Monthly.");
        // A rate of zero prices every booking that uses it at zero.
        RuleFor(x => x.Rate.Amount).GreaterThan(0).WithMessage(RentalRateRules.AmountMessage);
        // Zero means "no deposit".
        RuleFor(x => x.Rate.DepositAmount).GreaterThanOrEqualTo(0).WithMessage(RentalRateRules.DepositMessage);
        RuleFor(x => x.Rate.Currency).MaximumLength(RentalFieldLimits.Currency)
            .WithMessage(RentalRateRules.CurrencyMessage);
        RuleFor(x => x.Rate.Notes).MaximumLength(RentalFieldLimits.RateNotes)
            .WithMessage(RentalRateRules.NotesMessage);
    }
}

/// <summary>Messages shared by the rate validators, so create and update answer with the same words.</summary>
public static class RentalRateRules
{
    public const string AmountMessage = "Rate amount must be greater than zero.";
    public const string DepositMessage = "Deposit cannot be negative. Use 0 for no deposit.";
    public static readonly string CurrencyMessage = $"Currency must be {RentalFieldLimits.Currency} characters or fewer.";
    public static readonly string NotesMessage = $"Notes must be {RentalFieldLimits.RateNotes} characters or fewer.";
}

public class CreateRentalRateCommandHandler(
    IRentalRepository rentalRepository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser)
    : IRequestHandler<CreateRentalRateCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateRentalRateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        if (request.Rate.VehicleId is int vehicleId
            && !await rentalRepository.VehicleExistsAsync(vehicleId, tenantId, cancellationToken))
            throw new NotFoundException("Vehicle", vehicleId);

        var id = await rentalRepository.CreateRateAsync(tenantId, request.Rate, currentUser.UserId, cancellationToken);
        return ApiResponse<int>.SuccessResponse(id, "Rental rate created.");
    }
}

public record UpdateRentalRateCommand(int Id, UpdateRentalRateDto Rate)
    : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "RentalRate";
    public int? AuditEntityId => Id;
}

public class UpdateRentalRateCommandValidator : AbstractValidator<UpdateRentalRateCommand>
{
    public UpdateRentalRateCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Rate.RateType).Must(RentalRateTypes.IsValid);
        // An active rate must have a price. A rate saved at zero before this rule existed can still be
        // switched off: deactivating re-sends the whole row, so zero stays valid while IsActive is false.
        RuleFor(x => x.Rate.Amount).GreaterThan(0).WithMessage(RentalRateRules.AmountMessage)
            .When(x => x.Rate.IsActive);
        RuleFor(x => x.Rate.Amount).GreaterThanOrEqualTo(0).WithMessage("Rate amount cannot be negative.")
            .When(x => !x.Rate.IsActive);
        RuleFor(x => x.Rate.DepositAmount).GreaterThanOrEqualTo(0).WithMessage(RentalRateRules.DepositMessage);
        RuleFor(x => x.Rate.Currency).MaximumLength(RentalFieldLimits.Currency)
            .WithMessage(RentalRateRules.CurrencyMessage);
        RuleFor(x => x.Rate.Notes).MaximumLength(RentalFieldLimits.RateNotes)
            .WithMessage(RentalRateRules.NotesMessage);
    }
}

public class UpdateRentalRateCommandHandler(IRentalRepository rentalRepository, ITenantContext tenantContext)
    : IRequestHandler<UpdateRentalRateCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateRentalRateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var existing = await rentalRepository.GetRateByIdAsync(request.Id, tenantId, cancellationToken)
            ?? throw new NotFoundException("RentalRate", request.Id);

        // Same guard as create: a rate may only be pointed at a vehicle of this company. A rate that keeps
        // the vehicle it already has is not re-checked, so a rate whose vehicle was deleted since can
        // still be edited or deactivated (the ERP re-sends the whole row).
        if (request.Rate.VehicleId is int vehicleId
            && vehicleId != existing.VehicleId
            && !await rentalRepository.VehicleExistsAsync(vehicleId, tenantId, cancellationToken))
            throw new NotFoundException("Vehicle", vehicleId);

        var ok = await rentalRepository.UpdateRateAsync(request.Id, tenantId, request.Rate, cancellationToken);
        return ApiResponse<bool>.SuccessResponse(ok, ok ? "Rental rate updated." : "No changes.");
    }
}

public record DeleteRentalRateCommand(int Id)
    : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Delete";
    public string AuditEntityName => "RentalRate";
    public int? AuditEntityId => Id;
}

public class DeleteRentalRateCommandHandler(IRentalRepository rentalRepository, ITenantContext tenantContext)
    : IRequestHandler<DeleteRentalRateCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteRentalRateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        if (!await rentalRepository.SoftDeleteRateAsync(request.Id, tenantId, cancellationToken))
            throw new NotFoundException("RentalRate", request.Id);
        return ApiResponse<bool>.SuccessResponse(true, "Rental rate deleted.");
    }
}
