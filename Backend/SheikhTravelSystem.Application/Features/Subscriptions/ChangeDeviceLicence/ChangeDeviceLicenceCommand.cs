using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.ChangeDeviceLicence;

/// <summary>Activate, suspend or deactivate the licence of one GPS device.</summary>
public sealed record ChangeDeviceLicenceCommand(
    int TenantId,
    int LicenceId,
    string Action,
    string Reason,
    string? Note,
    bool StopBilling,
    DateOnly? ResumeOn) : IRequest<ApiResponse<bool>>;

public sealed class ChangeDeviceLicenceCommandValidator : AbstractValidator<ChangeDeviceLicenceCommand>
{
    private static readonly string[] Actions = ["Activate", "Suspend", "Deactivate"];

    public ChangeDeviceLicenceCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.LicenceId).GreaterThan(0);
        RuleFor(x => x.Action).Must(a => Actions.Contains(a)).WithMessage("Unknown licence action.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("A reason is required.").MaximumLength(300);
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.ResumeOn)
            .Must(d => d is null || d > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1))
            .WithMessage("The resume date cannot be in the past.");
    }
}

public sealed class ChangeDeviceLicenceCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<ChangeDeviceLicenceCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(ChangeDeviceLicenceCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.DeviceLicence);

        await repository.EnsureAsync(request.TenantId, context.UtcNow, ct);
        await repository.ChangeDeviceLicenceAsync(
            request.TenantId, request.LicenceId,
            new DeviceLicenceChange(request.Action, request.Reason.Trim(), request.Note?.Trim(), request.StopBilling, request.ResumeOn),
            context.Actor, context.UtcNow, ct);
        await operations.AfterChangeAsync(request.TenantId, ct);
        await operations.AuditWriteAsync(request.TenantId, $"DeviceLicence{request.Action}", request.Reason,
            new { licenceId = request.LicenceId, request.ResumeOn, request.StopBilling }, ct);

        return ApiResponse<bool>.SuccessResponse(true, request.Action switch
        {
            "Suspend" => "Licence suspended.",
            "Deactivate" => "Licence deactivated.",
            _ => "Licence activated."
        });
    }
}
