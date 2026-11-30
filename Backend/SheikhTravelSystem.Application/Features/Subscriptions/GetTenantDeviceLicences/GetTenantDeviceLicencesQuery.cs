using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetTenantDeviceLicences;

/// <summary>The licence of every GPS device of one company, with the counts above the table.</summary>
public sealed record GetTenantDeviceLicencesQuery(int TenantId) : IRequest<ApiResponse<DeviceLicencesPageDto>>;

public sealed class GetTenantDeviceLicencesQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetTenantDeviceLicencesQuery, ApiResponse<DeviceLicencesPageDto>>
{
    public async Task<ApiResponse<DeviceLicencesPageDto>> Handle(GetTenantDeviceLicencesQuery request, CancellationToken ct)
    {
        var context = operations.Context;
        context.Require(SubscriptionPermissions.View);

        var utcNow = context.UtcNow;
        var state = await repository.EnsureAsync(request.TenantId, utcNow, ct);
        var rows = await repository.GetDeviceLicencesAsync(request.TenantId, state.CurrentPeriodEnd, ct);

        var active = rows.Count(r => r.Status == "Active");
        var offlineSince = utcNow.UtcDateTime.AddHours(-24);
        var dto = new DeviceLicencesPageDto(
            active,
            rows.Count(r => r.Status == "Suspended"),
            rows.Count(r => r.Status == "Deactivated"),
            state.LicensedUnits,
            Math.Max(0, state.LicensedUnits - active),
            rows.Count(r => r.Status == "Active" && (r.LastDataAtUtc is null || r.LastDataAtUtc < offlineSince)),
            rows);

        await operations.AuditReadAsync(request.TenantId, "ViewDeviceLicences", ct);
        return ApiResponse<DeviceLicencesPageDto>.SuccessResponse(dto);
    }
}
