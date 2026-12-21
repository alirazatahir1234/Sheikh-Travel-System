using System.Text.Json;
using FluentValidation;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

public record GetSecurityCatalogQuery(bool ActiveOnly = false)
    : IRequest<ApiResponse<IReadOnlyList<SecurityPolicyDefinitionDto>>>;

public record GetSecurityCompanyPoliciesQuery(int? TenantId = null)
    : IRequest<ApiResponse<IReadOnlyList<SecurityPolicyValueDto>>>;

public record UpdateSecurityCompanyPoliciesPayload(int? TenantId, IReadOnlyDictionary<string, string> Values);

public record UpdateSecurityCompanyPoliciesCommand(UpdateSecurityCompanyPoliciesPayload Payload)
    : IRequest<ApiResponse<bool>>;

public class UpdateSecurityCompanyPoliciesCommandValidator : AbstractValidator<UpdateSecurityCompanyPoliciesCommand>
{
    public UpdateSecurityCompanyPoliciesCommandValidator()
    {
        RuleFor(x => x.Payload.Values)
            .Must(values =>
            {
                if (values is null) return true;
                foreach (var kv in values)
                {
                    if (string.Equals(kv.Key, SecurityPolicyKeys.AuditLevel, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!AuditLevels.IsAllowed(kv.Value))
                            return false;
                    }
                }
                return true;
            })
            .WithMessage("Audit level must be Always, Errors or Critical.");
    }
}

public record GetMySecuritySummaryQuery : IRequest<ApiResponse<SecurityCompanySummaryDto>>;

public class GetSecurityCatalogQueryHandler(ISecurityEngine securityEngine)
    : IRequestHandler<GetSecurityCatalogQuery, ApiResponse<IReadOnlyList<SecurityPolicyDefinitionDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<SecurityPolicyDefinitionDto>>> Handle(
        GetSecurityCatalogQuery request, CancellationToken cancellationToken)
    {
        var catalog = await securityEngine.GetCatalogAsync(request.ActiveOnly, cancellationToken);
        return ApiResponse<IReadOnlyList<SecurityPolicyDefinitionDto>>.SuccessResponse(catalog);
    }
}

public class GetSecurityCompanyPoliciesQueryHandler(
    ISecurityEngine securityEngine,
    ITenantContext tenantContext,
    IPlatformScope platformScope)
    : IRequestHandler<GetSecurityCompanyPoliciesQuery, ApiResponse<IReadOnlyList<SecurityPolicyValueDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<SecurityPolicyValueDto>>> Handle(
        GetSecurityCompanyPoliciesQuery request, CancellationToken cancellationToken)
    {
        var tenantId = request.TenantId ?? tenantContext.GetRequiredTenantId();
        platformScope.EnsureTenantAccess(tenantId);
        var policies = await securityEngine.GetCompanyPoliciesAsync(tenantId, cancellationToken);
        return ApiResponse<IReadOnlyList<SecurityPolicyValueDto>>.SuccessResponse(policies);
    }
}

public class UpdateSecurityCompanyPoliciesCommandHandler(
    ISecurityEngine securityEngine,
    IAuditEngine auditEngine,
    ITenantContext tenantContext,
    IPlatformScope platformScope,
    ICurrentUserService currentUser)
    : IRequestHandler<UpdateSecurityCompanyPoliciesCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(
        UpdateSecurityCompanyPoliciesCommand request, CancellationToken cancellationToken)
    {
        var tenantId = request.Payload.TenantId ?? tenantContext.GetRequiredTenantId();
        platformScope.EnsureTenantAccess(tenantId);

        var values = request.Payload.Values ?? new Dictionary<string, string>();

        // Read the current state to detect which keys actually changed.
        var before = await securityEngine.GetEffectiveMapAsync(tenantId, cancellationToken);

        await securityEngine.SetCompanyPoliciesAsync(
            tenantId, values, currentUser.UserId, cancellationToken);

        // Build old/new diff for the keys that changed.
        var oldDiff = new Dictionary<string, string>();
        var newDiff = new Dictionary<string, string>();
        foreach (var (key, value) in values)
        {
            var oldVal = before.TryGetValue(key, out var prev) ? prev : null;
            var newVal = value;
            if (!string.Equals(oldVal, newVal, StringComparison.Ordinal))
            {
                if (oldVal is not null) oldDiff[key] = oldVal;
                newDiff[key] = newVal;
            }
        }

        if (newDiff.Count > 0)
        {
            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: "security.policy.update",
                EntityType: "SecurityPolicy",
                EntityId: tenantId,
                Action: "Update",
                OldValues: JsonSerializer.Serialize(oldDiff),
                NewValues: JsonSerializer.Serialize(newDiff),
                Success: true,
                Message: "Security policies updated",
                TenantId: tenantId,
                TargetTenantId: tenantId,
                FailPolicy: AuditFailPolicy.FailLoud), cancellationToken);
        }

        return ApiResponse<bool>.SuccessResponse(true, "Security policies updated.");
    }
}

public class GetMySecuritySummaryQueryHandler(
    ISecurityEngine securityEngine,
    ITenantContext tenantContext,
    IPlatformRepository platformRepository,
    ICurrentUserService currentUser)
    : IRequestHandler<GetMySecuritySummaryQuery, ApiResponse<SecurityCompanySummaryDto>>
{
    public async Task<ApiResponse<SecurityCompanySummaryDto>> Handle(
        GetMySecuritySummaryQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        DateTime? passwordChangedAt = null;
        if (currentUser.UserId is int userId)
            passwordChangedAt = await platformRepository.GetUserPasswordChangedAtAsync(userId, cancellationToken);

        var summary = await securityEngine.GetSafeSummaryAsync(tenantId, passwordChangedAt, cancellationToken);
        return ApiResponse<SecurityCompanySummaryDto>.SuccessResponse(summary);
    }
}
