using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.CargoTransport.DTOs;

namespace SheikhTravelSystem.Application.Features.CargoTransport;

public interface ICargoTransportRepository
{
    // Customers and places
    Task<IReadOnlyList<CargoPartyDto>> SearchPartiesAsync(int tenantId, string? search, CancellationToken ct = default);
    Task<CargoPartyDto> CreatePartyAsync(int tenantId, int? userId, CargoPartyDto party, CancellationToken ct = default);
    Task<IReadOnlyList<CargoPlaceDto>> GetRecentPlacesAsync(int tenantId, CancellationToken ct = default);

    // Bilties
    Task<PagedResult<BiltyListItemDto>> GetBiltiesAsync(int tenantId, BiltyFilter filter, CancellationToken ct = default);
    Task<BiltySummaryDto> GetSummaryAsync(int tenantId, int days, CancellationToken ct = default);
    Task<BiltyDetailDto?> GetBiltyAsync(int tenantId, int id, DataScopeResult? scope, CancellationToken ct = default);
    Task<int?> FindByCodeAsync(int tenantId, string publicCode, CancellationToken ct = default);

    /// <summary>Saves the bilty and its packages. The same <see cref="SaveBiltyRequest.ClientRequestId"/> twice gives the first bilty again.</summary>
    Task<SavedBilty> CreateBiltyAsync(int tenantId, int? userId, Guid clientRequestId, SaveBiltyRequest request, CancellationToken ct = default);
    Task<bool> UpdateBiltyAsync(int tenantId, int? userId, int id, SaveBiltyRequest request, CancellationToken ct = default);
    Task<bool> CancelBiltyAsync(int tenantId, int? userId, int id, string reason, CancellationToken ct = default);

    // Vehicles. A company without GPS & Fleet writes down its own: they are ordinary vehicles, so a tracker can be added later.
    Task<IReadOnlyList<CargoVehicleDto>> GetVehiclesAsync(int tenantId, DataScopeResult? scope, CancellationToken ct = default);
    /// <summary>Adds the vehicle. A number that was stopped before comes back with what is given now.</summary>
    Task<int> CreateVehicleAsync(int tenantId, int? userId, DataScopeResult? scope, SaveCargoVehicleRequest request, CancellationToken ct = default);
    Task<bool> UpdateVehicleAsync(int tenantId, int? userId, DataScopeResult? scope, int vehicleId, SaveCargoVehicleRequest request, CancellationToken ct = default);
    /// <summary>Takes the vehicle off the list; its trips stay in the record.</summary>
    Task<bool> StopVehicleAsync(int tenantId, DataScopeResult? scope, int vehicleId, CancellationToken ct = default);

    // Loads
    Task<SavedLoad> CreateLoadAsync(int tenantId, int? userId, DataScopeResult? scope, CreateLoadRequest request, CancellationToken ct = default);
    Task<bool> UnloadAsync(int tenantId, int? userId, DataScopeResult? scope, int loadId, UnloadRequest request, CancellationToken ct = default);
    Task<bool> DeliverAsync(int tenantId, int? userId, DataScopeResult? scope, int biltyId, DeliverRequest request, CancellationToken ct = default);
    Task<CargoLoadDto?> GetLoadAsync(int tenantId, int loadId, DataScopeResult? scope, CancellationToken ct = default);

    /// <summary>Open loads with their goods and positions; <paramref name="loadIds"/> null means all of them.</summary>
    Task<IReadOnlyList<CargoLoadDto>> GetOpenLoadsAsync(int tenantId, DataScopeResult? scope, IReadOnlyCollection<int>? loadIds, CancellationToken ct = default);
    Task<CargoTrackDto?> GetLoadTrackAsync(int tenantId, int loadId, DataScopeResult? scope, CancellationToken ct = default);
    Task<CargoTrackDto?> GetBiltyTrackAsync(int tenantId, int biltyId, DataScopeResult? scope, CancellationToken ct = default);

    // Route cache: one question to the route service per load every ten minutes, however many people look.
    Task<bool> TryClaimRouteAsync(int tenantId, int loadId, DateTime utcNow, CancellationToken ct = default);
    Task SaveRouteAsync(int tenantId, int loadId, CargoRoute route, string? polyline, CancellationToken ct = default);

    /// <summary>Writes "Left" and "Reached" for every open load of every company. Returns how many were written.</summary>
    Task<int> RecordMovementsAsync(CancellationToken ct = default);
}

public sealed record BiltyFilter(BiltyStatus? Status, string? Search, int Days, int Page, int PageSize);

public sealed record SaveBiltyRequest(
    int SenderId,
    int ReceiverId,
    string Goods,
    string Packing,
    int PackageCount,
    decimal WeightKg,
    decimal? GoodsValue,
    string? Reason,
    decimal Freight,
    string CurrencyCode,
    FreightTerm PaymentTerm);

public sealed record SavedBilty(int Id, string BiltyNo, bool IsNew);

/// <param name="PayloadKg">Used, and remembered on the vehicle, only when the vehicle has none yet.</param>
/// <param name="Driver">Who drives this one trip, when it is not the usual driver.</param>
public sealed record CreateLoadRequest(Guid ClientRequestId, int VehicleId, IReadOnlyList<int> BiltyIds, decimal? PayloadKg, CargoDriver? Driver = null);

public sealed record CargoDriver(string Name, string? Phone);

public sealed record SaveCargoVehicleRequest(string Plate, string VehicleType, decimal PayloadKg, CargoDriver? Driver);

public sealed record SavedLoad(int Id, bool IsNew);

/// <param name="AtVehicle">Take the coordinates from the vehicle's own position.</param>
public sealed record UnloadRequest(IReadOnlyList<int> BiltyIds, string Place, bool AtVehicle, double? Latitude, double? Longitude);

public sealed record DeliverRequest(string ReceivedBy, string? Phone, string? Note);

/// <summary>Fills in kilometres left and arrival times, asking the route service only when the last answer is old.</summary>
public interface ICargoArrivalService
{
    Task<IReadOnlyList<CargoLoadDto>> WithArrivalsAsync(int tenantId, IReadOnlyList<CargoLoadDto> loads, bool askRouteService, CancellationToken ct = default);
}
