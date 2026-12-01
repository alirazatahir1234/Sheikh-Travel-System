using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Services.Ai.Mcp;

/// <summary>
/// Tenant-scoped lookup of a vehicle by id, plate, code, tracker IMEI or name.
/// Plates compare without spaces/dashes/case, so "bwy-217" = "BWY 217" = "BWY217".
/// </summary>
public sealed class AiVehicleResolver(IDbConnectionFactory dbFactory) : IAiVehicleResolver
{
    private const string Sql = """
        SELECT TOP 5 v.Id AS VehicleId, v.RegistrationNumber AS Plate, v.Name
        FROM Vehicles v
        WHERE v.TenantId = @TenantId AND v.IsDeleted = 0
          AND (
                (@Id IS NOT NULL AND v.Id = @Id)
             OR (@Norm <> N'' AND REPLACE(REPLACE(REPLACE(UPPER(v.RegistrationNumber), N' ', N''), N'-', N''), N'_', N'') = @Norm)
             OR (@Norm <> N'' AND REPLACE(REPLACE(REPLACE(UPPER(ISNULL(v.VehicleCode, N'')), N' ', N''), N'-', N''), N'_', N'') = @Norm)
             OR EXISTS (SELECT 1 FROM GpsDevices d
                        WHERE d.VehicleId = v.Id AND d.IsDeleted = 0 AND d.UniqueId = @Raw
                          AND (d.TenantId = @TenantId OR d.TenantId IS NULL))
             OR (LEN(@Raw) >= 3 AND v.Name LIKE @Like ESCAPE N'\')
             OR (LEN(@Norm) >= 3 AND REPLACE(REPLACE(UPPER(v.RegistrationNumber), N' ', N''), N'-', N'') LIKE @NormLike)
          )
        ORDER BY
          CASE
            WHEN @Id IS NOT NULL AND v.Id = @Id THEN 0
            WHEN REPLACE(REPLACE(REPLACE(UPPER(v.RegistrationNumber), N' ', N''), N'-', N''), N'_', N'') = @Norm THEN 1
            WHEN REPLACE(REPLACE(REPLACE(UPPER(ISNULL(v.VehicleCode, N'')), N' ', N''), N'-', N''), N'_', N'') = @Norm THEN 2
            ELSE 3
          END,
          v.RegistrationNumber
        """;

    public async Task<IReadOnlyList<AiResolvedVehicle>> ResolveAsync(
        string query,
        int tenantId,
        CancellationToken cancellationToken = default)
    {
        var raw = (query ?? string.Empty).Trim();
        if (tenantId <= 0 || raw.Length == 0)
            return [];

        var norm = NormalizePlate(raw);
        int? id = int.TryParse(raw, out var n) && n > 0 ? n : null;

        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<AiResolvedVehicle>(new CommandDefinition(
            Sql,
            new
            {
                TenantId = tenantId,
                Id = id,
                Raw = raw,
                Norm = norm,
                Like = "%" + EscapeLike(raw) + "%",
                NormLike = "%" + EscapeLike(norm) + "%"
            },
            commandTimeout: 5,
            cancellationToken: cancellationToken));

        var list = rows.ToList();
        // An exact plate / code / id match wins outright; partial name hits only matter when there is none.
        var exact = list
            .Where(r => (id is not null && r.VehicleId == id) || NormalizePlate(r.Plate ?? string.Empty) == norm)
            .ToList();
        return exact.Count > 0 ? exact : list;
    }

    /// <summary>"bwy-217", "BWY 217", " bwy_217 " → "BWY217".</summary>
    public static string NormalizePlate(string value)
        => new string((value ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    private static string EscapeLike(string value)
        => value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[");
}
