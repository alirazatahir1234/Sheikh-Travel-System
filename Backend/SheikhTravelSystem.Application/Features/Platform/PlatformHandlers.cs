using System.Text.Json;
using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Common.Multitenancy;
using SheikhTravelSystem.Application.Features.Tenants;

namespace SheikhTravelSystem.Application.Features.Platform;

public class GetBranchesQueryHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<GetBranchesQuery, ApiResponse<IReadOnlyList<BranchDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<BranchDto>>> Handle(GetBranchesQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var rows = await platformRepository.GetBranchesAsync(tenantId, cancellationToken);
        return ApiResponse<IReadOnlyList<BranchDto>>.SuccessResponse(rows);
    }
}

public class GetBranchByIdQueryHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<GetBranchByIdQuery, ApiResponse<BranchDto>>
{
    public async Task<ApiResponse<BranchDto>> Handle(GetBranchByIdQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var row = await platformRepository.GetBranchByIdAsync(tenantId, request.Id, cancellationToken);
        if (row is null) throw new NotFoundException("Branch", request.Id);
        return ApiResponse<BranchDto>.SuccessResponse(row);
    }
}

public class CreateBranchCommandHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<CreateBranchCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateBranchCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var id = await platformRepository.CreateBranchAsync(tenantId, request.Payload, cancellationToken);
        return ApiResponse<int>.SuccessResponse(id, "Branch created.");
    }
}

public class UpdateBranchCommandHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<UpdateBranchCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateBranchCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var affected = await platformRepository.UpdateBranchAsync(tenantId, request.Id, request.Payload, cancellationToken);
        if (affected == 0) throw new NotFoundException("Branch", request.Id);
        return ApiResponse<bool>.SuccessResponse(true, "Branch updated.");
    }
}

public class DeleteBranchCommandHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<DeleteBranchCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteBranchCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        OrganizationDeleteRules.EnsureBranchCanBeDeleted(
            await platformRepository.GetBranchUsageAsync(tenantId, request.Id, cancellationToken));
        var affected = await platformRepository.DeleteBranchAsync(tenantId, request.Id, cancellationToken);
        if (affected == 0) throw new NotFoundException("Branch", request.Id);
        return ApiResponse<bool>.SuccessResponse(true, "Branch deleted.");
    }
}

public class GetDepartmentsQueryHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<GetDepartmentsQuery, ApiResponse<IReadOnlyList<DepartmentDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<DepartmentDto>>> Handle(GetDepartmentsQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var rows = await platformRepository.GetDepartmentsAsync(tenantId, cancellationToken);
        return ApiResponse<IReadOnlyList<DepartmentDto>>.SuccessResponse(rows);
    }
}

public class CreateDepartmentCommandHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<CreateDepartmentCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateDepartmentCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var payload = request.Payload;
        await platformRepository.EnsureDepartmentHeadExistsAsync(tenantId, payload.DepartmentHeadUserId, cancellationToken);
        var id = await platformRepository.CreateDepartmentAsync(
            tenantId, payload.Name.Trim(), payload.DepartmentHeadUserId, cancellationToken: cancellationToken);
        return ApiResponse<int>.SuccessResponse(id, "Department created.");
    }
}

public class UpdateDepartmentCommandHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<UpdateDepartmentCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateDepartmentCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var payload = request.Payload;
        await platformRepository.EnsureDepartmentHeadExistsAsync(tenantId, payload.DepartmentHeadUserId, cancellationToken);
        var affected = await platformRepository.UpdateDepartmentAsync(
            tenantId, request.Id, payload.Name.Trim(), payload.DepartmentHeadUserId, request.IsActive,
            cancellationToken: cancellationToken);
        if (affected == 0) throw new NotFoundException("Department", request.Id);
        return ApiResponse<bool>.SuccessResponse(true, "Department updated.");
    }
}

public class DeleteDepartmentCommandHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<DeleteDepartmentCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteDepartmentCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        OrganizationDeleteRules.EnsureDepartmentCanBeDeleted(
            await platformRepository.GetDepartmentUsageAsync(tenantId, request.Id, cancellationToken));
        var affected = await platformRepository.DeleteDepartmentAsync(tenantId, request.Id, cancellationToken);
        if (affected == 0) throw new NotFoundException("Department", request.Id);
        return ApiResponse<bool>.SuccessResponse(true, "Department deleted.");
    }
}

public class GetPermissionsQueryHandler(IPlatformRepository platformRepository)
    : IRequestHandler<GetPermissionsQuery, ApiResponse<IReadOnlyList<PermissionDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<PermissionDto>>> Handle(
        GetPermissionsQuery request, CancellationToken cancellationToken)
    {
        var rows = await platformRepository.GetPermissionsAsync(cancellationToken);

        var enriched = rows.Select(r =>
        {
            var seed = PermissionRegistrySeed.Find(r.PermissionCode);
            return new PermissionDto(
                r.Id,
                r.ModuleName,
                r.PermissionCode,
                r.Description,
                DisplayName: r.DisplayName ?? seed?.DisplayName ?? PermissionRegistrySeed.DeriveDisplayName(r.PermissionCode),
                Category: r.Category ?? seed?.Category,
                SortOrder: r.SortOrder != 0 ? r.SortOrder : (seed?.SortOrder ?? 0),
                Visible: r.Visible,
                Action: r.Action ?? seed?.Action ?? PermissionRegistrySeed.DeriveAction(r.PermissionCode),
                ModuleKey: r.ModuleKey ?? seed?.ModuleKey);
        });

        IEnumerable<PermissionDto> filtered = enriched;
        if (!string.IsNullOrWhiteSpace(request.Category))
            filtered = filtered.Where(p => string.Equals(p.Category, request.Category, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(request.ModuleKey))
            filtered = filtered.Where(p => string.Equals(p.ModuleKey, request.ModuleKey, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(request.Action))
            filtered = filtered.Where(p => string.Equals(p.Action, request.Action, StringComparison.OrdinalIgnoreCase));
        if (request.Visible.HasValue)
            filtered = filtered.Where(p => p.Visible == request.Visible.Value);

        return ApiResponse<IReadOnlyList<PermissionDto>>.SuccessResponse(filtered.ToList());
    }
}

public class GetEffectivePermissionsQueryHandler(
    IPermissionEngine permissionEngine,
    ICurrentUserService currentUser,
    ITenantContext tenantContext)
    : IRequestHandler<GetEffectivePermissionsQuery, ApiResponse<IReadOnlyList<EffectivePermissionDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<EffectivePermissionDto>>> Handle(
        GetEffectivePermissionsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not int userId)
            return ApiResponse<IReadOnlyList<EffectivePermissionDto>>.FailResponse("Not authenticated.");

        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await permissionEngine.EvaluateAsync(userId, tenantId, cancellationToken);
        return ApiResponse<IReadOnlyList<EffectivePermissionDto>>.SuccessResponse(result.EffectivePermissions);
    }
}

