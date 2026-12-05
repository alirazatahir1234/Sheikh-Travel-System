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
