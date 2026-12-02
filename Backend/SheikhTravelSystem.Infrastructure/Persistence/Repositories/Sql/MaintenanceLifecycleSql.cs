using System.Data;
using Dapper;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.Sql;

internal static class DapperNullableExtensions
{
    /// <summary>The first row as a value tuple, or null when there is none (Dapper cannot fill a nullable tuple itself).</summary>
    internal static async Task<T?> FirstOrNullAsync<T>(this IDbConnection connection, CommandDefinition command) where T : struct
        => (await connection.QueryAsync<T>(command)).Select(r => (T?)r).FirstOrDefault();
}

/// <summary>SQL fragments shared by the maintenance lifecycle, command center and programs repositories.</summary>
internal static class MaintenanceLifecycleSql
{
    /// <summary>The company's currency: TenantBranding first, else an active branch's. NULL when neither is set.</summary>
    internal const string CompanyCurrency = """
        SELECT TOP 1 c.CurrencyCode FROM (
            SELECT NULLIF(LTRIM(RTRIM(tb.CurrencyCode)), N'') AS CurrencyCode, 0 AS Pref
            FROM TenantBranding tb WHERE tb.TenantId = @TenantId
            UNION ALL
            SELECT NULLIF(LTRIM(RTRIM(b.CurrencyCode)), N''), 1
            FROM Branches b WHERE b.TenantId = @TenantId AND b.IsActive = 1
        ) c
        WHERE c.CurrencyCode IS NOT NULL
        ORDER BY c.Pref
        """;

    /// <summary>A vehicle that counts as part of the fleet: not deleted, not a draft, not retired.</summary>
    internal const string FleetVehicle = "v.IsDeleted = 0 AND v.Status NOT IN (4, 5)";

    /// <summary>Trip statuses that no longer need the vehicle (Completed, Cancelled, Failed).</summary>
    internal const string TripDone = "9, 10, 11";
}
