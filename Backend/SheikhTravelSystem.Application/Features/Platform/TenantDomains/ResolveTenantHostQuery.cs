using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>
/// Anonymous: which company does this host belong to? Only verified domains of active
/// companies resolve; returns slug and display name only (what the sign-in page shows anyway).
/// </summary>
public record ResolveTenantHostQuery(string? Host) : IRequest<ApiResponse<ResolvedTenantHost?>>;

public class ResolveTenantHostQueryHandler(ITenantDomainRepository domains)
    : IRequestHandler<ResolveTenantHostQuery, ApiResponse<ResolvedTenantHost?>>
{
    public async Task<ApiResponse<ResolvedTenantHost?>> Handle(ResolveTenantHostQuery request, CancellationToken cancellationToken)
    {
        var host = TenantDomainRules.Normalize(request.Host);
        if (host is null || TenantDomainRules.IsReserved(host))
            return ApiResponse<ResolvedTenantHost?>.SuccessResponse(null);
        var resolved = await domains.ResolveVerifiedHostAsync(host, cancellationToken);
        return ApiResponse<ResolvedTenantHost?>.SuccessResponse(resolved);
    }
}
