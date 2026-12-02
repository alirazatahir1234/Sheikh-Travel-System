using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record DetachProgramVehicleCommand(int Id, int VehicleId) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "DetachVehicle";
    public string AuditEntityName => "ServiceProgram";
    public int? AuditEntityId => Id;
}
public class DetachProgramVehicleCommandHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext)
    : IRequestHandler<DetachProgramVehicleCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DetachProgramVehicleCommand request, CancellationToken ct)
        => await repo.DetachVehicleAsync(tenantContext.GetRequiredTenantId(), request.Id, request.VehicleId, ct)
            ? ApiResponse<bool>.SuccessResponse(true, "Vehicle removed from the program")
            : throw new NotFoundException("ServiceProgramVehicle", request.VehicleId);
}
