using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Subscriptions;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>Ends the session of the token that sends it. Works for a read-only company too.</summary>
[AllowWhileReadOnly]
public record StopImpersonationCommand : IRequest<ApiResponse<bool>>;

public class StopImpersonationCommandHandler(
    IImpersonationRepository repository,
    IImpersonationContext impersonation,
    ITenantContext tenantContext)
    : IRequestHandler<StopImpersonationCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(StopImpersonationCommand request, CancellationToken cancellationToken)
    {
        if (impersonation.SessionId is not { } sessionId || impersonation.ActorUserId is not { } actorUserId)
            return ApiResponse<bool>.FailResponse("There is no support session to end.");

        await repository.EndAsync(sessionId, tenantContext.GetRequiredTenantId(), actorUserId, cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true, "Support session ended.");
    }
}
