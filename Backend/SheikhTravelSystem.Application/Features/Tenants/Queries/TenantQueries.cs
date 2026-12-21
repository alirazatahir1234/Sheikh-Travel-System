using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Platform;

namespace SheikhTravelSystem.Application.Features.Tenants.Queries;

public record GetTenantBrandingQuery : IRequest<ApiResponse<TenantBrandingDto>>;

public record UpdateTenantBrandingCommand(
    int TenantId,
    string? Website,
    string? SupportEmail,
    string? Country,
    string? CurrencyCode,
    string? TimeZone) : IRequest<ApiResponse<bool>>;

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
    IPlatformScope platformScope,
    IPlatformRepository platformRepository,
    IDbConnectionFactory dbFactory,
    IAuditEngine auditEngine)
    : IRequestHandler<UpdateTenantBrandingCommand, ApiResponse<bool>>
{
    public async Task<ApiResponse<bool>> Handle(UpdateTenantBrandingCommand request, CancellationToken cancellationToken)
    {
        platformScope.EnsureTenantAccess(request.TenantId);

        // Guard: an archived company must be restored first (409).
        var archiveCheck = await platformRepository.GetTenantArchiveCheckAsync(request.TenantId, cancellationToken)
            ?? throw new NotFoundException("Tenant", request.TenantId);
        if (archiveCheck.DeletedAt is not null)
            throw new ConflictException("Restore the company first.", "company_archived");

        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();
        try
        {
            var old = await tenantRepository.UpdateBrandingAsync(
                connection, tx,
                request.TenantId,
                request.Website,
                request.SupportEmail,
                request.Country,
                request.CurrencyCode,
                request.TimeZone,
                cancellationToken);

            var diff = TenantAuditPayloads.Branding(
                old?.Website, request.Website,
                old?.SupportEmail, request.SupportEmail,
                old?.Country, request.Country,
                old?.CurrencyCode, request.CurrencyCode,
                old?.TimeZone, request.TimeZone);

            if (diff is var (oldVals, newVals))
            {
                await auditEngine.RecordAsync(new AuditEventWrite(
                    EventKey: TenantAuditEventKeys.BrandingUpdate,
                    EntityType: "Tenant",
                    EntityId: request.TenantId,
                    Action: "Update",
                    OldValues: oldVals,
                    NewValues: newVals,
                    Success: true,
                    Message: "Company contact and locale updated",
                    TenantId: request.TenantId,
                    TargetTenantId: request.TenantId,
                    FailPolicy: AuditFailPolicy.FailClosed), connection, tx, cancellationToken);
            }

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        return ApiResponse<bool>.SuccessResponse(true, "Company contact & locale updated.");
    }
}
