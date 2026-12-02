using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.MaintenanceModule.Lifecycle;

public record CreateServiceProgramCommand(SaveServiceProgramDto Program) : IRequest<ApiResponse<int>>, IAuditableCommand
{
    public string AuditAction => "Create";
    public string AuditEntityName => "ServiceProgram";
    public int? AuditEntityId => null;
}
public class CreateServiceProgramCommandValidator : AbstractValidator<CreateServiceProgramCommand>
{
    public CreateServiceProgramCommandValidator() => ServiceProgramValidation.Apply(this, x => x.Program);
}
public class CreateServiceProgramCommandHandler(IMaintenanceServiceRepository repo, ITenantContext tenantContext)
    : IRequestHandler<CreateServiceProgramCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateServiceProgramCommand request, CancellationToken ct)
        => ApiResponse<int>.SuccessResponse(await repo.CreateProgramAsync(tenantContext.GetRequiredTenantId(), request.Program, ct), "Program created");
}
