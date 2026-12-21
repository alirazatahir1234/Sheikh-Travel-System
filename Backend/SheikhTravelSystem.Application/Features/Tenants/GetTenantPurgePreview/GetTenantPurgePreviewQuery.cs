using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Application.Features.Tenants.GetTenantPurgePreview;

/// <summary>What a permanent delete of an archived company would remove and keep.</summary>
public record GetTenantPurgePreviewQuery(int TenantId) : IRequest<ApiResponse<TenantPurgePreviewDto>>;

public class GetTenantPurgePreviewQueryHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    ITenantPurgeService purgeService)
    : IRequestHandler<GetTenantPurgePreviewQuery, ApiResponse<TenantPurgePreviewDto>>
{
    public async Task<ApiResponse<TenantPurgePreviewDto>> Handle(GetTenantPurgePreviewQuery request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsDelete))
            throw new ForbiddenException("Only a Super Admin can permanently delete a company.");

        if (request.TenantId == PlatformTenant.Id)
            return ApiResponse<TenantPurgePreviewDto>.FailResponse("The platform company cannot be deleted.");

        var status = await platformRepository.GetTenantDeletionStatusAsync(request.TenantId, cancellationToken)
            ?? throw new NotFoundException("Tenant", request.TenantId);
        if (!status.IsArchived)
            return ApiResponse<TenantPurgePreviewDto>.FailResponse("Archive the company first.");

        return ApiResponse<TenantPurgePreviewDto>.SuccessResponse(
            await purgeService.PreviewAsync(request.TenantId, cancellationToken));
    }
}