public class GetTenantModulesQueryHandler(IPlatformRepository platformRepository)
    : IRequestHandler<GetTenantModulesQuery, ApiResponse<IReadOnlyList<TenantModuleDefinitionDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<TenantModuleDefinitionDto>>> Handle(
        GetTenantModulesQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<ModuleRegistryDto> catalog;
        try
        {
            catalog = await platformRepository.LoadModuleCatalogAsync(cancellationToken);
        }
        catch
        {
            catalog = ModuleRegistrySeed.All
                .Where(e => e.Visible)
                .OrderBy(e => e.SortOrder)
                .Select(e => ModuleRegistryQueries.FromSeed(e))
                .ToList();
        }

        var enableable = catalog
            .Where(m => m.IsEnableable)
            .Select(ModuleRegistryQueries.ToDefinitionDto)
            .ToList();

        if (enableable.Count == 0)
        {
            enableable = TenantModuleCatalog.All
                .Select(m =>
                {
                    var seed = ModuleRegistrySeed.All.FirstOrDefault(s => s.Code == m.Code);
                    var dto = seed is null
                        ? ModuleRegistryQueries.FromSeed(new ModuleRegistrySeed.Entry(
                            m.Code, m.Name, m.Name, m.Name, "Platform", "1.0.0", "extension", null, 0,
                            [], true, false, false, false, "Active", null, m.LegacyKeys))
                        : ModuleRegistryQueries.FromSeed(seed);
                    return ModuleRegistryQueries.ToDefinitionDto(dto);
                })
                .ToList();
        }

        return ApiResponse<IReadOnlyList<TenantModuleDefinitionDto>>.SuccessResponse(enableable);
    }
}

public class GetModuleCatalogQueryHandler(IPlatformRepository platformRepository)
    : IRequestHandler<GetModuleCatalogQuery, ApiResponse<IReadOnlyList<ModuleRegistryDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<ModuleRegistryDto>>> Handle(
        GetModuleCatalogQuery request, CancellationToken cancellationToken)
    {
        var catalog = await platformRepository.LoadModuleCatalogAsync(cancellationToken);
        return ApiResponse<IReadOnlyList<ModuleRegistryDto>>.SuccessResponse(catalog);
    }
}

public class GetCompanyModulesQueryHandler(
    IPlatformRepository platformRepository,
    ITenantContext tenantContext)
    : IRequestHandler<GetCompanyModulesQuery, ApiResponse<IReadOnlyList<ModuleRegistryDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<ModuleRegistryDto>>> Handle(
        GetCompanyModulesQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var catalog = await platformRepository.LoadModuleCatalogAsync(cancellationToken);
        var installed = (await platformRepository.GetInstalledModuleCodesAsync(tenantId, cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var planName = await platformRepository.ResolvePlanNameAsync(tenantId, cancellationToken);
        var licensed = SubscriptionPlanCatalog.LicensedModuleCodes(planName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var result = catalog
            .Select(m =>
            {
                var isInstalled = installed.Contains(m.Code);
                var isPremium = m.IsPremiumAddOn || SubscriptionAddOnCatalog.IsPremiumAddOn(m.Code);
                return m with
                {
                    IsInstalled = isInstalled,
                    IsLicensed = licensed.Contains(m.Code) || (isPremium && isInstalled),
                    IsPremiumAddOn = isPremium
                };
            })
            .ToList();

        return ApiResponse<IReadOnlyList<ModuleRegistryDto>>.SuccessResponse(result);
    }
}

public class GetModuleByKeyQueryHandler(IPlatformRepository platformRepository)
    : IRequestHandler<GetModuleByKeyQuery, ApiResponse<ModuleRegistryDto>>
{
    public async Task<ApiResponse<ModuleRegistryDto>> Handle(
        GetModuleByKeyQuery request, CancellationToken cancellationToken)
    {
        var module = await platformRepository.LoadModuleByKeyAsync(request.CodeOrId, cancellationToken);
        if (module is null)
            return ApiResponse<ModuleRegistryDto>.FailResponse("Module not found.");
        return ApiResponse<ModuleRegistryDto>.SuccessResponse(module);
    }
}

public class GetRolesQueryHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<GetRolesQuery, ApiResponse<IReadOnlyList<RoleDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<RoleDto>>> Handle(GetRolesQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var summaries = await platformRepository.LoadRoleSummariesAsync(tenantId, cancellationToken: cancellationToken);
        var dtos = summaries.Select(r => new RoleDto(
            r.Id, r.TenantId, r.Name, r.Code, r.IsSystem, r.IsActive, r.Permissions,
            r.DisplayName, r.Description, r.Category, r.RoleType, r.SortOrder, r.Visible)).ToList();
        return ApiResponse<IReadOnlyList<RoleDto>>.SuccessResponse(dtos);
    }
}

public class GetCompanyRolesQueryHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<GetCompanyRolesQuery, ApiResponse<IReadOnlyList<RoleSummaryDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<RoleSummaryDto>>> Handle(
        GetCompanyRolesQuery request, CancellationToken cancellationToken)
    {
        var tenantId = request.TenantId ?? platformScope.TenantId;
        platformScope.EnsureTenantAccess(tenantId);
        var rows = await platformRepository.LoadRoleSummariesAsync(
            tenantId, visibleOnly: true, cancellationToken: cancellationToken);
        return ApiResponse<IReadOnlyList<RoleSummaryDto>>.SuccessResponse(rows);
    }
}

