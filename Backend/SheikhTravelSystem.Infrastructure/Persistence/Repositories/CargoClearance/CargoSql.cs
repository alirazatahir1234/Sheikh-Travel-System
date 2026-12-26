using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using SheikhTravelSystem.Application.Common.Exceptions;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories.CargoClearance;

internal static class CargoSql
{
    public const int DefaultListLimit = 500;

    /// <summary>
    /// Reads zero or one row into a value tuple and returns <c>null</c> when there is none.
    /// Avoids Dapper 2.0.35's bug where <c>QueryFirstOrDefaultAsync&lt;(…)?&gt;</c> returns <c>null</c> even when a row exists.
    /// </summary>
    internal static async Task<T?> QuerySingleOrNullAsync<T>(this IDbConnection connection, CommandDefinition command)
        where T : struct
        => (await connection.QueryAsync<T>(command)).Select(r => (T?)r).SingleOrDefault();

    public static string EscapeLike(string value)
        => value.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");

    public static string? ToLikePattern(string? search)
        => string.IsNullOrWhiteSpace(search) ? null : $"%{EscapeLike(search.Trim())}%";

    public static decimal ConvertToTargetCurrency(
        decimal amount,
        string sourceCurrency,
        decimal sourceRateToPkr,
        string targetCurrency,
        decimal targetRateToPkr)
    {
        if (string.Equals(sourceCurrency?.Trim(), targetCurrency?.Trim(), StringComparison.OrdinalIgnoreCase))
            return Math.Round(amount, 2);

        var safeSourceRate = sourceRateToPkr > 0m ? sourceRateToPkr : 1m;
        var safeTargetRate = targetRateToPkr > 0m ? targetRateToPkr : 1m;
        return Math.Round((amount * safeSourceRate) / safeTargetRate, 2);
    }

    public static async Task EnsureRecordExistsAsync(
        IDbConnection connection,
        string sql,
        object parameters,
        string entityName,
        object key,
        IDbTransaction? transaction = null,
        CancellationToken ct = default)
    {
        var count = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(sql, parameters, transaction, cancellationToken: ct));
        if (count == 0)
            throw new NotFoundException(entityName, key);
    }

    /// <summary>
    /// Refuses when a final (not estimated) duty assessment on the shipment is not fully paid. Call inside the
    /// transaction that moves the goods, with the shipment row locked.
    /// </summary>
    public static async Task EnsureNoUnpaidDutyAsync(
        IDbConnection connection, IDbTransaction transaction, int tenantId, int shipmentId, CancellationToken ct)
    {
        var unpaid = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1)
            FROM Customs.Assessments a
            INNER JOIN Customs.Declarations d ON d.Id = a.DeclarationId AND d.TenantId = a.TenantId
            OUTER APPLY (
                SELECT COALESCE(SUM(inAssessmentCurrency.Amount), 0) AS Amount
                FROM (
                    SELECT CASE WHEN UPPER(p.CurrencyCode) = UPPER(a.CurrencyCode)
                                THEN p.Amount
                                ELSE ROUND(p.Amount * p.ExchangeRate, 2)
                           END AS Amount
                    FROM Customs.Payments p
                    WHERE p.TenantId = a.TenantId AND p.AssessmentId = a.Id AND p.Status = N'Completed'
                ) inAssessmentCurrency
            ) paid
            WHERE a.TenantId = @TenantId AND d.ShipmentId = @ShipmentId
              AND d.IsDeleted = 0 AND d.Status <> N'Cancelled'
              AND a.IsEstimated = 0 AND a.Status <> N'Adjusted'
              AND a.TotalAssessedAmount - paid.Amount > 0.01;
            """,
            new { TenantId = tenantId, ShipmentId = shipmentId }, transaction, cancellationToken: ct));

        if (unpaid > 0)
            throw new ConflictException("Duty on this shipment is not fully paid yet.");
    }

    public static async Task<T> ExecuteUniqueAsync<T>(Func<Task<T>> operation, string duplicateMessage)
    {
        try
        {
            return await operation();
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            throw new ConflictException(duplicateMessage);
        }
    }
}
