using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record AttachProgramVehiclesCommand(int Id, IReadOnlyList<int> VehicleIds) : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "AttachVehicles";
    public string AuditEntityName => "ServiceProgram";
    public int? AuditEntityId => Id;
}
public class AttachProgramVehiclesCommandValidator : AbstractValidator<AttachProgramVehiclesCommand>
{
    public AttachProgramVehiclesCommandValidator() =>
        RuleFor(x => x.VehicleIds).NotNull().Must(v => v.Count is > 0 and <= 500).WithMessage("Choose between 1 and 500 vehicles.");
}
public class AttachProgramVehiclesCommandHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext)
    : IRequestHandler<AttachProgramVehiclesCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(AttachProgramVehiclesCommand request, CancellationToken ct)
    {
        var count = await repo.AttachVehiclesAsync(tenantContext.GetRequiredTenantId(), request.Id, request.VehicleIds, ct)
            ?? throw new NotFoundException("ServiceProgram", request.Id);
        return ApiResponse<int>.SuccessResponse(count, count == 1 ? "1 vehicle attached" : $"{count} vehicles attached");
    }
}
