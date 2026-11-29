using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.SaveCommandSchedule;

/// <summary>Creates a schedule (Id null) or changes one. A changed schedule's next run is worked out again.</summary>
public sealed record SaveCommandScheduleCommand(int? Id, SaveCommandScheduleDto Schedule)
    : IRequest<ApiResponse<CommandScheduleDto>>, IAuditableCommand
{
    public string AuditAction => Id is null ? "Create" : "Update";
    public string AuditEntityName => "GpsCommandSchedule";
    public int? AuditEntityId => Id;
}

public sealed class SaveCommandScheduleCommandValidator : AbstractValidator<SaveCommandScheduleCommand>
{
    public SaveCommandScheduleCommandValidator()
    {
        RuleFor(x => x.Schedule).NotNull();
        RuleFor(x => x.Schedule.Name).NotEmpty().WithMessage("Give the schedule a name.").MaximumLength(100);
        RuleFor(x => x.Schedule.CommandType)
            .Must(CommandScheduleRules.AllowedCommand)
            .WithMessage("This command cannot be scheduled. Immobilise and relay commands are sent per vehicle.");
        RuleFor(x => x.Schedule.Target).IsInEnum();
        RuleFor(x => x.Schedule.Recurrence).IsInEnum();
        RuleFor(x => x.Schedule.DeviceIds).Must(ids => ids is null || ids.Count <= 200)
            .WithMessage("A schedule can send to at most 200 vehicles chosen one by one; use a branch or all vehicles instead.");
        RuleFor(x => x.Schedule.Reason).MaximumLength(200);
    }
}

public sealed class SaveCommandScheduleCommandHandler(ICommandJobsRepository repository, CommandJobInput input)
    : IRequestHandler<SaveCommandScheduleCommand, ApiResponse<CommandScheduleDto>>
{
    public async Task<ApiResponse<CommandScheduleDto>> Handle(SaveCommandScheduleCommand request, CancellationToken ct)
    {
        var denied = input.PermissionProblem(request.Schedule.CommandType);
        if (denied is not null) return ApiResponse<CommandScheduleDto>.FailResponse(denied);

        var (record, next, error) = await input.ScheduleAsync(request.Schedule, ct);
        if (record is null) return ApiResponse<CommandScheduleDto>.FailResponse(error ?? "The schedule is not complete.");

        var tenantId = input.TenantId;
        int id;
        if (request.Id is { } existing)
        {
            if (!await repository.UpdateScheduleAsync(tenantId, existing, record, next, ct))
                return ApiResponse<CommandScheduleDto>.FailResponse("Schedule not found.");
            id = existing;
        }
        else
        {
            id = await repository.InsertScheduleAsync(tenantId, record, next, input.UserId, ct);
        }

        var saved = await repository.GetScheduleAsync(tenantId, id, ct);
        return saved is null
            ? ApiResponse<CommandScheduleDto>.FailResponse("Schedule not found.")
            : ApiResponse<CommandScheduleDto>.SuccessResponse(saved, "Schedule saved.");
    }
}
