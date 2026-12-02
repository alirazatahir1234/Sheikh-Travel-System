using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;

namespace SheikhTravelSystem.Application.Features.Tenants.Queries;

public record GetTenantBrandingQuery : IRequest<ApiResponse<TenantBrandingDto>>;

public record UpdateTenantBrandingCommand(
    int TenantId,
    string? Website,
    string? SupportEmail,
    string? Country,
    string? CurrencyCode,
    string? TimeZone,
    string? TenantType = null,
    string? IndustryType = null) : IRequest<ApiResponse<bool>>;

public record TenantBrandingDto(
    int Id,
    string Name,
    string Slug,
    IReadOnlyList<string> EnabledModules,
    string? TimeZone = null,
    /// <summary>Timezone to display company times in: <see cref="TimeZone"/> when valid, else the platform default.</summary>
    string? EffectiveTimeZone = null)
{
    /// <summary>Company alias for product language (persistence remains Tenant).</summary>
    public int CompanyId => Id;
    public string CompanyName => Name;
    public int TenantId => Id;
}

public class GetTenantBrandingQueryHandler(
    ITenantRepository tenantRepository,
    ITenantContext tenantContext,
    ITenantModuleService tenantModuleService,
    ITenantTimeZoneResolver timeZoneResolver)
    : IRequestHandler<GetTenantBrandingQuery, ApiResponse<TenantBrandingDto>>
{
    public async Task<ApiResponse<TenantBrandingDto>> Handle(GetTenantBrandingQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var row = await tenantRepository.GetBrandingAsync(tenantId, cancellationToken);

        if (row is null)
            return ApiResponse<TenantBrandingDto>.FailResponse("Tenant not found.");

        var modules = await tenantModuleService.GetLegacyModuleKeysAsync(tenantId, cancellationToken);
        return ApiResponse<TenantBrandingDto>.SuccessResponse(
            new TenantBrandingDto(row.Id, row.Name, row.Slug, modules, row.TimeZone,
                TenantTimeZoneHelper.IsValid(row.TimeZone) ? row.TimeZone!.Trim() : timeZoneResolver.DefaultTimeZoneId));
    }
}

public class UpdateTenantBrandingCommandHandler(
    ITenantRepository tenantRepository,
    IPlatformRepository platformRepository,
    IPlatformScope platformScope)
    : IRequestHandler<UpdateTenantBrandingCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateTenantBrandingCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);

        await tenantRepository.UpdateBrandingAsync(
            request.TenantId,
            request.Website,
            request.SupportEmail,
            request.Country,
            request.CurrencyCode,
            request.TimeZone,
            cancellationToken);

        await platformRepository.UpdateTenantClassificationAsync(
            request.TenantId, request.TenantType, request.IndustryType, cancellationToken);

        return ApiResponse<bool>.SuccessResponse(true, "Company contact & locale updated.");
    }
}
