using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record DeleteServiceProgramCommand(int Id) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Delete";
    public string AuditEntityName => "ServiceProgram";
    public int? AuditEntityId => Id;
}
public class DeleteServiceProgramCommandHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext)
    : IRequestHandler<DeleteServiceProgramCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteServiceProgramCommand request, CancellationToken ct)
        => await repo.DeleteProgramAsync(tenantContext.GetRequiredTenantId(), request.Id, ct)
            ? ApiResponse<bool>.SuccessResponse(true, "Program deleted")
            : throw new NotFoundException("ServiceProgram", request.Id);
}
