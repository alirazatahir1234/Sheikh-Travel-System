using System.Text.Json;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Application.Features.Platform;

public record WorkspaceDefinitionDto(
    string WorkspaceKey,
    string DisplayName,
    string? Description,
    string? Category,
    string? Icon,
    string HomeRoute,
    int SortOrder,
    bool Visible,
    bool IsActive,
    bool IsMobileSupported,
    IReadOnlyList<string> ModuleKeys,
    string? FeatureKey,
    string? DefaultDashboardKey,
    bool IsEnabled = true,
    bool CanToggle = true);

public record CompanyWorkspaceDto(
    string WorkspaceKey,
    string DisplayName,
    string? Description,
    string? Category,
    string? Icon,
    string HomeRoute,
    bool IsEnabled,
    bool IsMobileSupported,
    IReadOnlyList<string> ModuleKeys,
    string? DefaultDashboardKey,
    bool CanToggle);

public record ResolvedWorkspaceDto(
    string Key,
    string DisplayName,
    string HomeRoute,
    string? Icon,
    string? DefaultDashboardKey,
    string Source,
    IReadOnlyList<string> ModuleKeys,
    bool IsMobileSupported = false);

public record UpdateWorkspaceDefinitionPayload(
    string DisplayName,
    string? Description,
    string? Category,
    string? Icon,
    string HomeRoute,
    int SortOrder,
    bool Visible,
    bool IsActive,
    bool IsMobileSupported,
    IReadOnlyList<string>? ModuleKeys,
    string? FeatureKey,
    string? DefaultDashboardKey);

public record CreateWorkspaceDefinitionPayload(
    string WorkspaceKey,
    string DisplayName,
    string? Description,
    string? Category,
    string? Icon,
    string HomeRoute,
    int SortOrder,
    bool Visible,
    bool IsMobileSupported,
    IReadOnlyList<string>? ModuleKeys,
    string? FeatureKey,
    string? DefaultDashboardKey);

public record GetWorkspaceCatalogQuery : IRequest<ApiResponse<IReadOnlyList<WorkspaceDefinitionDto>>>;
public record GetCompanyWorkspacesQuery(int? TenantId = null) : IRequest<ApiResponse<IReadOnlyList<CompanyWorkspaceDto>>>;
public record GetMyWorkspaceQuery : IRequest<ApiResponse<ResolvedWorkspaceDto>>;
public record SetCompanyWorkspacesCommand(int TenantId, IReadOnlyList<string> EnabledWorkspaceKeys)
    : IRequest<ApiResponse<bool>>;
public record UpdateWorkspaceDefinitionCommand(string Key, UpdateWorkspaceDefinitionPayload Payload)
    : IRequest<ApiResponse<bool>>;
public record CreateWorkspaceDefinitionCommand(CreateWorkspaceDefinitionPayload Payload)
    : IRequest<ApiResponse<string>>;
public record DeactivateWorkspaceDefinitionCommand(string Key) : IRequest<ApiResponse<bool>>;

public static class WorkspaceBuilderQueries
{
    public sealed record WorkspaceRow(
        string WorkspaceKey,
        string DisplayName,
        string? Description,
        string? Category,
        string? Icon,
        string HomeRoute,
        int SortOrder,
        bool Visible,
        bool IsActive,
        bool IsMobileSupported,
        string? ModuleKeysJson,
        string? FeatureKey,
        string? DefaultDashboardKey);

