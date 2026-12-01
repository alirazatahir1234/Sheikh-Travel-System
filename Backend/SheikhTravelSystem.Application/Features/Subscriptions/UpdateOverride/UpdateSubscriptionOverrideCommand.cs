using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.UpdateOverride;

public enum OverrideUpdate
{
    Approve,
    Reject,
    Remove,
    SetExpiry
}

/// <summary>Approve or reject a pending override, remove an active one, or change its end date.</summary>
public sealed record UpdateSubscriptionOverrideCommand(
    int TenantId,
    int OverrideId,
    OverrideUpdate Update,
    string Reason,
    DateOnly? ExpiresOn = null) : IRequest<ApiResponse<bool>>;

public sealed class UpdateSubscriptionOverrideCommandValidator : AbstractValidator<UpdateSubscriptionOverrideCommand>
{
    public UpdateSubscriptionOverrideCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.OverrideId).GreaterThan(0);
        RuleFor(x => x.Update).IsInEnum();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("A reason is required.").MaximumLength(500)
            .When(x => x.Update != OverrideUpdate.Approve);
    }
}

public sealed class UpdateSubscriptionOverrideCommandHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<UpdateSubscriptionOverrideCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateSubscriptionOverrideCommand request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.Override);
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "Approved" : request.Reason.Trim();

        switch (request.Update)
        {
            case OverrideUpdate.Approve:
                await repository.ApproveOverrideAsync(request.TenantId, request.OverrideId, context.Actor, ct);
                break;
            case OverrideUpdate.Reject:
                await repository.CloseOverrideAsync(request.TenantId, request.OverrideId, OverrideRecord.StatusRejected, reason, context.Actor, ct);
                break;
            case OverrideUpdate.Remove:
                await repository.CloseOverrideAsync(request.TenantId, request.OverrideId, OverrideRecord.StatusRemoved, reason, context.Actor, ct);
                break;
            case OverrideUpdate.SetExpiry:
                await repository.SetOverrideExpiryAsync(request.TenantId, request.OverrideId, request.ExpiresOn, reason, context.Actor, ct);
                break;
        }

        await operations.AfterChangeAsync(request.TenantId, ct);
        await operations.AuditWriteAsync(request.TenantId, $"Override{request.Update}", reason,
            new { overrideId = request.OverrideId, request.ExpiresOn }, ct);
        return ApiResponse<bool>.SuccessResponse(true, request.Update switch
        {
            OverrideUpdate.Approve => "Override approved.",
            OverrideUpdate.Reject => "Override rejected.",
            OverrideUpdate.Remove => "Override removed.",
            _ => "End date changed."
        });
    }
}
