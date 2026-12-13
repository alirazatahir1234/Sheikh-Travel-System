using System.Data;
using Dapper;

namespace SheikhTravelSystem.Infrastructure.Persistence;

/// <summary>
/// An IMEI is one physical tracker, so it may be active in one company only. Device callbacks
/// (<c>GpsDeviceApiKeyAttribute</c>) resolve the company from the IMEI alone: the same IMEI active
/// in two companies could send one company's positions to the other. Re-registering after a soft
/// delete, and company-less rows imported by the Traccar sync, are not blocked.
/// </summary>
public static class GpsDeviceImeiOwnership
{
    public const string OtherCompanyMessage =
        "This IMEI is registered to another company. Remove it there first, or contact support.";

    internal const string OtherCompanySql = """
        SELECT CASE WHEN EXISTS (
            SELECT 1 FROM GpsDevices
            WHERE UniqueId = @UniqueId
              AND IsDeleted = 0
              AND TenantId IS NOT NULL
              AND TenantId <> @TenantId
              AND (@ExcludeId IS NULL OR Id <> @ExcludeId)
        ) THEN 1 ELSE 0 END
        """;

    public static async Task<bool> IsActiveInOtherCompanyAsync(
        IDbConnection connection,
        string uniqueId,
        int tenantId,
        int? excludeDeviceId,
        CancellationToken cancellationToken)
    {
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            OtherCompanySql,
            new { UniqueId = uniqueId.Trim(), TenantId = tenantId, ExcludeId = excludeDeviceId },
            cancellationToken: cancellationToken));
    }
}
