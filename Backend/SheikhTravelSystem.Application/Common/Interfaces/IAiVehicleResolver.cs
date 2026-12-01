namespace SheikhTravelSystem.Application.Common.Interfaces;

/// <summary>One vehicle the AI assistant matched from a plate, name, code or IMEI.</summary>
public sealed record AiResolvedVehicle(int VehicleId, string? Plate, string? Name);

/// <summary>
/// Turns what a user calls a vehicle ("BWY 217", "bwy-217", a name, a tracker IMEI) into
/// vehicle ids for the AI tools. The tenant always comes from the caller's login, never from
/// the model or the question.
/// </summary>
public interface IAiVehicleResolver
{
    /// <summary>Best matches first, at most five. Empty when nothing matches.</summary>
    Task<IReadOnlyList<AiResolvedVehicle>> ResolveAsync(
        string query,
        int tenantId,
        CancellationToken cancellationToken = default);
}