public class CreateRoleCommandHandler(IPlatformRepository platformRepository, ITenantContext tenantContext)
    : IRequestHandler<CreateRoleCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateRoleCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var code = request.Code.Trim().ToUpperInvariant();
        if (await platformRepository.RoleCodeExistsAsync(tenantId, code, cancellationToken))
            throw new ConflictException($"Role code '{code}' already exists.");
        var id = await platformRepository.CreateRoleAsync(tenantId, request.Name.Trim(), code, cancellationToken);
        return ApiResponse<int>.SuccessResponse(id, "Role created.");
    }
}

public class UpdateRolePermissionsCommandHandler(
    IPlatformRepository platformRepository,
    ITenantContext tenantContext,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine)
    : IRequestHandler<UpdateRolePermissionsCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateRolePermissionsCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        if (!await platformRepository.RoleExistsAsync(tenantId, request.RoleId, cancellationToken))
            throw new NotFoundException("Role", request.RoleId);

        var newCodes = (request.PermissionCodes ?? Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var oldCodes = (await platformRepository.GetRolePermissionCodesAsync(request.RoleId, cancellationToken))
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            await platformRepository.ReplaceRolePermissionsAsync(
                connection, tx, request.RoleId, newCodes, cancellationToken);

            var removed = oldCodes.Except(newCodes, StringComparer.OrdinalIgnoreCase).ToList();
            var added = newCodes.Except(oldCodes, StringComparer.OrdinalIgnoreCase).ToList();
            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: AuditEventKeys.RolePermissions,
                EntityType: "Role",
                EntityId: request.RoleId,
                Action: "UpdatePermissions",
                OldValues: System.Text.Json.JsonSerializer.Serialize(new { permissions = oldCodes }),
                NewValues: System.Text.Json.JsonSerializer.Serialize(new
                {
                    permissions = newCodes,
                    added,
                    removed
                }),
                Success: true,
                Message: $"Role {request.RoleId} permissions updated (+{added.Count}/-{removed.Count})",
                TenantId: tenantId,
                TargetTenantId: tenantId,
                FailPolicy: AuditFailPolicy.FailClosed), connection, tx, cancellationToken);

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        return ApiResponse<bool>.SuccessResponse(true, "Role permissions updated.");
    }
}


public class GetTenantsQueryHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope) : IRequestHandler<GetTenantsQuery, ApiResponse<IReadOnlyList<TenantListDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<TenantListDto>>> Handle(GetTenantsQuery request, CancellationToken cancellationToken)
    {
        var canViewAll = platformScope.HasPermission(PlatformPermissions.TenantsView);
        if (request.Deleted && !canViewAll)
            return ApiResponse<IReadOnlyList<TenantListDto>>.SuccessResponse([]);

        var rows = !canViewAll
            ? await platformRepository.GetTenantByScopeAsync(platformScope.TenantId, cancellationToken)
            : request.Deleted
                ? await platformRepository.GetDeletedTenantsAsync(cancellationToken)
                : await platformRepository.GetAllTenantsAsync(cancellationToken);
        return ApiResponse<IReadOnlyList<TenantListDto>>.SuccessResponse(rows.ToList());
    }
}

public class GetSwitchableTenantsQueryHandler(
    IPlatformRepository platformRepository)
    : IRequestHandler<GetSwitchableTenantsQuery, ApiResponse<IReadOnlyList<SwitchableTenantDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<SwitchableTenantDto>>> Handle(
        GetSwitchableTenantsQuery request,
        CancellationToken cancellationToken)
    {
        // Gate: controller [RequirePermission(Platform.Tenants.View)] (SG-11).
        var rows = await platformRepository.GetSwitchableTenantsAsync(cancellationToken);
        var mapped = rows
            .Select(r => new SwitchableTenantDto(
                r.Id,
                r.Name,
                r.Slug,
                r.Code,
                SwitchableTenantStatus.Resolve(r.IsActive, r.TenantStatus, r.SubscriptionStatus),
                r.IsActive,
                r.SubscriptionStatus))
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return ApiResponse<IReadOnlyList<SwitchableTenantDto>>.SuccessResponse(mapped);
    }
}

public class GetTenantByIdQueryHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope) : IRequestHandler<GetTenantByIdQuery, ApiResponse<TenantDetailDto>>
{
    public async Task<ApiResponse<TenantDetailDto>> Handle(GetTenantByIdQuery request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.Id);

        var row = await platformRepository.GetTenantDetailRowAsync(request.Id, cancellationToken);
        if (row is null) throw new NotFoundException("Tenant", request.Id);

        var moduleCodes = (await platformRepository.GetTenantModuleCodesOrderedAsync(request.Id, cancellationToken)).ToList();
        if (moduleCodes.Count == 0)
            moduleCodes = TenantModuleCatalog.CodesFromLegacyKeys(
                await platformRepository.GetLegacyModuleKeysAsync(request.Id, cancellationToken)).ToList();

        var adminInfo = await platformRepository.GetTenantAdminInfoAsync(request.Id, cancellationToken);
        // The record holds the notes of platform staff. The endpoint is platform-only already; this
        // keeps them out even if the query is ever sent from somewhere a company can reach.
        var record = platformScope.HasPermission(PlatformPermissions.TenantsView)
            ? await platformRepository.GetTenantCompanyRecordAsync(request.Id, cancellationToken)
            : new SheikhTravelSystem.Application.Features.Tenants.TenantCompanyRecord();
        var detail = row with
        {
            ModuleCodes = moduleCodes,
            AdminInfo = adminInfo,
            LegalName = record.LegalName,
            TradeLicenseNumber = record.TradeLicenseNumber,
            CompanyPhone = record.CompanyPhone,
            InternalNotes = record.InternalNotes,
            BillingContactName = record.BillingContactName,
            BillingEmail = record.BillingEmail,
            BillingAddress = record.BillingAddress,
            CompanyTRN = record.CompanyTRN
        };
        return ApiResponse<TenantDetailDto>.SuccessResponse(detail);
    }
}

public class GetTenantManagementStatsQueryHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope) : IRequestHandler<GetTenantManagementStatsQuery, ApiResponse<TenantManagementStatsDto>>
{
    public async Task<ApiResponse<TenantManagementStatsDto>> Handle(GetTenantManagementStatsQuery request, CancellationToken cancellationToken)
    {
        if (platformScope.HasPermission(PlatformPermissions.TenantsView))
        {
            var stats = await platformRepository.GetTenantManagementStatsGlobalAsync(cancellationToken);
            return ApiResponse<TenantManagementStatsDto>.SuccessResponse(stats);
        }

        var scoped = await platformRepository.GetTenantManagementStatsScopedAsync(platformScope.TenantId, cancellationToken);
        return ApiResponse<TenantManagementStatsDto>.SuccessResponse(scoped);
    }
}

public class UpdateTenantCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine,
    SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionModuleChoice moduleChoice)
    : IRequestHandler<UpdateTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.Id);

        // Guard: an archived company must be restored first (409).
        var archiveCheck = await platformRepository.GetTenantArchiveCheckAsync(request.Id, cancellationToken)
            ?? throw new Application.Common.Exceptions.NotFoundException("Tenant", request.Id);
        if (archiveCheck.DeletedAt is not null)
            throw new Application.Common.Exceptions.ConflictException("Restore the company first.", "company_archived");

        // M3: Module changes first — a refusal comes before any write.
        IReadOnlyList<string>? moduleCodes = null;
        if (request.ModuleCodes is { Count: > 0 })
            moduleCodes = request.ModuleCodes;
        else if (request.EnabledModules is { Count: > 0 })
            moduleCodes = TenantModuleCatalog.CodesFromLegacyKeys(request.EnabledModules);

        if (request.ModuleCodes is { Count: 0 } && request.EnabledModules is null or { Count: 0 })
            return ApiResponse<bool>.FailResponse("Select at least one module.");

        if (moduleCodes is { Count: > 0 })
        {
            var expanded = ModuleRegistrySeed.ExpandToggleableWithDependencies(
                moduleCodes.Concat(TenantModuleCatalog.CoreModuleCodes));
            var refused = await moduleChoice.ApplyAsync(request.Id, expanded, "Changed in Company Management",
                planModulesOnly: true, cancellationToken);
            if (refused is not null)
                return ApiResponse<bool>.FailResponse(refused);
        }

        // M3: Name in a transaction with an audit row. Plan is not written from Edit:
        // pass null so COALESCE keeps the stored plan of an unmanaged company.
        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            var change = await platformRepository.UpdateTenantAsync(
                connection, tx, request.Id, request.Name.Trim(), null, cancellationToken)
                ?? throw new NotFoundException("Tenant", request.Id);

            var diff = TenantAuditPayloads.Update(
                change.OldName, change.NewName, change.OldPlan, change.NewPlan, change.SubscriptionCreated);

            if (diff is var (oldVals, newVals))
            {
                await auditEngine.RecordAsync(new AuditEventWrite(
                    EventKey: TenantAuditEventKeys.Update,
                    EntityType: "Tenant",
                    EntityId: request.Id,
                    Action: "Update",
                    OldValues: oldVals,
                    NewValues: newVals,
                    Success: true,
                    Message: "Company name updated",
                    TenantId: request.Id,
                    TargetTenantId: request.Id,
                    FailPolicy: AuditFailPolicy.FailClosed), connection, tx, cancellationToken);
            }

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        return ApiResponse<bool>.SuccessResponse(true, "Tenant updated.");
    }
}

public class GetUserMenuQueryHandler(
    IPlatformRepository platformRepository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IUserAccessService userAccessService,
    ITenantModuleService tenantModuleService)
    : IRequestHandler<GetUserMenuQuery, ApiResponse<IReadOnlyList<MenuModuleDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<MenuModuleDto>>> Handle(GetUserMenuQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId
            ?? throw new UnauthorizedAccessException("User is not authenticated.");
        var tenantId = tenantContext.GetRequiredTenantId();

        var access = await userAccessService.ResolveAsync(userId, tenantId, cancellationToken);
        var permissionSet = access.Permissions.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var enabledModules = await tenantModuleService.GetLegacyModuleKeysAsync(tenantId, cancellationToken);
        var featureFlags = await platformRepository.LoadTenantFeatureFlagsAsync(tenantId, cancellationToken);
        var (modules, menus) = await platformRepository.LoadNavTablesAsync(activeMenusOnly: true, cancellationToken: cancellationToken);

        IReadOnlyList<string>? workspaceModuleKeys = null;
        // SG-05 B3: full menu catalog is Platform.Tenants.Manage — not a role name.
        var grantFullCatalog = currentUser.HasPermission(PlatformPermissions.TenantsManage)
            || currentUser.IsPlatformSuperAdmin;
        var isTenantAdmin = access.RoleCodes.Any(c =>
            string.Equals(c, PlatformRoles.TenantAdmin, StringComparison.OrdinalIgnoreCase));
        // Platform Manage + TenantAdmin skip workspace soft-focus (operational roles only).
        // Manage alone gets the full active/visible catalog (grantFullCatalog).
        // TenantAdmin stays permission + plan/module gated.
        if (!grantFullCatalog && !isTenantAdmin)
        {
            try
            {
                var profile = await platformRepository.GetUserWorkspaceProfileAsync(userId, tenantId, cancellationToken);
                var catalog = await platformRepository.LoadWorkspaceCatalogAsync(activeOnly: true, cancellationToken: cancellationToken);
                var flags = await platformRepository.LoadTenantWorkspaceFlagsAsync(tenantId, cancellationToken);
                var roleHint = WorkspaceBuilderQueries.PreferElevatedRoleCode(
                    profile?.RoleCode, access.RoleCodes);
                var resolved = WorkspaceBuilderQueries.Resolve(
                    catalog, flags, profile?.DefaultWorkspaceKey, profile?.HomeRoute, roleHint);
                workspaceModuleKeys = resolved.ModuleKeys;
            }
            catch
            {
                // Workspace catalog optional until Stage 10 migration applied.
            }
        }

        var result = MenuBuilderQueries.BuildUserMenu(
            modules,
            menus,
            permissionSet,
            enabledModules,
            featureFlags,
            workspaceModuleKeys,
            grantFullCatalog: grantFullCatalog);
        var primaryRole = grantFullCatalog
            ? PlatformRoles.SuperAdmin
            : RoleCodePriority.SelectPrimary(access.RoleCodes);
        result = MenuBuilderQueries.FilterByPrimaryRole(result, primaryRole, grantFullCatalog);
        return ApiResponse<IReadOnlyList<MenuModuleDto>>.SuccessResponse(result);
    }
}

public class GetOrganizationTreeQueryHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope) : IRequestHandler<GetOrganizationTreeQuery, ApiResponse<OrganizationTreeDto>>
{
    public async Task<ApiResponse<OrganizationTreeDto>> Handle(GetOrganizationTreeQuery request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);

        var tenantName = await platformRepository.GetTenantNameAsync(request.TenantId, cancellationToken)
            ?? throw new NotFoundException("Tenant", request.TenantId);

        var branches = await platformRepository.GetOrganizationBranchesAsync(request.TenantId, cancellationToken);
        var departments = await platformRepository.GetOrganizationDepartmentsAsync(request.TenantId, cancellationToken);
        var deptLookup = departments.ToLookup(d => d.BranchId);

        var branchDtos = branches.Select(b => new OrganizationBranchDto(
            b.Id, b.ParentBranchId, b.BranchCode, b.Name, b.BranchType, b.City, b.Country, b.IsActive, b.Status,
            deptLookup[b.Id].Select(d => new OrganizationDepartmentDto(d.Id, d.BranchId, d.Name, d.DepartmentHeadName, d.StaffCount, d.IsActive)).ToList()
        )).ToList();

        var unassignedDepts = deptLookup[null]
            .Select(d => new OrganizationDepartmentDto(d.Id, d.BranchId, d.Name, d.DepartmentHeadName, d.StaffCount, d.IsActive))
            .ToList();

        return ApiResponse<OrganizationTreeDto>.SuccessResponse(
            new OrganizationTreeDto(request.TenantId, tenantName, branchDtos, unassignedDepts));
    }
}

public class GetBranchesForTenantQueryHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<GetBranchesForTenantQuery, ApiResponse<IReadOnlyList<BranchDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<BranchDto>>> Handle(GetBranchesForTenantQuery request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var rows = await platformRepository.GetBranchesAsync(request.TenantId, cancellationToken);
        return ApiResponse<IReadOnlyList<BranchDto>>.SuccessResponse(rows);
    }
}

public class CreateBranchForTenantCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<CreateBranchForTenantCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateBranchForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var id = await platformRepository.CreateBranchAsync(request.TenantId, request.Payload, cancellationToken);
        return ApiResponse<int>.SuccessResponse(id, "Branch created.");
    }
}

public class UpdateBranchForTenantCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<UpdateBranchForTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateBranchForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var affected = await platformRepository.UpdateBranchAsync(request.TenantId, request.BranchId, request.Payload, cancellationToken);
        if (affected == 0) throw new NotFoundException("Branch", request.BranchId);
        return ApiResponse<bool>.SuccessResponse(true, "Branch updated.");
    }
}

public class DeleteBranchForTenantCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<DeleteBranchForTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteBranchForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        OrganizationDeleteRules.EnsureBranchCanBeDeleted(
            await platformRepository.GetBranchUsageAsync(request.TenantId, request.BranchId, cancellationToken));
        // The branch's departments are unassigned inside the delete, in the same transaction.
        var affected = await platformRepository.DeleteBranchAsync(request.TenantId, request.BranchId, cancellationToken);
        if (affected == 0) throw new NotFoundException("Branch", request.BranchId);
        return ApiResponse<bool>.SuccessResponse(true, "Branch deleted.");
    }
}

public class GetDepartmentsForTenantQueryHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<GetDepartmentsForTenantQuery, ApiResponse<IReadOnlyList<DepartmentDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<DepartmentDto>>> Handle(GetDepartmentsForTenantQuery request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var rows = await platformRepository.GetDepartmentsAsync(request.TenantId, cancellationToken);
        return ApiResponse<IReadOnlyList<DepartmentDto>>.SuccessResponse(rows);
    }
}

public class CreateDepartmentForTenantCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<CreateDepartmentForTenantCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateDepartmentForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var payload = request.Payload;
        await platformRepository.EnsureDepartmentHeadExistsAsync(request.TenantId, payload.DepartmentHeadUserId, cancellationToken);
        if (payload.BranchId.HasValue)
            await platformRepository.EnsureBranchExistsAsync(request.TenantId, payload.BranchId.Value, cancellationToken);

        var id = await platformRepository.CreateDepartmentAsync(
            request.TenantId, payload.Name.Trim(), payload.DepartmentHeadUserId, payload.BranchId, cancellationToken);
        return ApiResponse<int>.SuccessResponse(id, "Department created.");
    }
}

public class UpdateDepartmentForTenantCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<UpdateDepartmentForTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateDepartmentForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var payload = request.Payload;
        await platformRepository.EnsureDepartmentHeadExistsAsync(request.TenantId, payload.DepartmentHeadUserId, cancellationToken);
        if (payload.BranchId.HasValue)
            await platformRepository.EnsureBranchExistsAsync(request.TenantId, payload.BranchId.Value, cancellationToken);

        var affected = await platformRepository.UpdateDepartmentAsync(
            request.TenantId, request.DepartmentId, payload.Name.Trim(), payload.DepartmentHeadUserId, request.IsActive,
            payload.BranchId, includeBranchId: true, cancellationToken);
        if (affected == 0) throw new NotFoundException("Department", request.DepartmentId);
        return ApiResponse<bool>.SuccessResponse(true, "Department updated.");
    }
}

public class DeleteDepartmentForTenantCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<DeleteDepartmentForTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteDepartmentForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        OrganizationDeleteRules.EnsureDepartmentCanBeDeleted(
            await platformRepository.GetDepartmentUsageAsync(request.TenantId, request.DepartmentId, cancellationToken));
        var affected = await platformRepository.DeleteDepartmentAsync(request.TenantId, request.DepartmentId, cancellationToken);
        if (affected == 0) throw new NotFoundException("Department", request.DepartmentId);
        return ApiResponse<bool>.SuccessResponse(true, "Department deleted.");
    }
}

public class MoveDepartmentCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<MoveDepartmentCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(MoveDepartmentCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        if (request.NewBranchId.HasValue)
            await platformRepository.EnsureBranchExistsAsync(request.TenantId, request.NewBranchId.Value, cancellationToken);

        var affected = await platformRepository.MoveDepartmentAsync(
            request.TenantId, request.DepartmentId, request.NewBranchId, cancellationToken);
        if (affected == 0) throw new NotFoundException("Department", request.DepartmentId);
        return ApiResponse<bool>.SuccessResponse(true, "Department moved.");
    }
}

public class GetRolesForTenantQueryHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<GetRolesForTenantQuery, ApiResponse<IReadOnlyList<RoleSummaryDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<RoleSummaryDto>>> Handle(
        GetRolesForTenantQuery request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var rows = await platformRepository.LoadRoleSummariesAsync(request.TenantId, cancellationToken: cancellationToken);
        return ApiResponse<IReadOnlyList<RoleSummaryDto>>.SuccessResponse(rows);
    }
}

public class CreateRoleForTenantCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<CreateRoleForTenantCommand, ApiResponse<int>>
{
    public async Task<ApiResponse<int>> Handle(CreateRoleForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var code = request.Code.Trim().ToUpperInvariant();
        if (await platformRepository.RoleCodeExistsAsync(request.TenantId, code, cancellationToken))
            throw new ConflictException($"Role code '{code}' already exists.");
        var id = await platformRepository.CreateRoleForTenantAsync(request.TenantId, request.Name.Trim(), code, cancellationToken);
        return ApiResponse<int>.SuccessResponse(id, "Role created.");
    }
}

public class UpdateRoleForTenantCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<UpdateRoleForTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateRoleForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var role = await platformRepository.GetRoleMetaAsync(request.TenantId, request.RoleId, cancellationToken);
        if (role is null) throw new NotFoundException("Role", request.RoleId);

        var displayName = string.IsNullOrWhiteSpace(request.DisplayName) ? request.Name.Trim() : request.DisplayName.Trim();
        await platformRepository.UpdateRoleForTenantAsync(
            request.TenantId, request.RoleId, request.Name.Trim(), request.IsActive,
            displayName, request.Description?.Trim(), request.Category?.Trim(), cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true, "Role updated.");
    }
}

public class DeleteRoleForTenantCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<DeleteRoleForTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(DeleteRoleForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var role = await platformRepository.GetRoleMetaAsync(request.TenantId, request.RoleId, cancellationToken);
        if (role is null) throw new NotFoundException("Role", request.RoleId);
        if (role.Value.IsSystem) throw new ConflictException("System roles cannot be deleted.");

        var userCount = await platformRepository.CountUsersWithRoleAsync(request.TenantId, request.RoleId, cancellationToken);
        if (userCount > 0) throw new ConflictException("Cannot delete a role that is assigned to users.");

        var affected = await platformRepository.DeleteRoleAsync(request.TenantId, request.RoleId, cancellationToken);
        if (affected == 0) throw new NotFoundException("Role", request.RoleId);
        return ApiResponse<bool>.SuccessResponse(true, "Role deleted.");
    }
}

public class UpdateRolePermissionsForTenantCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine,
    ITenantContext tenantContext)
    : IRequestHandler<UpdateRolePermissionsForTenantCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(
        UpdateRolePermissionsForTenantCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        if (!await platformRepository.RoleExistsAsync(request.TenantId, request.RoleId, cancellationToken))
            throw new NotFoundException("Role", request.RoleId);

        var newCodes = (request.PermissionCodes ?? Array.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var oldCodes = (await platformRepository.GetRolePermissionCodesAsync(request.RoleId, cancellationToken))
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            await platformRepository.ReplaceRolePermissionsAsync(
                connection, tx, request.RoleId, newCodes, cancellationToken);

            var removed = oldCodes.Except(newCodes, StringComparer.OrdinalIgnoreCase).ToList();
            var added = newCodes.Except(oldCodes, StringComparer.OrdinalIgnoreCase).ToList();
            await auditEngine.RecordAsync(new AuditEventWrite(
                EventKey: AuditEventKeys.RolePermissions,
                EntityType: "Role",
                EntityId: request.RoleId,
                Action: "UpdatePermissions",
                OldValues: System.Text.Json.JsonSerializer.Serialize(new { permissions = oldCodes }),
                NewValues: System.Text.Json.JsonSerializer.Serialize(new
                {
                    permissions = newCodes,
                    added,
                    removed
                }),
                Success: true,
                Message: $"Role {request.RoleId} permissions updated for tenant {request.TenantId} (+{added.Count}/-{removed.Count})",
                TenantId: request.TenantId,
                TargetTenantId: request.TenantId,
                ActorTenantId: tenantContext.TenantId,
                FailPolicy: AuditFailPolicy.FailClosed), connection, tx, cancellationToken);

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        return ApiResponse<bool>.SuccessResponse(true, "Role permissions updated.");
    }
}

public class GetTenantSecuritySettingsQueryHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<GetTenantSecuritySettingsQuery, ApiResponse<TenantSecuritySettingsDto>>
{
    public async Task<ApiResponse<TenantSecuritySettingsDto>> Handle(
        GetTenantSecuritySettingsQuery request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var row = await platformRepository.GetTenantSecuritySettingsAsync(request.TenantId, cancellationToken)
            ?? new TenantSecuritySettingsDto(false, 90, 30, true, true, false);
        return ApiResponse<TenantSecuritySettingsDto>.SuccessResponse(row);
    }
}

public class UpdateTenantSecuritySettingsCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    ISecurityEngine securityEngine,
    ICurrentUserService currentUser)
    : IRequestHandler<UpdateTenantSecuritySettingsCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(
        UpdateTenantSecuritySettingsCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var p = request.Payload;

        var values = TenantSecurityPolicyValues.From(
            p.IsMfaRequired, p.PasswordExpiryDays, p.SessionTimeoutMinutes,
            p.IsGdprEnabled, p.IsAuditLoggingEnabled, p.IsVatEnabled);

        try
        {
            await securityEngine.SetCompanyPoliciesAsync(
                request.TenantId, values, currentUser.UserId, cancellationToken);
        }
        catch
        {
            // Security registry may not be migrated yet — legacy write below still applies.
        }

        await platformRepository.UpsertTenantSecuritySettingsAsync(request.TenantId, p, cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true, "Security settings updated.");
    }
}

public class GetRoleTemplatesQueryHandler
    : IRequestHandler<GetRoleTemplatesQuery, ApiResponse<IReadOnlyList<RoleTemplateDto>>>
{
    public Task<ApiResponse<IReadOnlyList<RoleTemplateDto>>> Handle(
        GetRoleTemplatesQuery request, CancellationToken cancellationToken)
    {
        var templates = TenantRolePermissionTemplates.StandardRoles
            .Select(t =>
            {
                var seed = RoleRegistrySeed.Find(t.RoleCode);
                var name = seed?.Name ?? t.RoleCode.Replace('_', ' ');
                return new RoleTemplateDto(
                    t.RoleCode,
                    name,
                    t.Permissions.Length,
                    t.Permissions,
                    seed?.DisplayName ?? name,
                    seed?.Description,
                    seed?.Category);
            })
            .ToList();

        return Task.FromResult(ApiResponse<IReadOnlyList<RoleTemplateDto>>.SuccessResponse(templates));
    }
}

public class ApplyRoleTemplateCommandHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<ApplyRoleTemplateCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(ApplyRoleTemplateCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        var template = TenantRolePermissionTemplates.StandardRoles
            .FirstOrDefault(t => string.Equals(t.RoleCode, request.RoleCode, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(template.RoleCode))
            throw new NotFoundException("Role template", request.RoleCode);

        var code = template.RoleCode.ToUpperInvariant();
        var seed = RoleRegistrySeed.Find(code);
        var name = seed?.Name ?? code.Replace('_', ' ');

        await platformRepository.ApplyRoleTemplateAsync(
            request.TenantId, code, name, seed, template.Permissions, cancellationToken);
        return ApiResponse<bool>.SuccessResponse(true, $"Template '{name}' applied.");
    }
}

public class GetTenantModuleOverviewQueryHandler(IPlatformRepository platformRepository, IPlatformScope platformScope)
    : IRequestHandler<GetTenantModuleOverviewQuery, ApiResponse<TenantModuleOverviewDto>>
{
    public async Task<ApiResponse<TenantModuleOverviewDto>> Handle(
        GetTenantModuleOverviewQuery request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);

        var tenant = await platformRepository.GetTenantNameAndPlanAsync(request.TenantId, cancellationToken);
        if (tenant is null) throw new NotFoundException("Tenant", request.TenantId);

        var enabledCodes = (await platformRepository.GetInstalledModuleCodesAsync(request.TenantId, cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (enabledCodes.Count == 0)
        {
            var legacyJson = await platformRepository.GetEnabledModulesJsonAsync(request.TenantId, cancellationToken);
            if (!string.IsNullOrWhiteSpace(legacyJson))
            {
                try
                {
                    var keys = System.Text.Json.JsonSerializer.Deserialize<string[]>(legacyJson) ?? [];
                    foreach (var code in TenantModuleCatalog.CodesFromLegacyKeys(keys))
                        enabledCodes.Add(code);
                }
                catch { /* ignore malformed legacy json */ }
            }
        }

        var catalog = await platformRepository.LoadModuleCatalogAsync(cancellationToken);
        var planName = await platformRepository.ResolvePlanNameAsync(request.TenantId, cancellationToken);
        var licensedCodes = SubscriptionPlanCatalog.LicensedModuleCodes(planName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var modules = catalog
            .Select(m => ModuleRegistryQueries.ToStatusDto(
                m, enabledCodes.Contains(m.Code), licensedCodes.Contains(m.Code)))
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.Code)
            .ToList();

        if (modules.Count == 0)
        {
            modules = TenantModuleCatalog.All
                .Select(m =>
                {
                    var seed = ModuleRegistrySeed.All.FirstOrDefault(s => s.Code == m.Code);
                    var dto = seed is null
                        ? ModuleRegistryQueries.FromSeed(new ModuleRegistrySeed.Entry(
                            m.Code, m.Name, m.Name, m.Name, "Platform", "1.0.0", "extension", null, 0,
                            [], true, false, false, false, "Active", null, m.LegacyKeys))
                        : ModuleRegistryQueries.FromSeed(seed);
                    return ModuleRegistryQueries.ToStatusDto(
                        dto, enabledCodes.Contains(m.Code), licensedCodes.Contains(m.Code));
                })
                .ToList();
        }

        var limits = await platformRepository.GetTenantModuleLimitsAsync(request.TenantId, cancellationToken);
        var licenseLimits = new List<LicenseLimitDto>
        {
            new("Users", limits.UsedUsers, limits.MaxUsers),
            new("Vehicles", limits.UsedVehicles, limits.MaxVehicles),
            new("Drivers", limits.UsedDrivers, limits.MaxDrivers),
            new("Branches", limits.UsedBranches, limits.MaxBranches),
            new("GPS Devices", limits.UsedGps, limits.MaxGpsDevices),
        };

        return ApiResponse<TenantModuleOverviewDto>.SuccessResponse(
            new TenantModuleOverviewDto(request.TenantId, tenant.Value.Name, tenant.Value.PlanName, modules, licenseLimits));
    }
}

public class SetTenantModulesCommandHandler(
    IPlatformRepository platformRepository,
    IPlatformScope platformScope,
    SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionModuleChoice moduleChoice)
    : IRequestHandler<SetTenantModulesCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(SetTenantModulesCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);
        await platformRepository.EnsureTenantExistsAsync(request.TenantId, cancellationToken);

        // Seed is the toggle contract (Active + TenantModuleCatalog, excluding core always-on).
        var enableableCodes = ModuleRegistrySeed.All
            .Where(ModuleRegistrySeed.IsToggleable)
            .Select(e => e.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var requested = (request.ModuleCodes ?? Array.Empty<string>())
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim())
            .Where(c => !TenantModuleCatalog.IsCore(c)) // core forced below
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var rejected = requested.Where(c => !enableableCodes.Contains(c)).ToList();
        if (rejected.Count > 0)
        {
            return ApiResponse<bool>.FailResponse(
                $"Cannot enable module(s): {string.Join(", ", rejected)}. Only Active catalog modules can be toggled.");
        }

        // The foundation (dashboard, access) is always on — merge + expand dependencies (GPS → FLEET).
        var moduleCodes = ModuleRegistrySeed.ExpandToggleableWithDependencies(
            requested.Concat(TenantModuleCatalog.CoreModuleCodes));

        // A company's modules are its plan plus overrides: the list is turned into the overrides
        // that produce it. The module rows, the legacy menu keys and the permission grants for
        // newly enabled modules follow from that in one place (SubscriptionModuleSync).
        var refused = await moduleChoice.ApplyAsync(request.TenantId, moduleCodes, request.Reason,
            planModulesOnly: false, cancellationToken);
        return refused is null
            ? ApiResponse<bool>.SuccessResponse(true, "Modules updated.")
            : ApiResponse<bool>.FailResponse(refused);
    }
}

