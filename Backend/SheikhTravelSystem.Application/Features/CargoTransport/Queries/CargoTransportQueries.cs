using MediatR;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoTransport.Queries;

public sealed record SearchCargoPartiesQuery(string? Search) : IRequest<IReadOnlyList<CargoPartyDto>>;

public sealed class SearchCargoPartiesQueryHandler(ICargoTransportRepository repository, ITenantContext tenantContext)
    : IRequestHandler<SearchCargoPartiesQuery, IReadOnlyList<CargoPartyDto>>
{
    public Task<IReadOnlyList<CargoPartyDto>> Handle(SearchCargoPartiesQuery r, CancellationToken ct)
        => repository.SearchPartiesAsync(tenantContext.GetRequiredTenantId(), r.Search, ct);
}

public sealed record GetCargoPlacesQuery : IRequest<IReadOnlyList<CargoPlaceDto>>;

public sealed class GetCargoPlacesQueryHandler(ICargoTransportRepository repository, ITenantContext tenantContext)
    : IRequestHandler<GetCargoPlacesQuery, IReadOnlyList<CargoPlaceDto>>
{
    public Task<IReadOnlyList<CargoPlaceDto>> Handle(GetCargoPlacesQuery r, CancellationToken ct)
        => repository.GetRecentPlacesAsync(tenantContext.GetRequiredTenantId(), ct);
}

/// <summary>Bilties of the last 7 days and every older one not delivered yet. A search looks through all of them.</summary>
public sealed record GetBiltiesQuery(BiltyStatus? Status, string? Search, int Page = 1, int PageSize = 25) : IRequest<PagedResult<BiltyListItemDto>>
{
    public const int WindowDays = 7;
}

public sealed class GetBiltiesQueryHandler(
    ICargoTransportRepository repository, ICargoArrivalService arrivals, ITenantContext tenantContext,
    ICurrentUserService currentUser, IDataScopeEngine dataScope)
    : IRequestHandler<GetBiltiesQuery, PagedResult<BiltyListItemDto>>
{
    public async Task<PagedResult<BiltyListItemDto>> Handle(GetBiltiesQuery r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var paging = new PagedRequest { Page = r.Page, PageSize = r.PageSize };
        var page = await repository.GetBiltiesAsync(
            tenantId, new BiltyFilter(r.Status, r.Search, GetBiltiesQuery.WindowDays, paging.Page, paging.PageSize), ct);

        var loadIds = page.Items.Where(b => b.LoadId.HasValue).Select(b => b.LoadId!.Value).Distinct().ToList();
        if (loadIds.Count == 0) return page;

        // The list never asks the route service itself: it reuses the last answer, or the straight-line estimate.
        var loads = await arrivals.WithArrivalsAsync(
            tenantId,
            await repository.GetOpenLoadsAsync(tenantId, await dataScope.ForCargoAsync(currentUser, tenantId, ct), loadIds, ct),
            askRouteService: false, ct);
        var expected = loads.SelectMany(l => l.Bilties).ToDictionary(b => b.Id, b => b.ExpectedAt);
        page.Items = page.Items.Select(b => b with { ExpectedAt = expected.GetValueOrDefault(b.Id) }).ToList();
        return page;
    }
}

public sealed record GetBiltySummaryQuery : IRequest<BiltySummaryDto>;

public sealed class GetBiltySummaryQueryHandler(ICargoTransportRepository repository, ITenantContext tenantContext)
    : IRequestHandler<GetBiltySummaryQuery, BiltySummaryDto>
{
    public Task<BiltySummaryDto> Handle(GetBiltySummaryQuery r, CancellationToken ct)
        => repository.GetSummaryAsync(tenantContext.GetRequiredTenantId(), GetBiltiesQuery.WindowDays, ct);
}

public sealed record GetBiltyQuery(int Id) : IRequest<BiltyDetailDto?>;

public sealed class GetBiltyQueryHandler(
    ICargoTransportRepository repository, ICargoArrivalService arrivals, ITenantContext tenantContext,
    ICurrentUserService currentUser, IDataScopeEngine dataScope) : IRequestHandler<GetBiltyQuery, BiltyDetailDto?>
{
    public async Task<BiltyDetailDto?> Handle(GetBiltyQuery r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var scope = await dataScope.ForCargoAsync(currentUser, tenantId, ct);
        var bilty = await repository.GetBiltyAsync(tenantId, r.Id, scope, ct);
        if (bilty?.Vehicle is null) return bilty;

        var load = (await arrivals.WithArrivalsAsync(
            tenantId, await repository.GetOpenLoadsAsync(tenantId, scope, [bilty.Vehicle.LoadId], ct), askRouteService: true, ct)).FirstOrDefault();
        var own = load?.Bilties.FirstOrDefault(b => b.Id == bilty.Id);
        return bilty with
        {
            Vehicle = bilty.Vehicle with
            {
                Position = load?.Position,
                DriverPhone = load?.DriverPhone,
                KmLeft = own?.KmLeft,
                ExpectedAt = own?.ExpectedAt
            }
        };
    }
}

