using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;

namespace SheikhTravelSystem.Application.Features.GpsTracking.Queries;

public record GetDriverScoreRankingQuery(
    DateTime? FromDate,
    DateTime? ToDate,
    int? BranchId = null,
    int? DepartmentId = null,
    int? VehicleId = null,
    /// <summary>
    /// When true, fan out to live Traccar stops/events for idle minutes and harsh fallback.
    /// Default false — Overall / Safety / Fuel / On-time KPIs use SQL (GpsAlertEvents + trips + fuel).
    /// </summary>
    bool IncludeTraccarEnrichment = false,
    /// <summary>
    /// Rank against the whole company, ignoring the caller's branch/department scope. Server-side use only:
    /// the caller must return nothing but its own row (see <see cref="GetMyDriverPerformanceQueryHandler"/>).
    /// </summary>
    bool CompanyWide = false)
    : IRequest<ApiResponse<List<DriverScoreDto>>>;

/// <summary>
/// Attributes GpsTrips to drivers via an AssignmentHistory time-window overlap join (GpsTrips has no
/// DriverId column). Overspeed and harsh brake/accel come from GpsAlertEvents.DriverId (harsh
/// persisted by Traccar event sync). Live Traccar idle/events are opt-in via
/// <see cref="GetDriverScoreRankingQuery.IncludeTraccarEnrichment"/> — skipped on the KPI/list path.
/// Results are cached briefly per tenant + period + filters + weights + the caller's data scope.
/// </summary>
public class GetDriverScoreRankingQueryHandler(
    IGpsTrackingRepository gpsTrackingRepository,
    IDriverPerformanceScoringRepository scoringRepository,
    ITenantContext tenantContext,
    ICurrentUserService currentUser,
    IDataScopeEngine dataScopeEngine,
    IAppCache cache)
    : IRequestHandler<GetDriverScoreRankingQuery, ApiResponse<List<DriverScoreDto>>>
{
    public const string CacheKeyPrefix = "gps:driver-ranking:";

    public async Task<ApiResponse<List<DriverScoreDto>>> Handle(
        GetDriverScoreRankingQuery request,
        CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var fromDate = request.FromDate ?? DateTime.UtcNow.AddDays(-7);
        var toDate = request.ToDate ?? DateTime.UtcNow;

        // Weights change Overall — include fingerprint so a weight save cannot serve stale scores.
        var weights = await scoringRepository.GetOrCreateWeightsAsync(tenantId, cancellationToken);
        var weightKey =
            $"{weights.SafetyWeight:0.##}:{weights.FuelWeight:0.##}:{weights.OnTimeWeight:0.##}";
        var traccarKey = request.IncludeTraccarEnrichment ? "trc" : "sql";
        // With no dates the window ends at "now", so a key to the tick never repeated and every call
        // paid for the full trips fan-out (~51 s on the shared VM). Keyed to the minute, calls share it.
        var cacheKey =
            $"{CacheKeyPrefix}{tenantId}:{ToCacheMinute(fromDate):O}:{ToCacheMinute(toDate):O}" +
            $":b{request.BranchId?.ToString() ?? "all"}" +
            $":d{request.DepartmentId?.ToString() ?? "all"}" +
            $":v{request.VehicleId?.ToString() ?? "all"}" +
            $":w{weightKey}:{traccarKey}" +
            $":s{await ScopeKeyAsync(request, tenantId, cancellationToken)}";

        return await cache.GetOrCreateAsync(
            cacheKey,
            AppCacheTtl.DriverScoreRanking,
            ct => gpsTrackingRepository.GetDriverScoreRankingAsync(request, ct),
            cancellationToken);
    }

    // The trips behind the ranking are clamped to the caller's branches/departments, so the clamp is part
    // of the key: without it a branch manager could be served the company-wide list an admin just cached.
    // Keyed by scope, not by user, so people with the same scope still share one expensive result.
    private async Task<string> ScopeKeyAsync(
        GetDriverScoreRankingQuery request, int tenantId, CancellationToken cancellationToken)
    {
        if (request.CompanyWide || currentUser.UserId is not int userId)
            return "all";

        var scope = await dataScopeEngine.ResolveAsync(userId, tenantId, cancellationToken);
        return scope.IsCompanyWide
            ? "all"
            : $"{scope.Mode}-b{string.Join(',', scope.BranchIds.Order())}-d{string.Join(',', scope.DepartmentIds.Order())}";
    }

    private static DateTime ToCacheMinute(DateTime d) =>
        new(d.Ticks - d.Ticks % TimeSpan.TicksPerMinute, d.Kind);
}
