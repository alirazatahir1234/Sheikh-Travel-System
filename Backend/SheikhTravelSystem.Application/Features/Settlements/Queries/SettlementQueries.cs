using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.Settlements.DTOs;

namespace SheikhTravelSystem.Application.Features.Settlements.Queries;

public record GetSettlementsQuery(
    int Page = 1,
    int PageSize = 20,
    int? DriverId = null,
    string? Status = null
) : IRequest<ApiResponse<PagedResult<SettlementDto>>>;

public class GetSettlementsQueryHandler(
    IDriverSettlementRepository settlementRepository,
    ITenantContext tenantContext)
    : IRequestHandler<GetSettlementsQuery, ApiResponse<PagedResult<SettlementDto>>>
{
    public async Task<ApiResponse<PagedResult<SettlementDto>>> Handle(
        GetSettlementsQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await settlementRepository.GetPagedAsync(
            tenantId, request.Page, request.PageSize, request.DriverId, request.Status, cancellationToken);
        return ApiResponse<PagedResult<SettlementDto>>.SuccessResponse(result);
    }
}

public record GetSettlementByIdQuery(int Id) : IRequest<ApiResponse<SettlementDetailDto>>;

public class GetSettlementByIdQueryHandler(
    IDriverSettlementRepository settlementRepository,
    ITenantContext tenantContext)
    : IRequestHandler<GetSettlementByIdQuery, ApiResponse<SettlementDetailDto>>
{
    public async Task<ApiResponse<SettlementDetailDto>> Handle(
        GetSettlementByIdQuery request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var settlement = await settlementRepository.GetByIdAsync(request.Id, tenantId, cancellationToken)
            ?? throw new NotFoundException("Settlement", request.Id);
        return ApiResponse<SettlementDetailDto>.SuccessResponse(settlement);
    }
}

public record GetMyDriverSettlementsQuery(int Page = 1, int PageSize = 50)
    : IRequest<ApiResponse<PagedResult<SettlementDto>>>;

public record GetOwnerEarningsQuery(DateTime? FromDate, DateTime? ToDate)
    : IRequest<ApiResponse<OwnerEarningsSummaryDto>>;

public class GetOwnerEarningsQueryHandler(
    IDriverSettlementRepository settlementRepository,
    ITenantContext tenantContext)
    : IRequestHandler<GetOwnerEarningsQuery, ApiResponse<OwnerEarningsSummaryDto>>
{
    public async Task<ApiResponse<OwnerEarningsSummaryDto>> Handle(
        GetOwnerEarningsQuery request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var today = now.Date;
        var weekStart = today.AddDays(-(int)today.DayOfWeek);
        var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var from = request.FromDate ?? weekStart.AddDays(-21);
        var to = request.ToDate ?? now;
        var tenantId = tenantContext.GetRequiredTenantId();
        var result = await settlementRepository.GetOwnerEarningsAsync(tenantId, from, to, cancellationToken);
        return ApiResponse<OwnerEarningsSummaryDto>.SuccessResponse(result);
    }
}

public class GetMyDriverSettlementsQueryHandler(
    IDriverSettlementRepository settlementRepository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser)
    : IRequestHandler<GetMyDriverSettlementsQuery, ApiResponse<PagedResult<SettlementDto>>>
{
    public async Task<ApiResponse<PagedResult<SettlementDto>>> Handle(
        GetMyDriverSettlementsQuery request, CancellationToken cancellationToken)
    {
        var driverId = currentUser.DriverId;
        if (!driverId.HasValue)
            return ApiResponse<PagedResult<SettlementDto>>.FailResponse("Driver context required.");

        var result = await settlementRepository.GetPagedAsync(
            tenantContext.GetRequiredTenantId(),
            request.Page,
            request.PageSize,
            driverId.Value,
            null,
            cancellationToken);
        return ApiResponse<PagedResult<SettlementDto>>.SuccessResponse(result);
    }
}
