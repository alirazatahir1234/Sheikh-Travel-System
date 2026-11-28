using System.Data;
using Dapper;
using Microsoft.Extensions.Options;
using SheikhTravelSystem.Application.Features.GpsTracking.DTOs;
using SheikhTravelSystem.Application.Features.GpsTracking.Services;
using SheikhTravelSystem.Application.Features.Subscriptions;

namespace SheikhTravelSystem.Infrastructure.Services.Subscriptions;

/// <summary>
/// Sits in front of the one place GPS positions are stored. When GPS intake enforcement is on
/// and a company's intake is off (expired, or suspended for longer than its plan keeps
/// recording), the position is dropped: not stored, no trips, no alerts. With the switch off,
/// which is the default, this passes everything straight through.
/// </summary>
public sealed class SubscriptionAwarePositionIngestion(
    IGpsPositionIngestionHelper inner,
    IEntitlementService entitlements,
    IOptionsMonitor<SubscriptionManagementOptions> options) : IGpsPositionIngestionHelper
{
    public Task<int?> ResolveActiveBookingIdAsync(
        IDbConnection connection, int tenantId, int vehicleId, int? explicitBookingId, CancellationToken cancellationToken)
        => inner.ResolveActiveBookingIdAsync(connection, tenantId, vehicleId, explicitBookingId, cancellationToken);

    public async Task IngestAsync(
        IDbConnection connection,
        IngestPositionDto historyDto,
        DateTime recordedAt,
        GpsPositionIngestPlan? plan = null,
        IngestPositionDto? currentLocationDto = null,
        CancellationToken cancellationToken = default)
    {
        if (options.CurrentValue.GpsIntakeEnforcement)
        {
            var tenantId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
                "SELECT TenantId FROM Vehicles WHERE Id = @VehicleId",
                new { historyDto.VehicleId }, cancellationToken: cancellationToken));
            if (tenantId is > 0)
            {
                var entitlement = await entitlements.GetAsync(tenantId.Value, cancellationToken);
                if (!entitlement.GpsIntakeOn) return; // drop, don't store
            }
        }

        await inner.IngestAsync(connection, historyDto, recordedAt, plan, currentLocationDto, cancellationToken);
    }
}
