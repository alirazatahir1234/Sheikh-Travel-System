using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

public record SetPrimaryTenantDomainCommand(int TenantId, int DomainId) : IRequest<ApiResponse<bool>>;

public class SetPrimaryTenantDomainCommandHandler(ITenantDomainRepository domains, IPlatformScope platformScope)
    : IRequestHandler<SetPrimaryTenantDomainCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(SetPrimaryTenantDomainCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        return await domains.SetPrimaryAsync(request.TenantId, request.DomainId, cancellationToken)
            ? ApiResponse<bool>.SuccessResponse(true, "Primary domain updated.")
            : ApiResponse<bool>.FailResponse("Only a verified domain of this company can be primary.");
    }
}
