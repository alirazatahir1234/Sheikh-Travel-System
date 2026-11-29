using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.RunCommandScheduleNow;

/// <summary>
/// Sends a schedule's command now, as the person who pressed the button: it goes through the same
/// bulk path (and the same permission, capability and safety checks) as a manual bulk send.
/// </summary>
public sealed record RunCommandScheduleNowCommand(int Id) : IRequest<ApiResponse<BulkSendResultDto>>, IAuditableCommand
{
    public string AuditAction => "RunNow";
    public string AuditEntityName => "GpsCommandSchedule";
    public int? AuditEntityId => Id;
}

public sealed class RunCommandScheduleNowCommandHandler(
    ICommandJobsRepository repository,
    ITenantContext tenantContext,
    IMediator mediator)
    : IRequestHandler<RunCommandScheduleNowCommand, ApiResponse<BulkSendResultDto>>
{
    public async Task<ApiResponse<BulkSendResultDto>> Handle(RunCommandScheduleNowCommand request, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var schedule = await repository.GetScheduleAsync(tenantId, request.Id, ct);
        if (schedule is null) return ApiResponse<BulkSendResultDto>.FailResponse("Schedule not found.");

        var devices = await repository.ResolveScheduleDevicesAsync(tenantId, schedule.Target, schedule.DeviceIds, schedule.BranchId, ct);
        if (devices.Count == 0) return ApiResponse<BulkSendResultDto>.FailResponse("No active tracker matches this schedule.");

        var result = await mediator.Send(new BulkSendDeviceCommandCommand(new BulkSendDeviceCommandDto(
            devices.Take(BulkSendDeviceCommandCommandHandler.MaxDevices).ToList(),
            schedule.CommandType,
            $"Schedule \"{schedule.Name}\" — run now",
            null,
            schedule.Attributes is null ? null : schedule.Attributes.ToDictionary(kv => kv.Key, kv => (object)kv.Value))), ct);

        if (result.Success && result.Data is { } data)
            await repository.RecordScheduleResultAsync(tenantId, schedule.Id, data.BatchId,
                $"Run now: {data.Accepted} of {data.Requested} accepted", ct);
        return result;
    }
}
