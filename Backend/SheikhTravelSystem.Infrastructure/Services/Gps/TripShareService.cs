using System.Globalization;
using Dapper;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.GpsTracking.Traccar;
using SheikhTravelSystem.Application.Features.GpsTracking.TripShare;

namespace SheikhTravelSystem.Infrastructure.Services.Gps;

/// <summary>
/// Signed, expiring read-only links to one trip's playback. The token carries
/// tenant, vehicle and window, protected by ASP.NET Data Protection with a time
/// limit, so it can be neither forged nor widened, and needs no table.
/// </summary>
public sealed class TripShareService(
    IDataProtectionProvider dataProtection,
    IDbConnectionFactory dbFactory,
    ITenantContext tenantContext,
    ITraccarClient traccarClient,
    IConfiguration configuration) : ITripShareService
{
    public const int DefaultHours = 24;
    public const int MaxHours = 24 * 7;
    private static readonly TimeSpan MaxWindow = TimeSpan.FromDays(7);

    private ITimeLimitedDataProtector Protector =>
        dataProtection.CreateProtector("SheikhGo.TripShare.v1").ToTimeLimitedDataProtector();

    public async Task<TripShareLinkDto> CreateAsync(
        CreateTripShareRequest request, CancellationToken cancellationToken)
    {
        if (request.To <= request.From || request.To - request.From > MaxWindow)
            throw new ArgumentException("Share window must be positive and at most 7 days.");

        var tenantId = tenantContext.GetRequiredTenantId();
        using (var connection = dbFactory.CreateConnection())
        {
            var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM Vehicles WHERE Id = @VehicleId AND TenantId = @TenantId AND IsDeleted = 0",
                new { request.VehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));
            if (exists == 0) throw new NotFoundException("Vehicle", request.VehicleId);
        }

        var hours = Math.Clamp(request.ExpiresInHours ?? DefaultHours, 1, MaxHours);
        var expires = DateTime.UtcNow.AddHours(hours);
        var payload = string.Join('|',
            tenantId.ToString(CultureInfo.InvariantCulture),
            request.VehicleId.ToString(CultureInfo.InvariantCulture),
            ToUtc(request.From).Ticks.ToString(CultureInfo.InvariantCulture),
            ToUtc(request.To).Ticks.ToString(CultureInfo.InvariantCulture));
        var token = Protector.Protect(payload, expires);

        // The ERP serves /trip-share/:token; same origin as the portal pages.
        var baseUrl = (configuration["App:PublicWebBaseUrl"]
            ?? configuration["PortalPaymentGateway:ReturnBaseUrl"]
            ?? string.Empty).TrimEnd('/');
        return new TripShareLinkDto(token, $"{baseUrl}/trip-share/{Uri.EscapeDataString(token)}", expires);
    }

    public async Task<SharedTripDto?> LoadAsync(string token, CancellationToken cancellationToken)
    {
        string payload;
        DateTimeOffset expiration;
        try
        {
            payload = Protector.Unprotect(token, out expiration);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null; // tampered, foreign or expired
        }

        var parts = payload.Split('|');
        if (parts.Length != 4
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var tenantId)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var vehicleId)
            || !long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var fromTicks)
            || !long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var toTicks))
            return null;

        var from = new DateTime(fromTicks, DateTimeKind.Utc);
        var to = new DateTime(toTicks, DateTimeKind.Utc);

        using var connection = dbFactory.CreateConnection();
        var vehicle = await connection.QueryFirstOrDefaultAsync<(string? Name, string? Plate, int? TraccarDeviceId)>(
            new CommandDefinition(
                """
                SELECT v.Name, v.RegistrationNumber, d.TraccarDeviceId
                FROM Vehicles v
                LEFT JOIN GpsDevices d ON d.Id = v.GpsDeviceId AND d.IsDeleted = 0
                WHERE v.Id = @VehicleId AND v.TenantId = @TenantId AND v.IsDeleted = 0
                """,
                new { VehicleId = vehicleId, TenantId = tenantId },
                cancellationToken: cancellationToken));

        // Vehicle deleted, moved to another company or unlinked since the link was made.
        if (vehicle.TraccarDeviceId is not int deviceId || deviceId <= 0) return null;

        var bundle = await TripReplayLoader.LoadFromTraccarAsync(
            traccarClient, deviceId, from, to, cancellationToken);

        return new SharedTripDto(
            vehicle.Name, vehicle.Plate, from, to, expiration.UtcDateTime,
            bundle.Route, bundle.Playback, bundle.Stops, bundle.Events, bundle.Summary,
            bundle.TimeZoneId);
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
