using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Common.Interfaces.Repositories;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed class TenantDomainRepository(IDbConnectionFactory dbFactory) : ITenantDomainRepository
{
    private const string Columns = """
        Id, TenantId, Hostname, Status, VerificationToken, IsPrimary, CreatedAt,
        VerifiedAtUtc, LastCheckedAtUtc, LastCheckError
        """;

    public async Task<IReadOnlyList<TenantDomainRow>> ListAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var rows = await connection.QueryAsync<TenantDomainRow>(new CommandDefinition($"""
            SELECT {Columns}
            FROM TenantDomains
            WHERE TenantId = @TenantId
            ORDER BY IsPrimary DESC, Hostname
            """, new { TenantId = tenantId }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<TenantDomainRow?> GetAsync(int tenantId, int id, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.QuerySingleOrDefaultAsync<TenantDomainRow>(new CommandDefinition($"""
            SELECT {Columns}
            FROM TenantDomains
            WHERE Id = @Id AND TenantId = @TenantId
            """, new { Id = id, TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<int> CountAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM TenantDomains WHERE TenantId = @TenantId",
            new { TenantId = tenantId }, cancellationToken: cancellationToken));
    }

    public async Task<int> AddAsync(int tenantId, string hostname, string verificationToken, int? createdByUserId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO TenantDomains (TenantId, Hostname, Status, VerificationToken, IsPrimary, CreatedByUserId)
            OUTPUT inserted.Id
            VALUES (@TenantId, @Hostname, N'Pending', @Token, 0, @UserId)
            """, new { TenantId = tenantId, Hostname = hostname, Token = verificationToken, UserId = createdByUserId },
            cancellationToken: cancellationToken));
    }

    public async Task<bool> HostnameExistsAsync(string hostname, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // PLATFORM-SCOPE: uniqueness is global; only a yes/no leaves this method.
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM TenantDomains WHERE Hostname = @Hostname",
            new { Hostname = hostname }, cancellationToken: cancellationToken)) > 0;
    }

    public async Task RecordCheckAsync(int tenantId, int id, bool verified, string? error, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE TenantDomains
            SET LastCheckedAtUtc = SYSUTCDATETIME(),
                LastCheckError = CASE WHEN @Verified = 1 THEN NULL ELSE @Error END,
                -- A verified domain whose record later disappears stays verified until removed;
                -- a pending one moves to Failed so the UI can say what went wrong.
                Status = CASE WHEN @Verified = 1 THEN N'Verified'
                              WHEN Status = N'Verified' THEN Status
                              ELSE N'Failed' END,
                VerifiedAtUtc = CASE WHEN @Verified = 1 AND VerifiedAtUtc IS NULL THEN SYSUTCDATETIME() ELSE VerifiedAtUtc END
            WHERE Id = @Id AND TenantId = @TenantId
            """, new { Id = id, TenantId = tenantId, Verified = verified, Error = error },
            cancellationToken: cancellationToken));
    }

    public async Task<bool> SetPrimaryAsync(int tenantId, int id, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        var affected = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            IF NOT EXISTS (SELECT 1 FROM TenantDomains WHERE Id = @Id AND TenantId = @TenantId AND Status = N'Verified')
                SELECT 0;
            ELSE
            BEGIN
                UPDATE TenantDomains
                SET IsPrimary = CASE WHEN Id = @Id THEN 1 ELSE 0 END
                WHERE TenantId = @TenantId;
                SELECT 1;
            END
            """, new { Id = id, TenantId = tenantId }, cancellationToken: cancellationToken));
        return affected == 1;
    }

    public async Task<bool> DeleteAsync(int tenantId, int id, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM TenantDomains WHERE Id = @Id AND TenantId = @TenantId",
            new { Id = id, TenantId = tenantId }, cancellationToken: cancellationToken)) > 0;
    }

    public async Task<ResolvedTenantHost?> ResolveVerifiedHostAsync(string hostname, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        // PLATFORM-SCOPE (anonymous sign-in): host -> company. The join pins the row to its own TenantId.
        return await connection.QuerySingleOrDefaultAsync<ResolvedTenantHost>(new CommandDefinition("""
            SELECT TOP 1 t.Id AS TenantId, t.Slug, t.Name
            FROM TenantDomains d
            INNER JOIN Tenants t ON t.Id = d.TenantId
            WHERE d.Hostname = @Hostname AND d.Status = N'Verified' AND t.IsActive = 1
            """, new { Hostname = hostname }, cancellationToken: cancellationToken));
    }
}
