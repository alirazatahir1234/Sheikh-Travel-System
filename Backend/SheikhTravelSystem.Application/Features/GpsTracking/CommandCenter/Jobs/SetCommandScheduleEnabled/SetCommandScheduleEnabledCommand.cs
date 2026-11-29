using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.SetCommandScheduleEnabled;

/// <summary>Pauses or resumes a schedule. Resuming works out the next run from now.</summary>
public sealed record SetCommandScheduleEnabledCommand(int Id, bool Enabled)
    : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => Enabled ? "Resume" : "Pause";
    public string AuditEntityName => "GpsCommandSchedule";
    public int? AuditEntityId => Id;
}

public sealed class SetCommandScheduleEnabledCommandHandler(ICommandJobsRepository repository, CommandJobInput input)
    : IRequestHandler<SetCommandScheduleEnabledCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(SetCommandScheduleEnabledCommand request, CancellationToken ct)
    {
        var tenantId = input.TenantId;
        var schedule = await repository.GetScheduleAsync(tenantId, request.Id, ct);
        if (schedule is null) return ApiResponse<bool>.FailResponse("Schedule not found.");

        DateTime? next = null;
        if (request.Enabled)
        {
            var zone = await input.ZoneAsync(ct);
            next = CommandScheduleRules.NextRunUtc(
                schedule.Recurrence,
                CommandScheduleRules.ParseLocalDateTime(schedule.OnceAtLocal),
                CommandScheduleRules.ParseTime(schedule.TimeOfDay),
                schedule.Days.Select(d => (DayOfWeek)d).ToList(),
                zone,
                DateTime.UtcNow);
            if (next is null)
                return ApiResponse<bool>.FailResponse("This one-off schedule's time has passed. Change the time to run it again.");
        }

        var changed = await repository.SetScheduleEnabledAsync(tenantId, request.Id, request.Enabled, next, ct);
        return changed
            ? ApiResponse<bool>.SuccessResponse(true, request.Enabled ? "Schedule resumed." : "Schedule paused.")
            : ApiResponse<bool>.FailResponse("Schedule not found.");
    }
}
