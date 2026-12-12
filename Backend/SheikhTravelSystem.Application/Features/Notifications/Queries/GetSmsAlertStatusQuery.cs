using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Application.Features.Notifications.Queries;

/// <summary>
/// Can alert SMS reach the caller's own number, and if not, why. Tenant and user come from the
/// JWT in the controller, never from the request.
/// </summary>
public record GetSmsAlertStatusQuery(int TenantId, int UserId) : IRequest<ApiResponse<SmsAlertStatusDto>>;

public class GetSmsAlertStatusQueryHandler(ISmsAlertService smsAlerts)
    : IRequestHandler<GetSmsAlertStatusQuery, ApiResponse<SmsAlertStatusDto>>
{
    public async Task<ApiResponse<SmsAlertStatusDto>> Handle(
        GetSmsAlertStatusQuery request, CancellationToken cancellationToken)
        => ApiResponse<SmsAlertStatusDto>.SuccessResponse(
            await smsAlerts.GetStatusAsync(request.TenantId, request.UserId, cancellationToken));
}
