namespace SheikhTravelSystem.Application.Common.Interfaces.Repositories;

public sealed class ImpersonationCandidate
{
    public int UserId { get; init; }
    public int TenantId { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public int Role { get; init; }
    public string TenantName { get; init; } = string.Empty;
}

public sealed record ImpersonationStart(
    Guid SessionId, int ActorUserId, int TenantId, int TargetUserId, string Reason, DateTime ExpiresAtUtc);

public interface IImpersonationRepository
{
    /// <summary>Active, non-driver users of one company, without the operator.</summary>
    Task<IReadOnlyList<ImpersonationCandidate>> ListCandidatesAsync(int tenantId, int actorUserId, CancellationToken cancellationToken = default);

    Task<ImpersonationCandidate?> GetCandidateAsync(int tenantId, int userId, int actorUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends the operator's open session, stores the new one and writes the audit rows in one
    /// transaction. An audit failure leaves no session behind.
    /// </summary>
    Task StartAsync(ImpersonationStart start, CancellationToken cancellationToken = default);

    /// <summary>Ends a session with its audit row in the same transaction. False when already over.</summary>
    Task<bool> EndAsync(Guid sessionId, int tenantId, int actorUserId, CancellationToken cancellationToken = default);

    Task<bool> IsActiveAsync(Guid sessionId, int tenantId, CancellationToken cancellationToken = default);

    Task LogRequestAsync(Guid sessionId, int tenantId, string method, string path, CancellationToken cancellationToken = default);
}
