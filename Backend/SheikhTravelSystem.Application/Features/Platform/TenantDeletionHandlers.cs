using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

/// <summary>Archives a company: hidden, its users blocked, its data kept.</summary>
public record DeleteTenantCommand(int Id, string? ConfirmName) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Archive";
    public string AuditEntityName => "Tenant";
    public int? AuditEntityId => Id;
}

/// <summary>Brings an archived company back, still suspended.</summary>
public record RestoreTenantCommand(int Id) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "Restore";
    public string AuditEntityName => "Tenant";
    public int? AuditEntityId => Id;
}

/// <summary>What a permanent delete of an archived company would remove and keep.</summary>
public record GetTenantPurgePreviewQuery(int Id) : IRequest<ApiResponse<TenantPurgePreviewDto>>;

/// <summary>Starts the permanent delete of an archived company. The work runs in the background.</summary>
public record PurgeTenantCommand(int Id, string? ConfirmName) : IRequest<ApiResponse<bool>>, IAuditableCommand
{
    public string AuditAction => "PurgeRequest";
    public string AuditEntityName => "Tenant";
    public int? AuditEntityId => Id;
}

public class DeleteTenantCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser) : IRequestHandler<DeleteTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteTenantCommand request, CancellationToken cancellationToken)
    {
        // HasPermission is true for this one only on a platform-tenant token.
        if (!platformScope.HasPermission(PlatformPermissions.TenantsManage))
            throw new ForbiddenException("Only platform staff can archive a company.");

        if (request.Id == PlatformTenant.Id)
            return ApiResponse<bool>.FailResponse("The platform company cannot be deleted.");

        if (request.Id == platformScope.TenantId)
            return ApiResponse<bool>.FailResponse("You cannot archive the company you are working in. Switch company first.");

        var tenant = await platformRepository.GetTenantDetailRowAsync(request.Id, cancellationToken);
        if (tenant is null) throw new NotFoundException("Tenant", request.Id);

        if (!TenantDeletionRules.NameMatches(request.ConfirmName, tenant.Name))
            return ApiResponse<bool>.FailResponse("The company name does not match.");

        var facts = await platformRepository.GetTenantDeletionProtectionFactsAsync(request.Id, cancellationToken);
        var protectedReason = TenantDeletionRules.WhyProtected(request.Id, facts);
        if (protectedReason is not null)
            return ApiResponse<bool>.FailResponse(protectedReason);

        return await platformRepository.SoftDeleteTenantAsync(request.Id, currentUser.UserId, cancellationToken)
            ? ApiResponse<bool>.SuccessResponse(true, "Company archived.")
            : ApiResponse<bool>.FailResponse("This company is already archived.");
    }
}

public class RestoreTenantCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope) : IRequestHandler<RestoreTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(RestoreTenantCommand request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsManage))
            throw new ForbiddenException("Only platform staff can restore a company.");

        return await platformRepository.RestoreTenantAsync(request.Id, cancellationToken)
            ? ApiResponse<bool>.SuccessResponse(true, "Company restored. It stays suspended until you activate it.")
            : ApiResponse<bool>.FailResponse("This company is not archived, or its permanent delete has already started.");
    }
}

public class GetTenantPurgePreviewQueryHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    ITenantPurgeService purgeService) : IRequestHandler<GetTenantPurgePreviewQuery, ApiResponse<TenantPurgePreviewDto>>
{
    public async Task<ApiResponse<TenantPurgePreviewDto>> Handle(GetTenantPurgePreviewQuery request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsDelete))
            throw new ForbiddenException("Only a Super Admin can permanently delete a company.");

        if (request.Id == PlatformTenant.Id)
            return ApiResponse<TenantPurgePreviewDto>.FailResponse("The platform company cannot be deleted.");

        var status = await platformRepository.GetTenantDeletionStatusAsync(request.Id, cancellationToken)
                     ?? throw new NotFoundException("Tenant", request.Id);
        if (!status.IsArchived)
            return ApiResponse<TenantPurgePreviewDto>.FailResponse("Archive the company first.");

        return ApiResponse<TenantPurgePreviewDto>.SuccessResponse(
            await purgeService.PreviewAsync(request.Id, cancellationToken));
    }
}

public class PurgeTenantCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    ITenantPurgeService purgeService) : IRequestHandler<PurgeTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(PurgeTenantCommand request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsDelete))
            throw new ForbiddenException("Only a Super Admin can permanently delete a company.");

        if (request.Id == PlatformTenant.Id)
            return ApiResponse<bool>.FailResponse("The platform company cannot be deleted.");

        if (request.Id == platformScope.TenantId)
            return ApiResponse<bool>.FailResponse("You cannot delete the company you are working in. Switch company first.");

        var status = await platformRepository.GetTenantDeletionStatusAsync(request.Id, cancellationToken)
                     ?? throw new NotFoundException("Tenant", request.Id);

        switch (status.State)
        {
            case null:
                return ApiResponse<bool>.FailResponse("Archive the company first.");
            case TenantDeletionState.Deleting:
                return ApiResponse<bool>.FailResponse("This company is already being deleted.");
            case TenantDeletionState.Deleted:
                return ApiResponse<bool>.FailResponse("This company is already deleted.");
        }

        if (!TenantDeletionRules.NameMatches(request.ConfirmName, status.Name))
            return ApiResponse<bool>.FailResponse("The company name does not match.");

        // Checked again: an invoice or a paid plan may have appeared after the company was archived.
        var facts = await platformRepository.GetTenantDeletionProtectionFactsAsync(request.Id, cancellationToken);
        var protectedReason = TenantDeletionRules.WhyProtected(request.Id, facts);
        if (protectedReason is not null)
            return ApiResponse<bool>.FailResponse(protectedReason);

        var preview = await purgeService.PreviewAsync(request.Id, cancellationToken);
        if (preview.Blockers.Count > 0)
            return ApiResponse<bool>.FailResponse("The delete cannot run: " + string.Join(" ", preview.Blockers));

        if (!await platformRepository.RequestTenantPurgeAsync(request.Id, currentUser.UserId, cancellationToken))
            return ApiResponse<bool>.FailResponse("This company is no longer archived, or its delete has already started.");

        purgeService.Wake();
        return ApiResponse<bool>.SuccessResponse(true, "Permanent delete started. It runs in the background.");
    }
}