    public static IReadOnlyList<string> ParseModuleKeys(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<string>();
        try
        {
            var list = JsonSerializer.Deserialize<List<string>>(json);
            return list?
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()
                ?? (IReadOnlyList<string>)Array.Empty<string>();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public static string? SerializeModuleKeys(IReadOnlyList<string>? keys)
    {
        if (keys is null || keys.Count == 0) return null;
        var cleaned = keys
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return cleaned.Count == 0 ? null : JsonSerializer.Serialize(cleaned);
    }

    public static bool IsCompanyEnabled(
        string workspaceKey,
        IReadOnlyDictionary<string, bool> flags)
    {
        if (flags.Count == 0) return true; // soft: no rows → all enabled
        if (!flags.TryGetValue(workspaceKey, out var enabled)) return true; // unmapped → pass
        return enabled;
    }

    public static string RoleHint(string? roleCode)
    {
        var code = (roleCode ?? string.Empty).ToUpperInvariant();
        return code switch
        {
            "SUPER_ADMIN" => "platform",
            "TENANT_ADMIN" => "company",
            "OWNER" => "fleet",
            "FLEET_MANAGER" => "fleet",
            "DRIVER_MANAGER" => "drivers",
            "DISPATCHER" => "trips",
            "GPS_OPERATOR" => "fleet",
            "ACCOUNTANT" => "finance",
            "DRIVER" => "driver",
            _ => "home"
        };
    }

    /// <summary>
    /// When a user has multiple roles (e.g. SUPER_ADMIN + FLEET_MANAGER), prefer the
    /// highest-privilege code (SortOrder / role code), never numeric Role.Id order.
    /// </summary>
    public static string? PreferElevatedRoleCode(string? profileRoleCode, IEnumerable<string>? roleCodes)
    {
        var combined = new List<string>();
        if (!string.IsNullOrWhiteSpace(profileRoleCode))
            combined.Add(profileRoleCode.Trim());
        if (roleCodes is not null)
            combined.AddRange(roleCodes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()));

        return RoleCodePriority.SelectPrimary(combined);
    }

    public static ResolvedWorkspaceDto Resolve(
        IReadOnlyList<WorkspaceRow> catalog,
        IReadOnlyDictionary<string, bool> flags,
        string? userDefaultKey,
        string? userHomeRoute,
        string? roleCode)
    {
        WorkspaceRow? Pick(string? key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            var row = catalog.FirstOrDefault(c =>
                c.IsActive && c.Visible &&
                string.Equals(c.WorkspaceKey, key, StringComparison.OrdinalIgnoreCase));
            if (row is null) return null;
            if (!IsCompanyEnabled(row.WorkspaceKey, flags)) return null;
            return row;
        }

        var source = "default";
        var selected = Pick(userDefaultKey);
        if (selected is not null)
            source = "user";
        else
        {
            selected = Pick(RoleHint(roleCode));
            if (selected is not null)
                source = "role";
            else
            {
                selected = Pick("home") ?? catalog.FirstOrDefault(c => c.IsActive && c.Visible && IsCompanyEnabled(c.WorkspaceKey, flags));
                source = "default";
            }
        }

        if (selected is null)
        {
            return new ResolvedWorkspaceDto(
                "home",
                "Home",
                string.IsNullOrWhiteSpace(userHomeRoute) ? "/dashboard" : userHomeRoute!,
                "home",
                null,
                source,
                Array.Empty<string>());
        }

        var home = !string.IsNullOrWhiteSpace(userHomeRoute) && source == "user"
            ? userHomeRoute!
            : selected.HomeRoute;

        return new ResolvedWorkspaceDto(
            selected.WorkspaceKey,
            selected.DisplayName,
            home,
            selected.Icon,
            selected.DefaultDashboardKey,
            source,
            ParseModuleKeys(selected.ModuleKeysJson),
            selected.IsMobileSupported);
    }

    /// <summary>
    /// The workspaces' homes (/drivers, /bookings, /payments) are screens of GPS &amp; Fleet. A company that bought
    /// only TravelNexus or Cargo starts on /dashboard, which opens the home of the product it has.
    /// </summary>
    public static ResolvedWorkspaceDto WithCompanyHome(ResolvedWorkspaceDto resolved, IReadOnlyList<string> enabledLegacyKeys)
    {
        var withoutFleet = enabledLegacyKeys.Count > 0
                           && !TenantModuleCatalog.IsEntitled(TenantModuleCatalog.GpsModuleCode, enabledLegacyKeys)
                           && !TenantModuleCatalog.IsEntitled(TenantModuleCatalog.FleetModuleCode, enabledLegacyKeys);
        return withoutFleet ? resolved with { HomeRoute = "/dashboard" } : resolved;
    }

    public static WorkspaceDefinitionDto ToDefinitionDto(WorkspaceRow row, bool isEnabled = true)
        => new(
            row.WorkspaceKey,
            row.DisplayName,
            row.Description,
            row.Category,
            row.Icon,
            row.HomeRoute,
            row.SortOrder,
            row.Visible,
            row.IsActive,
            row.IsMobileSupported,
            ParseModuleKeys(row.ModuleKeysJson),
            row.FeatureKey,
            row.DefaultDashboardKey,
            isEnabled,
            CanToggle: true);

    public static CompanyWorkspaceDto ToCompanyDto(WorkspaceRow row, bool isEnabled)
        => new(
            row.WorkspaceKey,
            row.DisplayName,
            row.Description,
            row.Category,
            row.Icon,
            row.HomeRoute,
            isEnabled,
            row.IsMobileSupported,
            ParseModuleKeys(row.ModuleKeysJson),
            row.DefaultDashboardKey,
            CanToggle: row.IsActive && row.Visible);
}

public class GetWorkspaceCatalogQueryHandler(IPlatformRepository platformRepository)
    : IRequestHandler<GetWorkspaceCatalogQuery, ApiResponse<IReadOnlyList<WorkspaceDefinitionDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<WorkspaceDefinitionDto>>> Handle(
        GetWorkspaceCatalogQuery request,
        CancellationToken cancellationToken)
    {
        var rows = await platformRepository.LoadWorkspaceCatalogAsync(cancellationToken: cancellationToken);
        var dtos = rows.Select(r => WorkspaceBuilderQueries.ToDefinitionDto(r)).ToList();
        return ApiResponse<IReadOnlyList<WorkspaceDefinitionDto>>.SuccessResponse(dtos);
    }
}