public sealed record FindBiltyByCodeQuery(string Code) : IRequest<int?>;

public sealed class FindBiltyByCodeQueryHandler(ICargoTransportRepository repository, ITenantContext tenantContext)
    : IRequestHandler<FindBiltyByCodeQuery, int?>
{
    public Task<int?> Handle(FindBiltyByCodeQuery r, CancellationToken ct)
        => repository.FindByCodeAsync(tenantContext.GetRequiredTenantId(), r.Code, ct);
}

public sealed record GetBiltyTrackQuery(int Id) : IRequest<CargoTrackDto?>;

public sealed class GetBiltyTrackQueryHandler(
    ICargoTransportRepository repository, ITenantContext tenantContext, ICurrentUserService currentUser, IDataScopeEngine dataScope)
    : IRequestHandler<GetBiltyTrackQuery, CargoTrackDto?>
{
    public async Task<CargoTrackDto?> Handle(GetBiltyTrackQuery r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        return await repository.GetBiltyTrackAsync(tenantId, r.Id, await dataScope.ForCargoAsync(currentUser, tenantId, ct), ct);
    }
}

public sealed record GetCargoVehiclesQuery : IRequest<IReadOnlyList<CargoVehicleDto>>;

public sealed class GetCargoVehiclesQueryHandler(
    ICargoTransportRepository repository, ICargoArrivalService arrivals, ITenantContext tenantContext,
    ICurrentUserService currentUser, IDataScopeEngine dataScope) : IRequestHandler<GetCargoVehiclesQuery, IReadOnlyList<CargoVehicleDto>>
{
    public async Task<IReadOnlyList<CargoVehicleDto>> Handle(GetCargoVehiclesQuery r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var scope = await dataScope.ForCargoAsync(currentUser, tenantId, ct);
        var vehicles = await repository.GetVehiclesAsync(tenantId, scope, ct);
        var busy = vehicles.Where(v => v.BusyLoadId.HasValue).Select(v => v.BusyLoadId!.Value).ToList();
        if (busy.Count == 0) return vehicles;

        var loads = (await arrivals.WithArrivalsAsync(
            tenantId, await repository.GetOpenLoadsAsync(tenantId, scope, busy, ct), askRouteService: false, ct)).ToDictionary(l => l.LoadId);
        return vehicles.Select(v =>
        {
            if (v.BusyLoadId is not int id || !loads.TryGetValue(id, out var load)) return v;
            var last = load.Bilties.OrderByDescending(b => b.KmLeft ?? 0).FirstOrDefault();
            // Without a position nobody knows which stop is the last one, so all of them are named.
            var to = last?.KmLeft is null ? string.Join(", ", load.Bilties.Select(b => b.DestinationCity).Distinct()) : last.DestinationCity;
            return v with { BusyTo = to.Length == 0 ? null : to, BusyExpectedAt = last?.ExpectedAt, BusySince = load.LoadedAt, BusyBilties = load.Bilties.Count };
        }).ToList();
    }
}

public sealed record GetLiveCargoLoadsQuery : IRequest<IReadOnlyList<CargoLoadDto>>;

public sealed class GetLiveCargoLoadsQueryHandler(
    ICargoTransportRepository repository, ICargoArrivalService arrivals, ITenantContext tenantContext,
    ICurrentUserService currentUser, IDataScopeEngine dataScope) : IRequestHandler<GetLiveCargoLoadsQuery, IReadOnlyList<CargoLoadDto>>
{
    public async Task<IReadOnlyList<CargoLoadDto>> Handle(GetLiveCargoLoadsQuery r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var loads = await repository.GetOpenLoadsAsync(tenantId, await dataScope.ForCargoAsync(currentUser, tenantId, ct), null, ct);
        return await arrivals.WithArrivalsAsync(tenantId, loads, askRouteService: true, ct);
    }
}

public sealed record GetCargoLoadQuery(int LoadId) : IRequest<CargoLoadDto?>;

public sealed class GetCargoLoadQueryHandler(
    ICargoTransportRepository repository, ITenantContext tenantContext, ICurrentUserService currentUser, IDataScopeEngine dataScope)
    : IRequestHandler<GetCargoLoadQuery, CargoLoadDto?>
{
    public async Task<CargoLoadDto?> Handle(GetCargoLoadQuery r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        return await repository.GetLoadAsync(tenantId, r.LoadId, await dataScope.ForCargoAsync(currentUser, tenantId, ct), ct);
    }
}

public sealed record GetCargoLoadTrackQuery(int LoadId) : IRequest<CargoTrackDto?>;

public sealed class GetCargoLoadTrackQueryHandler(
    ICargoTransportRepository repository, ITenantContext tenantContext, ICurrentUserService currentUser, IDataScopeEngine dataScope)
    : IRequestHandler<GetCargoLoadTrackQuery, CargoTrackDto?>
{
    public async Task<CargoTrackDto?> Handle(GetCargoLoadTrackQuery r, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        return await repository.GetLoadTrackAsync(tenantId, r.LoadId, await dataScope.ForCargoAsync(currentUser, tenantId, ct), ct);
    }
}
