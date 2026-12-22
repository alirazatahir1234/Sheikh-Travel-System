using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Settings;

namespace SheikhTravelSystem.Application.Features.Notifications.Queries;

/// <summary>Is the company's daily failure email on.</summary>
public record GetFailureDigestQuery(int TenantId) : IRequest<ApiResponse<bool>>;

public class GetFailureDigestQueryHandler(ISettingsRepository settings)
    : IRequestHandler<GetFailureDigestQuery, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(GetFailureDigestQuery request, CancellationToken cancellationToken)
    {
        var values = await settings.GetByCategoryAsync(request.TenantId, SettingsCategories.Notifications, cancellationToken);
        return ApiResponse<bool>.SuccessResponse(
            values.TryGetValue(NotificationFailureDigest.SettingKey, out var v)
            && string.Equals(v, "true", StringComparison.OrdinalIgnoreCase));
    }
}
