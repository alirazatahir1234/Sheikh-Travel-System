using System.Security.Cryptography;
using System.Text;
using Dapper;
using Microsoft.Extensions.Logging;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;

namespace SheikhTravelSystem.Infrastructure.Authentication;

/// <summary>
/// SQL-backed auth sessions with optional tenant-wide concurrency
/// (<see cref="AuthSessionLimits.MaxActiveSessionsPerTenant"/>; 0 = unlimited).
/// </summary>
public sealed class AuthSessionService(
    IDbConnectionFactory dbFactory,
    ILogger<AuthSessionService> logger) : IAuthSessionService
{
    public async Task<AuthSessionCreateResult> CreateSessionAsync(
        int tenantId,
        int userId,
        string refreshToken,
        DateTime refreshExpiryUtc,
        string clientKind,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();

        using var tx = connection.BeginTransaction();

        var maxSessions = AuthSessionLimits.MaxActiveSessionsPerTenant;
        if (maxSessions > 0)
        {
            var activeCount = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT COUNT(1)
                FROM dbo.AuthSessions WITH (UPDLOCK, HOLDLOCK)
                WHERE TenantId = @TenantId
                  AND RevokedAtUtc IS NULL
                  AND RefreshTokenExpiryUtc > SYSUTCDATETIME()
                """,
                new { TenantId = tenantId },
                transaction: tx,
                cancellationToken: cancellationToken));

            if (activeCount >= maxSessions)
            {
                tx.Rollback();
                logger.LogInformation(
                    "Blocked login for tenant {TenantId}: already {ActiveCount} active sessions (limit {Limit})",
                    tenantId, activeCount, maxSessions);
                return AuthSessionCreateResult.Blocked();
            }
        }

        var sessionId = Guid.NewGuid();
        var hash = HashRefreshToken(refreshToken);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.AuthSessions
                (Id, TenantId, UserId, RefreshTokenHash, RefreshTokenExpiryUtc, CreatedAtUtc, ClientKind)
            VALUES
                (@Id, @TenantId, @UserId, @Hash, @Expiry, SYSUTCDATETIME(), @ClientKind)
            """,
            new
            {
                Id = sessionId,
                TenantId = tenantId,
                UserId = userId,
                Hash = hash,
                Expiry = refreshExpiryUtc,
                ClientKind = Truncate(clientKind, 20)
            },
            transaction: tx,
            cancellationToken: cancellationToken));

        // Mirror onto Users for legacy single-token callers / driver refresh paths.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.Users
            SET RefreshToken = @RefreshToken, RefreshTokenExpiryTime = @Expiry
            WHERE Id = @UserId
            """,
            new { RefreshToken = refreshToken, Expiry = refreshExpiryUtc, UserId = userId },
            transaction: tx,
            cancellationToken: cancellationToken));

        tx.Commit();
        return AuthSessionCreateResult.Created(sessionId);
    }

    public async Task<AuthSessionRecord?> FindActiveByRefreshTokenAsync(
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return null;

        using var connection = dbFactory.CreateConnection();
        var hash = HashRefreshToken(refreshToken);

        if (!_graceColumnMissing)
        {
            try
            {
                // The previous token stays valid for a short grace window after rotation: a refresh
                // whose response never reached the phone (mobile network drop), or the background
                // GPS isolate refreshing alongside the app, must not end the session. The window is
                // short on purpose, so a stolen old token cannot keep a parallel session alive.
                return await connection.QueryFirstOrDefaultAsync<AuthSessionRecord>(
                    new CommandDefinition("""
                        SELECT TOP (1)
                               Id, TenantId, UserId, RefreshTokenExpiryUtc, CreatedAtUtc, RevokedAtUtc,
                               RevokeReason, ClientKind,
                               CAST(CASE WHEN RefreshTokenHash = @Hash THEN 0 ELSE 1 END AS BIT) AS MatchedPrevious
                        FROM dbo.AuthSessions
                        WHERE (RefreshTokenHash = @Hash
                               OR (PreviousRefreshTokenHash = @Hash
                                   AND PreviousRefreshTokenValidUntilUtc > SYSUTCDATETIME()))
                          AND RevokedAtUtc IS NULL
                          AND RefreshTokenExpiryUtc > SYSUTCDATETIME()
                        ORDER BY CASE WHEN RefreshTokenHash = @Hash THEN 0 ELSE 1 END
                        """,
                        new { Hash = hash },
                        cancellationToken: cancellationToken));
            }
            catch (Exception ex) when (IsMissingGraceColumn(ex))
            {
                MarkGraceColumnMissing(ex);
            }
        }

        // Fallback before AuthSessionRefreshGraceMigration has run: current token only.
        return await connection.QueryFirstOrDefaultAsync<AuthSessionRecord>(
            new CommandDefinition("""
                SELECT TOP (1)
                       Id, TenantId, UserId, RefreshTokenExpiryUtc, CreatedAtUtc, RevokedAtUtc,
                       RevokeReason, ClientKind, CAST(0 AS BIT) AS MatchedPrevious
                FROM dbo.AuthSessions
                WHERE RefreshTokenHash = @Hash
                  AND RevokedAtUtc IS NULL
                  AND RefreshTokenExpiryUtc > SYSUTCDATETIME()
                """,
                new { Hash = hash },
                cancellationToken: cancellationToken));
    }

    public async Task RotateRefreshTokenAsync(
        Guid sessionId,
        int userId,
        string newRefreshToken,
        DateTime refreshExpiryUtc,
        CancellationToken cancellationToken = default)
    {
        if (!_graceColumnMissing)
        {
            try
            {
                await RotateCoreAsync(sessionId, userId, newRefreshToken, refreshExpiryUtc, keepPrevious: true, cancellationToken);
                return;
            }
            catch (Exception ex) when (IsMissingGraceColumn(ex))
            {
                MarkGraceColumnMissing(ex);
            }
        }

        await RotateCoreAsync(sessionId, userId, newRefreshToken, refreshExpiryUtc, keepPrevious: false, cancellationToken);
    }

    private async Task RotateCoreAsync(
        Guid sessionId,
        int userId,
        string newRefreshToken,
        DateTime refreshExpiryUtc,
        bool keepPrevious,
        CancellationToken cancellationToken)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();

        var sql = keepPrevious
            ? """
              UPDATE dbo.AuthSessions
              SET PreviousRefreshTokenHash = RefreshTokenHash,
                  PreviousRefreshTokenValidUntilUtc = DATEADD(SECOND, @GraceSeconds, SYSUTCDATETIME()),
                  RefreshTokenHash = @Hash,
                  RefreshTokenExpiryUtc = @Expiry,
                  LastSeenAtUtc = SYSUTCDATETIME()
              WHERE Id = @Id AND RevokedAtUtc IS NULL
              """
            : """
              UPDATE dbo.AuthSessions
              SET RefreshTokenHash = @Hash,
                  RefreshTokenExpiryUtc = @Expiry,
                  LastSeenAtUtc = SYSUTCDATETIME()
              WHERE Id = @Id AND RevokedAtUtc IS NULL
              """;
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { Id = sessionId, Hash = HashRefreshToken(newRefreshToken), Expiry = refreshExpiryUtc, GraceSeconds = RefreshGraceSeconds },
            transaction: tx,
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.Users
            SET RefreshToken = @RefreshToken, RefreshTokenExpiryTime = @Expiry
            WHERE Id = @UserId
            """,
            new { RefreshToken = newRefreshToken, Expiry = refreshExpiryUtc, UserId = userId },
            transaction: tx,
            cancellationToken: cancellationToken));

        tx.Commit();
    }

    /// <summary>Set once the grace column is known to be absent (migration not applied yet).</summary>
    private static volatile bool _graceColumnMissing;

    /// <summary>How long a rotated-out refresh token is still accepted (lost response / parallel refresh).</summary>
    internal const int RefreshGraceSeconds = 120;

    private static bool IsMissingGraceColumn(Exception ex) =>
        ex.Message.Contains("PreviousRefreshToken", StringComparison.OrdinalIgnoreCase);

    private void MarkGraceColumnMissing(Exception ex)
    {
        _graceColumnMissing = true;
        logger.LogWarning(
            ex,
            "AuthSessions.PreviousRefreshTokenHash is missing; refresh-token grace is off until AuthSessionRefreshGraceMigration runs.");
    }

    public async Task RevokeSessionAsync(
        Guid sessionId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.AuthSessions
            SET RevokedAtUtc = SYSUTCDATETIME(), RevokeReason = @Reason
            WHERE Id = @Id AND RevokedAtUtc IS NULL
            """,
            new { Id = sessionId, Reason = Truncate(reason, 40) },
            cancellationToken: cancellationToken));
    }

    public async Task RevokeCurrentAsync(
        int userId,
        Guid? sessionId,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();

        if (sessionId is Guid sid)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.AuthSessions
                SET RevokedAtUtc = SYSUTCDATETIME(), RevokeReason = @Reason
                WHERE Id = @Id AND UserId = @UserId AND RevokedAtUtc IS NULL
                """,
                new { Id = sid, UserId = userId, Reason = AuthSessionLimits.RevokeReasonLogout },
                transaction: tx,
                cancellationToken: cancellationToken));
        }
        else
        {
            // Legacy tokens without sid: revoke all active sessions for this user.
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.AuthSessions
                SET RevokedAtUtc = SYSUTCDATETIME(), RevokeReason = @Reason
                WHERE UserId = @UserId AND RevokedAtUtc IS NULL
                """,
                new { UserId = userId, Reason = AuthSessionLimits.RevokeReasonLogout },
                transaction: tx,
                cancellationToken: cancellationToken));
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.Users
            SET RefreshToken = NULL, RefreshTokenExpiryTime = NULL
            WHERE Id = @UserId
            """,
            new { UserId = userId },
            transaction: tx,
            cancellationToken: cancellationToken));

        tx.Commit();
    }

    public async Task RevokeAllForUserAsync(
        int userId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.AuthSessions
            SET RevokedAtUtc = SYSUTCDATETIME(), RevokeReason = @Reason
            WHERE UserId = @UserId AND RevokedAtUtc IS NULL
            """,
            new { UserId = userId, Reason = Truncate(reason, 40) },
            transaction: tx,
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.Users
            SET RefreshToken = NULL, RefreshTokenExpiryTime = NULL
            WHERE Id = @UserId
            """,
            new { UserId = userId },
            transaction: tx,
            cancellationToken: cancellationToken));

        tx.Commit();
    }

    public async Task<AuthSessionStatus> GetStatusAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // Dapper 2.0.x returns null for QuerySingleOrDefaultAsync<TNullableValueTuple?> even when a
        // row exists — that made every JWT with a sid claim look like AuthSessionStatus.Missing.
        // Map to a reference type so "no row" is a real null and active sessions validate.
        var row = await connection.QuerySingleOrDefaultAsync<SessionStatusRow>(
            new CommandDefinition("""
                SELECT RevokedAtUtc, RevokeReason, RefreshTokenExpiryUtc
                FROM dbo.AuthSessions WHERE Id = @Id
                """,
                new { Id = sessionId },
                cancellationToken: cancellationToken));

        if (row is null)
            return AuthSessionStatus.Missing;

        if (row.RevokedAtUtc is not null)
        {
            return string.Equals(row.RevokeReason, AuthSessionLimits.RevokeReasonSuperseded, StringComparison.OrdinalIgnoreCase)
                ? AuthSessionStatus.Superseded
                : AuthSessionStatus.Revoked;
        }

        if (row.RefreshTokenExpiryUtc <= DateTime.UtcNow)
            return AuthSessionStatus.Expired;

        return AuthSessionStatus.Active;
    }

    private sealed class SessionStatusRow
    {
        public DateTime? RevokedAtUtc { get; init; }
        public string? RevokeReason { get; init; }
        public DateTime RefreshTokenExpiryUtc { get; init; }
    }

    public async Task TouchAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        try
        {
            using var connection = dbFactory.CreateConnection();
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.AuthSessions
                SET LastSeenAtUtc = SYSUTCDATETIME()
                WHERE Id = @Id AND RevokedAtUtc IS NULL
                """,
                new { Id = sessionId },
                cancellationToken: cancellationToken));
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to touch auth session {SessionId}", sessionId);
        }
    }

    internal static string HashRefreshToken(string refreshToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken));
        return Convert.ToHexString(bytes);
    }

    private static string? Truncate(string? value, int max)
        => string.IsNullOrEmpty(value) ? value : (value.Length <= max ? value : value[..max]);
}