public class GetLicenseSummaryQueryHandler(
    IPlatformRepository platformRepository,
    SheikhTravelSystem.Application.Features.Subscriptions.IEntitlementService entitlements,
    ITenantContext tenantContext,
    IPlatformScope platformScope)
    : IRequestHandler<GetLicenseSummaryQuery, ApiResponse<LicenseSummaryDto>>
{
    public async Task<ApiResponse<LicenseSummaryDto>> Handle(
        GetLicenseSummaryQuery request, CancellationToken cancellationToken)
    {
        var tenantId = request.TenantId ?? tenantContext.GetRequiredTenantId();
        platformScope.EnsureTenantAccess(tenantId);
        var license = await platformRepository.LoadCompanyLicenseAsync(tenantId, cancellationToken);
        if (license is null)
            return ApiResponse<LicenseSummaryDto>.FailResponse("Company not found.");

        // The status, the lock and the message all come from the one entitlement.
        var entitlement = await entitlements.GetAsync(tenantId, cancellationToken);
        var overdue = await platformRepository.SumOverdueSubscriptionInvoicesAsync(tenantId, cancellationToken);
        var isBillingUser = platformScope.HasPermission(
            SheikhTravelSystem.Application.Features.Subscriptions.SubscriptionPermissions.TenantBillingView);

        var summary = LicenseQueries.ToSummary(license) with
        {
            Status = entitlement.Status.ToString(),
            FeaturesLocked = entitlement.Access != SheikhTravelSystem.Application.Features.Subscriptions.Rules.AccessLevel.Full,
            OverdueAmount = overdue,
            BillingMessage = entitlement.Banner is null
                ? null
                : isBillingUser ? entitlement.Banner.BillingMessage : entitlement.Banner.UserMessage
        };
        return ApiResponse<LicenseSummaryDto>.SuccessResponse(summary);
    }
}

public class GetSubscriptionCatalogQueryHandler(IPlatformRepository platformRepository)
    : IRequestHandler<GetSubscriptionCatalogQuery, ApiResponse<IReadOnlyList<SubscriptionPlanDto>>>
{
    public async Task<ApiResponse<IReadOnlyList<SubscriptionPlanDto>>> Handle(
        GetSubscriptionCatalogQuery request, CancellationToken cancellationToken)
    {
        try
        {
            var list = await platformRepository.LoadSubscriptionPlansFromDbAsync(cancellationToken);
            if (list.Count > 0)
                return ApiResponse<IReadOnlyList<SubscriptionPlanDto>>.SuccessResponse(list);
        }
        catch
        {
            // Table may not exist yet.
        }

        return ApiResponse<IReadOnlyList<SubscriptionPlanDto>>.SuccessResponse(LicenseQueries.FromSeed());
    }
}

public class GetCompanyLicenseQueryHandler(
    IPlatformRepository platformRepository,
    ITenantContext tenantContext,
    IPlatformScope platformScope)
    : IRequestHandler<GetCompanyLicenseQuery, ApiResponse<CompanyLicenseDto>>
{
    public async Task<ApiResponse<CompanyLicenseDto>> Handle(
        GetCompanyLicenseQuery request, CancellationToken cancellationToken)
    {
        var tenantId = request.TenantId ?? tenantContext.GetRequiredTenantId();
        platformScope.EnsureTenantAccess(tenantId);
        var license = await platformRepository.LoadCompanyLicenseAsync(tenantId, cancellationToken);
        if (license is null)
            return ApiResponse<CompanyLicenseDto>.FailResponse("Company not found.");
        return ApiResponse<CompanyLicenseDto>.SuccessResponse(license);
    }
}

