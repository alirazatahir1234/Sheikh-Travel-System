using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

public record RemoveTenantDomainCommand(int TenantId, int DomainId) : IRequest<ApiResponse<bool>>;

public class RemoveTenantDomainCommandHandler(
    ITenantDomainRepository domains,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    IAuditEngine auditEngine)
    : IRequestHandler<RemoveTenantDomainCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(RemoveTenantDomainCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var domain = await domains.GetAsync(request.TenantId, request.DomainId, cancellationToken)
            ?? throw new NotFoundException("TenantDomain", request.DomainId);

        await domains.DeleteAsync(request.TenantId, domain.Id, cancellationToken);

        await auditEngine.RecordAsync(new AuditEventWrite(
            EventKey: AuditEventKeys.DomainRemove,
            EntityType: "TenantDomain",
            EntityId: domain.Id,
            Action: "Remove",
            OldValues: System.Text.Json.JsonSerializer.Serialize(new { domain.Hostname, domain.Status, domain.IsPrimary }),
            Success: true,
            Message: $"Custom domain {domain.Hostname} removed",
            TenantId: request.TenantId,
            TargetTenantId: request.TenantId,
            UserId: currentUser.UserId), cancellationToken);

        return ApiResponse<bool>.SuccessResponse(true, "Domain removed.");
    }
}
