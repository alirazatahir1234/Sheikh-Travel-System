using System.Security.Cryptography;
using MediatR;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Application.Features.Tenants;

public class ProvisionTenantCommandHandler(
    ITenantRepository tenantRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    ITenantProvisioningService provisioningService,
    IPlatformRepository platformRepository,
    SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionRepository subscriptions,
    SheikhTravelSystem.Application.Features.Subscriptions.ISubscriptionModuleSync moduleSync,
    ISecurityEngine securityEngine,
    IAdminInvitationService adminInvitations,
    ILogger<ProvisionTenantCommandHandler> logger)
    : IRequestHandler<ProvisionTenantCommand, ApiResponse<ProvisionTenantResult>>
{
    public async Task<ApiResponse<ProvisionTenantResult>> Handle(ProvisionTenantCommand request, CancellationToken cancellationToken)
    {
        if (!platformScope.HasPermission(PlatformPermissions.TenantsManage))
            return ApiResponse<ProvisionTenantResult>.FailResponse("Only platform operators can provision tenants.");

        var slug = request.Slug.Trim().ToLowerInvariant();
        if (await tenantRepository.SlugExistsAsync(slug, cancellationToken))
            return ApiResponse<ProvisionTenantResult>.FailResponse("Tenant slug already exists.");

        // Audit is always on for a new company: it is not a choice the Add Company form offers.
        // An invited administrator starts with a random password that is never shown or stored
        // anywhere but as its hash; the invitation link is how they set their own.
        var tenantId = await provisioningService.ProvisionAsync(
            request with
            {
                Slug = slug,
                IsAuditLoggingEnabled = true,
                AdminPassword = request.SendAdminInvitation
                    ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                    : request.AdminPassword
            },
            currentUser.UserId, cancellationToken);
        await ApplySecurityPoliciesAsync(tenantId, request, cancellationToken);
        // The new company gets its subscription on the published version of the chosen plan:
        // Trial when the plan has trial days, otherwise Active with its first invoice. The
        // modules picked in the wizard are kept; where they differ from the plan they are
        // recorded as overrides.
        var chosenModules = await platformRepository.GetTenantModuleCodesOrderedAsync(tenantId, cancellationToken);
        await subscriptions.InitialiseAsync(
            tenantId,
            new SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionSetup(
                request.PlanName,
                SheikhTravelSystem.Application.Features.Subscriptions.Rules.BillingCycleText.ParseOr(request.BillingCycle),
                request.MaxGpsDevices,
                string.Equals(request.Status, "Pending", StringComparison.OrdinalIgnoreCase)
                    ? SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionSetupMode.Pending
                    : SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionSetupMode.Provisioned,
                chosenModules.Count > 0 ? chosenModules : null),
            new SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionActor(
                SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionActor.TypePlatform,
                currentUser.UserId, currentUser.UserId is { } id ? $"User {id}" : "Platform"),
            DateTimeOffset.UtcNow,
            cancellationToken);
        await moduleSync.SyncAsync(tenantId, cancellationToken);

        if (!request.SendAdminInvitation)
            return ApiResponse<ProvisionTenantResult>.SuccessResponse(
                new ProvisionTenantResult(tenantId, ProvisionTenantResult.InvitationNotRequested), "Tenant provisioned.");

        return await InviteAdministratorAsync(tenantId, request, cancellationToken)
            ? ApiResponse<ProvisionTenantResult>.SuccessResponse(
                new ProvisionTenantResult(tenantId, ProvisionTenantResult.InvitationSent),
                "Tenant provisioned. The administrator has been emailed a link to set their password.")
            : ApiResponse<ProvisionTenantResult>.SuccessResponse(
                new ProvisionTenantResult(tenantId, ProvisionTenantResult.InvitationFailed),
                "Tenant provisioned, but the invitation email could not be sent. Reset the administrator's password from the company page.");
    }

    private async Task<bool> InviteAdministratorAsync(
        int tenantId, ProvisionTenantCommand request, CancellationToken cancellationToken)
    {
        try
        {
            return await adminInvitations.InviteAsync(tenantId, request.AdminEmail, request.Name.Trim(), cancellationToken);
        }
        catch (Exception ex)
        {
            // The company exists whatever happens to the email; the operator is told it did not go out.
            logger.LogError(ex, "The administrator invitation for new tenant {TenantId} failed", tenantId);
            return false;
        }
    }

    /// <summary>
    /// The provisioning service stores the security choices in the legacy TenantSecuritySettings row.
    /// Sign-in and the audit engine read TenantSecurityPolicies, so the same choices are written
    /// there; without this a new company runs on the policy defaults (no password expiry).
    /// </summary>
    private async Task ApplySecurityPoliciesAsync(
        int tenantId, ProvisionTenantCommand request, CancellationToken cancellationToken)
    {
        try
        {
            await securityEngine.SetCompanyPoliciesAsync(
                tenantId,
                TenantSecurityPolicyValues.From(
                    request.IsMfaRequired, request.PasswordExpiryDays, request.SessionTimeoutMinutes,
                    request.IsGdprEnabled, isAuditLoggingEnabled: true, request.IsVatEnabled),
                currentUser.UserId,
                cancellationToken);
        }
        catch (Exception ex)
        {
            // The company already exists; failing here would leave the operator with a
            // half-reported create. It keeps the policy defaults until security is saved again.
            logger.LogError(ex, "Security policies were not written for new tenant {TenantId}", tenantId);
        }
    }
}
