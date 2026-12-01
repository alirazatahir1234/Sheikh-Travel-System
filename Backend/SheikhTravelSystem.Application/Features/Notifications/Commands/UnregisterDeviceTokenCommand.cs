using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.Notifications.Commands;

/// <summary>
/// Sign-out: stop push to this phone for the caller only. Built by the controller from the
/// JWT tenant and user, never model-bound. Lives under Features.Notifications so a read-only
/// company can still sign out cleanly.
/// </summary>
public record UnregisterDeviceTokenCommand(int TenantId, int UserId, string Token) : IRequest<ApiResponse<bool>>;

public class UnregisterDeviceTokenCommandValidator : AbstractValidator<UnregisterDeviceTokenCommand>
{
    public UnregisterDeviceTokenCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.UserId).GreaterThan(0);
        RuleFor(x => x.Token).NotEmpty().MaximumLength(512);
    }
}

public class UnregisterDeviceTokenCommandHandler(IDeviceTokenService deviceTokens)
    : IRequestHandler<UnregisterDeviceTokenCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UnregisterDeviceTokenCommand request, CancellationToken cancellationToken)
    {
        // Idempotent: whether a row changed is not revealed to the caller.
        await deviceTokens.DeactivateAsync(
            request.TenantId, request.UserId, request.Token.Trim(), cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true, "Device unregistered.");
    }
}
