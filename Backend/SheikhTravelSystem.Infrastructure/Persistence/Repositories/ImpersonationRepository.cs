using System.Data;
using System.Text.Json;
using Dapper;
using SheikhTravelSystem.Application.Common;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;
using SheikhTravelSystem.Domain.Enums;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed class ImpersonationRepository(IDbConnectionFactory dbFactory, IAuditEngine auditEngine)
    : IImpersonationRepository
{
    private const string CandidateSql = """
        SELECT u.Id AS UserId, u.TenantId, u.FullName, u.Email, u.Role, t.Name AS TenantName
        FROM Users u
        INNER JOIN Tenants t ON t.Id = u.TenantId
        WHERE u.TenantId = @TenantId
          AND u.IsDeleted = 0 AND u.IsActive = 1
          AND u.Role <> @DriverRole
          AND u.Id <> @ActorUserId
        """;

    private sealed class SessionKey
    {
        public Guid Id { get; init; }
        public int TenantId { get; init; }
    }

    public async Task<IReadOnlyList<ImpersonationCandidate>> ListCandidatesAsync(
        int tenantId, int actorUserId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<ImpersonationCandidate>(new CommandDefinition(
            CandidateSql + " ORDER BY u.FullName",
            new { TenantId = tenantId, ActorUserId = actorUserId, DriverRole = (int)UserRole.Driver },
            cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<ImpersonationCandidate?> GetCandidateAsync(
        int tenantId, int userId, int actorUserId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<ImpersonationCandidate>(new CommandDefinition(
            CandidateSql + " AND u.Id = @UserId",
            new { TenantId = tenantId, UserId = userId, ActorUserId = actorUserId, DriverRole = (int)UserRole.Driver },
            cancellationToken: cancellationToken));
    }

    public async Task StartAsync(ImpersonationStart start, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();

        // PLATFORM-SCOPE: one open session per operator, whichever company it was for.
        var replaced = (await connection.QueryAsync<SessionKey>(new CommandDefinition("""
            UPDATE ImpersonationSessions
            SET EndedAtUtc = SYSUTCDATETIME(), EndReason = N'replaced'
            OUTPUT inserted.Id, inserted.TenantId
            WHERE ActorUserId = @ActorUserId AND EndedAtUtc IS NULL AND ExpiresAtUtc > SYSUTCDATETIME()
            """, new { start.ActorUserId }, tx, cancellationToken: cancellationToken))).ToList();

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO ImpersonationSessions (Id, ActorUserId, TenantId, TargetUserId, Reason, ExpiresAtUtc)
            VALUES (@SessionId, @ActorUserId, @TenantId, @TargetUserId, @Reason, @ExpiresAtUtc)
            """, start, tx, cancellationToken: cancellationToken));

        foreach (var old in replaced)
            await AuditAsync(connection, tx, "End", old.Id, old.TenantId, start.ActorUserId,
                "Support session ended: replaced by a new one", new { endReason = "replaced" }, cancellationToken);

        await AuditAsync(connection, tx, "Start", start.SessionId, start.TenantId, start.ActorUserId,
            $"SheikhGo support started a read-only view as user #{start.TargetUserId}: {start.Reason}",
            new { targetUserId = start.TargetUserId, reason = start.Reason, expiresAtUtc = start.ExpiresAtUtc },
            cancellationToken);

        tx.Commit();
    }

    public async Task<bool> EndAsync(
        Guid sessionId, int tenantId, int actorUserId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (connection.State != ConnectionState.Open)
            connection.Open();
        using var tx = connection.BeginTransaction();

        var ended = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE ImpersonationSessions
            SET EndedAtUtc = SYSUTCDATETIME(), EndReason = N'exit'
            WHERE Id = @SessionId AND TenantId = @TenantId AND ActorUserId = @ActorUserId AND EndedAtUtc IS NULL
            """, new { SessionId = sessionId, TenantId = tenantId, ActorUserId = actorUserId }, tx,
            cancellationToken: cancellationToken));

        if (ended == 0)
        {
            tx.Rollback();
            return false;
        }

        await AuditAsync(connection, tx, "End", sessionId, tenantId, actorUserId,
            "Support session ended", new { endReason = "exit" }, cancellationToken);
        tx.Commit();
        return true;
    }

    public async Task<bool> IsActiveAsync(Guid sessionId, int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // The operator and the viewed user must both still be active.
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(1)
            FROM ImpersonationSessions s
            INNER JOIN Users actor ON actor.Id = s.ActorUserId AND actor.IsDeleted = 0 AND actor.IsActive = 1
            INNER JOIN Users viewed ON viewed.Id = s.TargetUserId AND viewed.TenantId = s.TenantId
                AND viewed.IsDeleted = 0 AND viewed.IsActive = 1
            WHERE s.Id = @SessionId AND s.TenantId = @TenantId
              AND s.EndedAtUtc IS NULL AND s.ExpiresAtUtc > SYSUTCDATETIME()
            """, new { SessionId = sessionId, TenantId = tenantId }, cancellationToken: cancellationToken)) > 0;
    }

    public async Task LogRequestAsync(
        Guid sessionId, int tenantId, string method, string path, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO ImpersonationRequests (SessionId, TenantId, Method, Path)
            VALUES (@SessionId, @TenantId, @Method, @Path)
            """, new
            {
                SessionId = sessionId,
                TenantId = tenantId,
                Method = method.Length <= 10 ? method : method[..10],
                Path = path.Length <= 300 ? path : path[..300]
            }, cancellationToken: cancellationToken));
    }

    // SG-07: the audit row shares the transaction and fails closed.
    private Task AuditAsync(
        IDbConnection connection, IDbTransaction tx, string action, Guid sessionId, int tenantId, int actorUserId,
        string message, object detail, CancellationToken cancellationToken) =>
        auditEngine.RecordAsync(new AuditEventWrite(
            EventKey: AuditEventKeys.Impersonation,
            EntityType: "ImpersonationSession",
            Action: action,
            NewValues: JsonSerializer.Serialize(new { sessionId, detail }),
            Success: true,
            Message: message,
            TenantId: tenantId,
            TargetTenantId: tenantId,
            ActorTenantId: PlatformTenant.Id,
            UserId: actorUserId,
            FailPolicy: AuditFailPolicy.FailClosed), connection, tx, cancellationToken);
}
