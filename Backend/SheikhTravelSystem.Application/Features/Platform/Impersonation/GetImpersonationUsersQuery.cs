using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Application.Features.Platform;

public record GetImpersonationUsersQuery(int TenantId) : IRequest<ApiResponse<IReadOnlyList<ImpersonationUserDto>>>;

public class GetImpersonationUsersQueryHandler(
    IImpersonationRepository repository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser)
    : IRequestHandler<GetImpersonationUsersQuery, ApiResponse<IReadOnlyList<ImpersonationUserDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<ImpersonationUserDto>>> Handle(
        GetImpersonationUsersQuery request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);

        // The platform company's own accounts are never a target.
        if (request.TenantId == PlatformTenant.Id)
            return ApiResponse<IReadOnlyList<ImpersonationUserDto>>.SuccessResponse([]);

        var rows = await repository.ListCandidatesAsync(request.TenantId, currentUser.UserId ?? 0, cancellationToken);
        IReadOnlyList<ImpersonationUserDto> users = rows
            .Select(r => new ImpersonationUserDto(r.UserId, r.FullName, r.Email, ((UserRole)r.Role).ToString()))
            .ToList();
        return ApiResponse<IReadOnlyList<ImpersonationUserDto>>.SuccessResponse(users);
    }
}
