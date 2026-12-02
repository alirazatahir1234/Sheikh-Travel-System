using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record UpdateServiceProgramCommand(int Id, SaveServiceProgramDto Program) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Update";
    public string AuditEntityName => "ServiceProgram";
    public int? AuditEntityId => Id;
}
public class UpdateServiceProgramCommandValidator : AbstractValidator<UpdateServiceProgramCommand>
{
    public UpdateServiceProgramCommandValidator() => ServiceProgramValidation.Apply(this, x => x.Program);
}
public class UpdateServiceProgramCommandHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext)
    : IRequestHandler<UpdateServiceProgramCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateServiceProgramCommand request, CancellationToken ct)
        => await repo.UpdateProgramAsync(tenantContext.GetRequiredTenantId(), request.Id, request.Program, ct)
            ? ApiResponse<bool>.SuccessResponse(true, "Program saved")
            : throw new NotFoundException("ServiceProgram", request.Id);
}
