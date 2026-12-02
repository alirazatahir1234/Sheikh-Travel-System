using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.DeleteCommandSchedule;

/// <summary>Deletes a schedule. Commands it already sent stay in Activity.</summary>
public sealed record DeleteCommandScheduleCommand(int Id) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Delete";
    public string AuditEntityName => "GpsCommandSchedule";
    public int? AuditEntityId => Id;
}

public sealed class DeleteCommandScheduleCommandHandler(ICommandJobsRepository repository, ITenantContext tenantContext)
    : IRequestHandler<DeleteCommandScheduleCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteCommandScheduleCommand request, CancellationToken ct)
        => await repository.DeleteScheduleAsync(tenantContext.GetRequiredTenantId(), request.Id, ct)
            ? ApiResponse<bool>.SuccessResponse(true, "Schedule deleted.")
            : ApiResponse<bool>.FailResponse("Schedule not found.");
}
