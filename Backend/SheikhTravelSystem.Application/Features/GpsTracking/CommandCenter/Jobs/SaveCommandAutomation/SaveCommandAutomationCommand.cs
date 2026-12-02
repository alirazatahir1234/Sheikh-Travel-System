using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.GpsTracking.CommandCenter.Jobs.SaveCommandAutomation;

/// <summary>
/// Creates an automation (Id null) or changes one. A critical command (immobilise, relay) is
/// allowed but every run of it waits for a person's approval and still passes the speed interlock.
/// </summary>
public sealed record SaveCommandAutomationCommand(int? Id, SaveCommandAutomationDto Automation)
    : IRequest<ApiResponse<CommandAutomationDto>>, IAuditableCommand
{
    public string AuditAction => Id is null ? "Create" : "Update";
    public string AuditEntityName => "GpsCommandAutomation";
    public int? AuditEntityId => Id;
}

public sealed class SaveCommandAutomationCommandValidator : AbstractValidator<SaveCommandAutomationCommand>
{
    public SaveCommandAutomationCommandValidator()
    {
        RuleFor(x => x.Automation).NotNull();
        RuleFor(x => x.Automation.Name).NotEmpty().WithMessage("Give the automation a name.").MaximumLength(100);
        RuleFor(x => x.Automation.Trigger).IsInEnum();
        RuleFor(x => x.Automation.CommandType)
            .Must(CommandAutomationRules.AllowedCommand)
            .WithMessage("This command cannot be automated.");
        RuleFor(x => x.Automation.OfflineHours).InclusiveBetween(1, 24 * 7).When(x => x.Automation.OfflineHours.HasValue);
        RuleFor(x => x.Automation.RentalGraceHours).InclusiveBetween(0, 24 * 30).When(x => x.Automation.RentalGraceHours.HasValue);
        RuleFor(x => x.Automation.RepeatEveryMinutes).InclusiveBetween(1, 24 * 60).When(x => x.Automation.RepeatEveryMinutes.HasValue);
        RuleFor(x => x.Automation.RepeatForMinutes).InclusiveBetween(1, 24 * 60).When(x => x.Automation.RepeatForMinutes.HasValue);
        RuleFor(x => x.Automation)
            .Must(a => a.RepeatEveryMinutes is null || a.RepeatForMinutes is null || a.RepeatEveryMinutes <= a.RepeatForMinutes)
            .WithMessage("The repeat interval must be shorter than how long it repeats.");
        RuleFor(x => x.Automation)
            .Must(a => !(a.RepeatEveryMinutes is > 0 && CommandAutomationRules.NeedsApproval(a.CommandType)))
            .WithMessage("Immobilise and relay commands cannot repeat; each one needs approval.");
        RuleFor(x => x.Automation.Reason).MaximumLength(200);
    }
}

public sealed class SaveCommandAutomationCommandHandler(ICommandJobsRepository repository, CommandJobInput input)
    : IRequestHandler<SaveCommandAutomationCommand, ApiResponse<CommandAutomationDto>>
{
    public async Task<ApiResponse<CommandAutomationDto>> Handle(SaveCommandAutomationCommand request, CancellationToken ct)
    {
        var denied = input.PermissionProblem(request.Automation.CommandType);
        if (denied is not null) return ApiResponse<CommandAutomationDto>.FailResponse(denied);

        var (record, error) = await input.AutomationAsync(request.Automation, ct);
        if (record is null) return ApiResponse<CommandAutomationDto>.FailResponse(error ?? "The automation is not complete.");

        var tenantId = input.TenantId;
        int id;
        if (request.Id is { } existing)
        {
            if (!await repository.UpdateAutomationAsync(tenantId, existing, record, ct))
                return ApiResponse<CommandAutomationDto>.FailResponse("Automation not found.");
            id = existing;
        }
        else
        {
            id = await repository.InsertAutomationAsync(tenantId, record, input.UserId, ct);
        }

        var saved = await repository.GetAutomationAsync(tenantId, id, ct);
        return saved is null
            ? ApiResponse<CommandAutomationDto>.FailResponse("Automation not found.")
            : ApiResponse<CommandAutomationDto>.SuccessResponse(saved, "Automation saved.");
    }
}
