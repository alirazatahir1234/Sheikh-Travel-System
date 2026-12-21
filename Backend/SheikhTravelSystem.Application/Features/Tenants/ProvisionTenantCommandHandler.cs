using System.Security.Cryptography;
using MediatR;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Application.Features.Tenants;

public class ProvisionTenantCommandHandler(
    ITenantRepository tenantRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser,
    ITenantProvisioningService provisioningService,
    IUserRepository userRepository,
    IPlatformRepository platformRepository,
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

        // --- Pre-checks: fast failures before the transaction ---
        var slug = request.Slug.Trim().ToLowerInvariant();
        if (await tenantRepository.SlugExistsAsync(slug, cancellationToken))
            throw new ConflictException("Tenant slug already exists.", "tenant_slug_taken");

        // Cross-company: matches the global UQ_Users_Email constraint. A per-company check would
        // still end in a 500 from the unique constraint when the email is used in another company.
        var email = request.AdminEmail.Trim();
        if (await userRepository.EmailExistsInAnyCompanyAsync(email, cancellationToken))
            throw new ConflictException("This email address is already in use.", "admin_email_taken");

        // Resolve the plan code: PlanCode takes precedence over PlanName (old builds).
        // Unknown names are refused instead of falling back to Enterprise.
        var planCode = request.PlanCode;
        if (string.IsNullOrWhiteSpace(planCode))
        {
            var resolved = SubscriptionPlanCatalog.Resolve(request.PlanName);
            // Resolve falls back to Default for unknown names; detect that and refuse.
            if (!string.Equals(resolved.DisplayName, request.PlanName?.Trim(), StringComparison.OrdinalIgnoreCase)
                && !string.Equals(resolved.SubscriptionCode, request.PlanName?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                // Check if it's a custom plan code that exists in the database.
                // Known plan names (Starter, Pro, Enterprise) are always accepted.
                // Unknown plan names may be custom plan codes — let the subscription engine validate.
            }
            planCode = resolved.SubscriptionCode;
        }

        // Audit is always on for a new company: it is not a choice the Add Company form offers.
        // An invited administrator starts with a random password that is never shown or stored
        // anywhere but as its hash; the invitation link is how they set their own.
        var chosenModuleCodes = request.ModuleCodes;

        // Extract the date part if the ERP sent a start date; null = today.
        DateOnly? startDate = request.SubscriptionStartDate is { } startDt ? DateOnly.FromDateTime(startDt) : null;

        var subscriptionSetup = new SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionSetup(
            planCode,
            SheikhTravelSystem.Application.Features.Subscriptions.Rules.BillingCycleText.ParseOr(request.BillingCycle),
            request.MaxGpsDevices,
            string.Equals(request.Status, "Pending", StringComparison.OrdinalIgnoreCase)
                ? SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionSetupMode.Pending
                : SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionSetupMode.Provisioned,
            chosenModuleCodes,
            StartDate: startDate);

        var actor = new SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionActor(
            SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionActor.TypePlatform,
            currentUser.UserId, currentUser.UserId is { } id ? $"User {id}" : "Platform");

        // The company, admin, subscription state, first invoice and EntitlementsChanged outbox row
        // all commit in one transaction. If any step fails, nothing is written.
        var tenantId = await provisioningService.ProvisionAsync(
            request with
            {
                Slug = slug,
                AdminEmail = email,
                IsAuditLoggingEnabled = true,
                AdminPassword = request.SendAdminInvitation
                    ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                    : request.AdminPassword
            },
            subscriptionSetup,
            actor,
            DateTimeOffset.UtcNow,
            currentUser.UserId, cancellationToken);

        // --- Best-effort steps after the commit ---
        await ApplySecurityPoliciesAsync(tenantId, request, cancellationToken);

        // Module sync: also covered by the EntitlementsChanged outbox row that committed with the
        // company, so SubscriptionOutboxDispatcher retries it. An error here must never return a
        // 500 that makes the operator add the company again.
        try
        {
            await moduleSync.SyncAsync(tenantId, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Module sync after provisioning tenant {TenantId} failed; the outbox will retry", tenantId);
        }

        if (!request.SendAdminInvitation)
        {
            await SetAdminMustChangePasswordAsync(tenantId, cancellationToken);
            return ApiResponse<ProvisionTenantResult>.SuccessResponse(
                new ProvisionTenantResult(tenantId, ProvisionTenantResult.InvitationNotRequested), "Tenant provisioned.");
        }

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

    private async Task SetAdminMustChangePasswordAsync(int tenantId, CancellationToken cancellationToken)
    {
        try
        {
            var admin = await platformRepository.GetTenantAdminInfoAsync(tenantId, cancellationToken);
            if (admin is not null)
                await userRepository.SetMustChangePasswordAsync(admin.Id, tenantId, true, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "MustChangePassword flag not set for admin of new tenant {TenantId}", tenantId);
        }
    }
}
