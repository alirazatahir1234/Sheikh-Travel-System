using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

public class SetTenantStatusCommandValidator : AbstractValidator<SetTenantStatusCommand>
{
    public SetTenantStatusCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        // A suspension blocks every user of the company: the operator must say why.
        RuleFor(x => x.Reason)
            .Must(r => !string.IsNullOrWhiteSpace(r) && r.Trim().Length >= 5)
            .When(x => !x.Activate)
            .WithMessage("Give a reason of at least 5 characters for suspending the company.");
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public class SetTenantStatusCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    IAuditEngine auditEngine)
    : IRequestHandler<SetTenantStatusCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(SetTenantStatusCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var wasActive = await platformRepository.SetTenantStatusAsync(
            request.TenantId, request.Activate, request.Activate ? null : reason, currentUser.UserId, cancellationToken)
            ?? throw new NotFoundException("Tenant", request.TenantId);

        await auditEngine.RecordAsync(new AuditEventWrite(
            EventKey: request.Activate ? AuditEventKeys.TenantActivate : AuditEventKeys.TenantSuspend,
            EntityType: "Tenant",
            EntityId: request.TenantId,
            Action: request.Activate ? "Activate" : "Suspend",
            OldValues: System.Text.Json.JsonSerializer.Serialize(new { isActive = wasActive }),
            NewValues: System.Text.Json.JsonSerializer.Serialize(new { isActive = request.Activate, reason }),
            Success: true,
            Message: request.Activate
                ? "Company re-activated"
                : $"Company suspended: {reason}",
            TenantId: request.TenantId,
            TargetTenantId: request.TenantId,
            UserId: currentUser.UserId), cancellationToken);

        return ApiResponse<bool>.SuccessResponse(true, request.Activate ? "Company activated." : "Company suspended.");
    }
}
