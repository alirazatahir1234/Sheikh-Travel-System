using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Application.Features.Subscriptions.GetPlanVersion;

/// <summary>One plan version for the editor, with what publishing it would change and who is affected.</summary>
public sealed record GetPlanVersionQuery(int PlanVersionId) : IRequest<ApiResponse<PlanVersionEditorDto>>;

public sealed record PlanVersionEditorDto(
    PlanVersionDto Version,
    PublishPreviewDto Publish,
    IReadOnlyList<PlanModuleOptionDto> ModuleOptions,
    IReadOnlyList<int> AllVersions);

public sealed class GetPlanVersionQueryHandler(ISubscriptionRepository repository, SubscriptionOperations operations)
    : IRequestHandler<GetPlanVersionQuery, ApiResponse<PlanVersionEditorDto>>
{
    public async Task<ApiResponse<PlanVersionEditorDto>> Handle(GetPlanVersionQuery request, CancellationToken ct)
    {
        operations.Context.Require(SubscriptionPermissions.View);

        var version = await repository.GetPlanVersionDetailAsync(request.PlanVersionId, ct)
                      ?? throw new NotFoundException("Plan version", request.PlanVersionId);
        var all = (await repository.GetPlanVersionsAsync(ct))
            .Where(v => string.Equals(v.PlanCode, version.PlanCode, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var published = all
            .Where(v => v.Status == SubscriptionPlanVersionSeed.StatusPublished && v.Id != version.Id)
            .OrderByDescending(v => v.Version)
            .FirstOrDefault();
        var tenants = published is null ? [] : await repository.GetTenantsOnVersionAsync(published.Id, ct);
        if (tenants.Count > 0)
            await operations.AuditReadAllAsync("PlanVersionTenants", tenants.Select(t => t.TenantId).ToList(), ct);

        var options = SubscriptionLabels.AssignableModules
            .OrderBy(SubscriptionLabels.ModuleSortOrder)
            .Select(code => new PlanModuleOptionDto(code, SubscriptionLabels.Module(code), SubscriptionLabels.ModuleGroup(code)))
            .ToList();

        return ApiResponse<PlanVersionEditorDto>.SuccessResponse(new PlanVersionEditorDto(
            version,
            new PublishPreviewDto(
                version.Version, published?.Version, SubscriptionViewBuilder.VersionChanges(version, published),
                tenants.Count, tenants.Select(t => t.TenantName).ToList()),
            options,
            all.Select(v => v.Version).OrderByDescending(v => v).ToList()));
    }
}
