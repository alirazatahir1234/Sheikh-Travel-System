using System.Data;
using Dapper;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;

/// <summary>
/// Concurrency-safe per-tenant, per-year sequence allocator for CargoClear ERP (<c>SGC-2026-000001</c>, <c>CINV-2026-000001</c>).
/// Must be called inside the active DB transaction: <c>UPDLOCK, HOLDLOCK</c> serializes concurrent callers,
/// and seeds cleanly from any pre-existing rows if migrating an existing tenant.
/// </summary>
internal static class CargoNumberAllocator
{
    public enum Kind
    {
        Shipment,
        Invoice
    }

    public static async Task<string> NextAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        int tenantId,
        Kind kind,
        DateTime utcNow,
        CancellationToken ct)
    {
        var year = utcNow.Year;
        var prefix = kind switch
        {
            Kind.Shipment => "SGC",
            _ => "CINV"
        };

        var key = $"{prefix}-{year}";
        var seedPrefix = $"{prefix}-{year}-";

        var sql = kind == Kind.Shipment
            ? """
              DECLARE @Value INT;
              UPDATE Cargo.NumberSequences WITH (UPDLOCK, HOLDLOCK)
              SET @Value = NextValue, NextValue = NextValue + 1
              WHERE TenantId = @TenantId AND SequenceKey = @Key;

              IF @@ROWCOUNT = 0
              BEGIN
                  DECLARE @ExistingMax INT = (
                      SELECT COALESCE(MAX(TRY_CAST(SUBSTRING(ShipmentNo, LEN(@SeedPrefix) + 1, 20) AS INT)), 0)
                      FROM Cargo.Shipments WITH (UPDLOCK, HOLDLOCK)
                      WHERE TenantId = @TenantId AND ShipmentNo LIKE @SeedPrefix + N'%'
                  );
                  SET @Value = @ExistingMax + 1;
                  INSERT INTO Cargo.NumberSequences (TenantId, SequenceKey, NextValue)
                  VALUES (@TenantId, @Key, @Value + 1);
              END

              SELECT @Value;
              """
            : """
              DECLARE @Value INT;
              UPDATE Cargo.NumberSequences WITH (UPDLOCK, HOLDLOCK)
              SET @Value = NextValue, NextValue = NextValue + 1
              WHERE TenantId = @TenantId AND SequenceKey = @Key;

              IF @@ROWCOUNT = 0
              BEGIN
                  DECLARE @ExistingMax INT = (
                      SELECT COALESCE(MAX(TRY_CAST(SUBSTRING(InvoiceNo, LEN(@SeedPrefix) + 1, 20) AS INT)), 0)
                      FROM Cargo.Invoices WITH (UPDLOCK, HOLDLOCK)
                      WHERE TenantId = @TenantId AND InvoiceNo LIKE @SeedPrefix + N'%'
                  );
                  SET @Value = @ExistingMax + 1;
                  INSERT INTO Cargo.NumberSequences (TenantId, SequenceKey, NextValue)
                  VALUES (@TenantId, @Key, @Value + 1);
              END

              SELECT @Value;
              """;

        var next = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            sql,
            new { TenantId = tenantId, Key = key, SeedPrefix = seedPrefix },
            transaction,
            cancellationToken: ct));

        return $"{prefix}-{year}-{next:D6}";
    }

    /// <summary>
    /// Next bilty number of the company: <c>BL-1001</c>, <c>BL-1002</c>, … It never restarts, because drivers and
    /// customers say it on the phone. Holds the company's sequence row until the transaction ends.
    /// </summary>
    public static async Task<string> NextBiltyNoAsync(
        IDbConnection connection, IDbTransaction transaction, int tenantId, CancellationToken ct)
    {
        var next = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            DECLARE @Value INT;
            UPDATE Cargo.NumberSequences WITH (UPDLOCK, HOLDLOCK)
            SET @Value = NextValue, NextValue = NextValue + 1
            WHERE TenantId = @TenantId AND SequenceKey = N'BL';

            IF @@ROWCOUNT = 0
            BEGIN
                SET @Value = 1 + COALESCE((
                    SELECT MAX(TRY_CAST(SUBSTRING(BiltyNo, 4, 17) AS INT))
                    FROM Cargo.Consignments WITH (UPDLOCK, HOLDLOCK)
                    WHERE TenantId = @TenantId AND BiltyNo LIKE N'BL-%'), 1000);
                INSERT INTO Cargo.NumberSequences (TenantId, SequenceKey, NextValue) VALUES (@TenantId, N'BL', @Value + 1);
            END

            SELECT @Value;
            """, new { TenantId = tenantId }, transaction, cancellationToken: ct));
        return $"BL-{next}";
    }
}
