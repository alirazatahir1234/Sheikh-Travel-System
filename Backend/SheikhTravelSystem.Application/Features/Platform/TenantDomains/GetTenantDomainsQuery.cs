using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

public record GetTenantDomainsQuery(int TenantId) : IRequest<ApiResponse<IReadOnlyList<TenantDomainDto>>>;

public class GetTenantDomainsQueryHandler(ITenantDomainRepository domains, IPlatformScope platformScope)
    : IRequestHandler<GetTenantDomainsQuery, ApiResponse<IReadOnlyList<TenantDomainDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<TenantDomainDto>>> Handle(GetTenantDomainsQuery request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var rows = await domains.ListAsync(request.TenantId, cancellationToken);
        return ApiResponse<IReadOnlyList<TenantDomainDto>>.SuccessResponse(rows.Select(TenantDomainRules.ToDto).ToList());
    }
}