public class GetCompanyWorkspacesQueryHandler(
    IPlatformRepository platformRepository,
    ITenantContext tenantContext,
    IPlatformScope platformScope)
    : IRequestHandler<GetCompanyWorkspacesQuery, ApiResponse<IReadOnlyList<CompanyWorkspaceDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<CompanyWorkspaceDto>>> Handle(
        GetCompanyWorkspacesQuery request,
        CancellationToken cancellationToken)
    {
        var tenantId = request.TenantId ?? tenantContext.GetRequiredTenantId();
        platformScope.EnsureTenantAccess(tenantId);

        var catalog = await platformRepository.LoadWorkspaceCatalogAsync(activeOnly: true, cancellationToken);
        var flags = await platformRepository.LoadTenantWorkspaceFlagsAsync(tenantId, cancellationToken);
        var dtos = catalog
            .Select(r => WorkspaceBuilderQueries.ToCompanyDto(
                r, WorkspaceBuilderQueries.IsCompanyEnabled(r.WorkspaceKey, flags)))
            .ToList();
        return ApiResponse<IReadOnlyList<CompanyWorkspaceDto>>.SuccessResponse(dtos);
    }
}

public class GetMyWorkspaceQueryHandler(
    IPlatformRepository platformRepository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    ITenantModuleService tenantModuleService)
    : IRequestHandler<GetMyWorkspaceQuery, ApiResponse<ResolvedWorkspaceDto>>
{
    public async Task<ApiResponse<ResolvedWorkspaceDto>> Handle(
        GetMyWorkspaceQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId
            ?? throw new UnauthorizedAccessException("User is not authenticated.");
        var tenantId = tenantContext.GetRequiredTenantId();

        var profile = await platformRepository.GetUserWorkspaceProfileAsync(userId, tenantId, cancellationToken);
        var catalog = await platformRepository.LoadWorkspaceCatalogAsync(activeOnly: true, cancellationToken);
        var flags = await platformRepository.LoadTenantWorkspaceFlagsAsync(tenantId, cancellationToken);
        var roleCodes = currentUser.Roles ?? Array.Empty<string>();
        var roleHint = WorkspaceBuilderQueries.PreferElevatedRoleCode(
            profile?.RoleCode ?? currentUser.Role, roleCodes);
        var resolved = WorkspaceBuilderQueries.Resolve(
            catalog,
            flags,
            profile?.DefaultWorkspaceKey,
            profile?.HomeRoute,
            roleHint);
        var enabledModules = await tenantModuleService.GetLegacyModuleKeysAsync(tenantId, cancellationToken);

        return ApiResponse<ResolvedWorkspaceDto>.SuccessResponse(
            WorkspaceBuilderQueries.WithCompanyHome(resolved, enabledModules));
    }
}

public class SetCompanyWorkspacesCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    ICurrentUserService currentUser)
    : IRequestHandler<SetCompanyWorkspacesCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(
        SetCompanyWorkspacesCommand request,
        CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);

        var enabledKeys = request.EnabledWorkspaceKeys
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var catalog = await platformRepository.LoadWorkspaceCatalogAsync(activeOnly: true, cancellationToken);
        var toggleable = catalog.Select(c => c.WorkspaceKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var invalid = enabledKeys.Where(k => !toggleable.Contains(k)).ToList();
        if (invalid.Count > 0)
            return ApiResponse<bool>.FailResponse(
                $"Unknown or inactive workspaces: {string.Join(", ", invalid)}");

        await platformRepository.SetCompanyWorkspacesAsync(
            request.TenantId, toggleable, enabledKeys, currentUser.UserId, cancellationToken);

        return ApiResponse<bool>.SuccessResponse(true, "Company workspaces updated.");
    }
}

public class UpdateWorkspaceDefinitionCommandHandler(IPlatformRepository platformRepository)
    : IRequestHandler<UpdateWorkspaceDefinitionCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(
        UpdateWorkspaceDefinitionCommand request,
        CancellationToken cancellationToken)
    {
        var rows = await platformRepository.UpdateWorkspaceDefinitionAsync(
            request.Key, request.Payload, cancellationToken);
        return rows == 0
            ? ApiResponse<bool>.FailResponse("Workspace not found.")
            : ApiResponse<bool>.SuccessResponse(true, "Workspace updated.");
    }
}

public class CreateWorkspaceDefinitionCommandHandler(IPlatformRepository platformRepository)
    : IRequestHandler<CreateWorkspaceDefinitionCommand, ApiResponse<string>>
{
    public async Task<ApiResponse<string>> Handle(
        CreateWorkspaceDefinitionCommand request,
        CancellationToken cancellationToken)
    {
        var p = request.Payload;
        var key = (p.WorkspaceKey ?? string.Empty).Trim().ToLowerInvariant().Replace(' ', '-');
        if (string.IsNullOrWhiteSpace(key))
            return ApiResponse<string>.FailResponse("WorkspaceKey is required.");
        if (string.IsNullOrWhiteSpace(p.DisplayName))
            return ApiResponse<string>.FailResponse("DisplayName is required.");

        if (await platformRepository.WorkspaceKeyExistsAsync(key, cancellationToken))
            return ApiResponse<string>.FailResponse("Workspace key already exists.");

        await platformRepository.CreateWorkspaceDefinitionAsync(key, p, cancellationToken);
        return ApiResponse<string>.SuccessResponse(key, "Workspace created.");
    }
}

public class DeactivateWorkspaceDefinitionCommandHandler(IPlatformRepository platformRepository)
    : IRequestHandler<DeactivateWorkspaceDefinitionCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(
        DeactivateWorkspaceDefinitionCommand request,
        CancellationToken cancellationToken)
    {
        var rows = await platformRepository.DeactivateWorkspaceDefinitionAsync(request.Key, cancellationToken);
        return rows == 0
            ? ApiResponse<bool>.FailResponse("Workspace not found.")
            : ApiResponse<bool>.SuccessResponse(true, "Workspace deactivated.");
    }
}
