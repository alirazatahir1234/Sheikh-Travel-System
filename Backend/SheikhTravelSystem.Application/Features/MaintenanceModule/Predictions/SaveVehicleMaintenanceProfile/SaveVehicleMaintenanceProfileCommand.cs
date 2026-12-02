using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Predictions;

/// <summary>Warranty and resale value of a vehicle (health screen, repair-or-replace hint).</summary>
public record SaveVehicleMaintenanceProfileCommand(int VehicleId, VehicleProfileDto Profile) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "VehicleMaintenanceProfile";
    public int? AuditEntityId => VehicleId;
}

public class SaveVehicleMaintenanceProfileCommandValidator : AbstractValidator<SaveVehicleMaintenanceProfileCommand>
{
    public SaveVehicleMaintenanceProfileCommandValidator()
    {
        RuleFor(x => x.Profile.ResaleValue).InclusiveBetween(0, 999_999_999).When(x => x.Profile.ResaleValue is not null);
        RuleFor(x => x.Profile.WarrantyKm).InclusiveBetween(0, 9_999_999).When(x => x.Profile.WarrantyKm is not null);
    }
}

public class SaveVehicleMaintenanceProfileCommandHandler(IMaintenancePredictionRepository repo, ITenantContext tenantContext, ICurrentUserService currentUser)
    : IRequestHandler<SaveVehicleMaintenanceProfileCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(SaveVehicleMaintenanceProfileCommand request, CancellationToken ct)
        => await repo.SaveProfileAsync(tenantContext.GetRequiredTenantId(), request.VehicleId, request.Profile, currentUser.UserId, ct)
            ? ApiResponse<bool>.SuccessResponse(true, "Saved")
            : throw new NotFoundException("Vehicle", request.VehicleId);
}
