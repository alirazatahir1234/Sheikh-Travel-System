using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.AI.Commands;

/// <summary>User pressed Cancel on an AI plan: discard the unconfirmed write. Nothing in the ERP changes.</summary>
public record CancelAiPendingActionCommand(int TenantId, int UserId, Guid SessionId)
    : IRequest<ApiResponse<bool>>;

public sealed class CancelAiPendingActionCommandHandler(IAiChatGateway chatGateway)
    : IRequestHandler<CancelAiPendingActionCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(
        CancelAiPendingActionCommand request, CancellationToken cancellationToken)
    {
        if (request.TenantId <= 0 || request.UserId <= 0)
            return ApiResponse<bool>.FailResponse("Tenant and user context are required.");
        if (request.SessionId == Guid.Empty)
            return ApiResponse<bool>.FailResponse("SessionId is required.");

        var removed = await chatGateway.CancelPendingActionAsync(
            request.TenantId, request.UserId, request.SessionId, cancellationToken);
        return ApiResponse<bool>.SuccessResponse(removed);
    }
}
