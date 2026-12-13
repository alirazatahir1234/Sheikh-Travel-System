using Dapper;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;

namespace SheikhTravelSystem.Infrastructure.Services.Notifications;

/// <summary>
/// Dapper-backed implementation of <see cref="INotificationPreferencesRepository"/>.
/// Reads are cheap (tenant + event lookup on a PK), writes go through MERGE so the UI can
/// upsert without a round-trip first. Schema is created by NotificationPreferencesMigration
/// (table dbo.TenantNotificationEventPreferences; dbo.NotificationPreferences is the per-user table).
///
/// Never trusts the caller for TenantId — every statement filters WHERE TenantId = @TenantId
/// (CLAUDE.md non-negotiable). EventCode is trimmed lowercase on write so the dispatch
/// engine's lookup (which also normalises) matches.
/// </summary>
public sealed class NotificationPreferencesRepository(IDbConnectionFactory dbFactory) : INotificationPreferencesRepository
{
    private const string TableGuard =
        "SELECT CASE WHEN OBJECT_ID('dbo.TenantNotificationEventPreferences', 'U') IS NOT NULL THEN 1 ELSE 0 END";

    public async Task<IReadOnlyList<NotificationPreferenceDto>> ListAsync(
        int tenantId, CancellationToken cancellationToken = default)
    {
        using var connection = dbFactory.CreateConnection();
        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(TableGuard, cancellationToken: cancellationToken)) != 1)
            return Array.Empty<NotificationPreferenceDto>();

        var rows = await connection.QueryAsync<NotificationPreferenceDto>(new CommandDefinition("""
            SELECT TenantId, EventCode, SmsEnabled, PushEnabled, WebEnabled,
                   QuietHoursStartHour, QuietHoursEndHour, CriticalOverride,
                   UpdatedAt, UpdatedBy
            FROM dbo.TenantNotificationEventPreferences
            WHERE TenantId = @TenantId
            ORDER BY EventCode;
            """,
            new { TenantId = tenantId },
            cancellationToken: cancellationToken));

        return rows.ToList();
    }

    public async Task<ResolvedNotificationPreference> ResolveAsync(
        int tenantId, string eventCode, CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0 || string.IsNullOrWhiteSpace(eventCode))
            return ResolvedNotificationPreference.SystemDefault;

        var code = eventCode.Trim().ToLowerInvariant();

        using var connection = dbFactory.CreateConnection();
        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(TableGuard, cancellationToken: cancellationToken)) != 1)
            return ResolvedNotificationPreference.SystemDefault;

        var row = await connection.QueryFirstOrDefaultAsync<ResolvedRow?>(new CommandDefinition("""
            SELECT TOP(1) SmsEnabled, PushEnabled, WebEnabled,
                          QuietHoursStartHour, QuietHoursEndHour, CriticalOverride
            FROM dbo.TenantNotificationEventPreferences
            WHERE TenantId = @TenantId AND EventCode = @EventCode;
            """,
            new { TenantId = tenantId, EventCode = code },
            cancellationToken: cancellationToken));

        return row is null
            ? ResolvedNotificationPreference.SystemDefault
            : new ResolvedNotificationPreference(
                row.SmsEnabled, row.PushEnabled, row.WebEnabled,
                row.QuietHoursStartHour, row.QuietHoursEndHour, row.CriticalOverride);
    }

    public async Task<NotificationPreferenceDto> UpsertAsync(
        int tenantId,
        string eventCode,
        UpsertNotificationPreferenceRequest request,
        string actor,
        CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0)
            throw new ArgumentOutOfRangeException(nameof(tenantId));
        if (string.IsNullOrWhiteSpace(eventCode))
            throw new ArgumentException("Event code is required.", nameof(eventCode));

        var code = eventCode.Trim().ToLowerInvariant();
        var auditActor = string.IsNullOrWhiteSpace(actor) ? "system" : actor;

        // Quiet hours must either both be set or both null; and 0-23 range. We enforce it
        // here on top of the CHECK constraints so the caller gets a clean 400 message.
        var (start, end) = (request.QuietHoursStartHour, request.QuietHoursEndHour);
        if (start is null != end is null)
            throw new ArgumentException("Quiet hours require both start and end, or neither.");
        if (start is int s && (s < 0 || s > 23))
            throw new ArgumentOutOfRangeException(nameof(request), "QuietHoursStartHour must be 0-23.");
        if (end is int e && (e < 0 || e > 23))
            throw new ArgumentOutOfRangeException(nameof(request), "QuietHoursEndHour must be 0-23.");

        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
            MERGE dbo.TenantNotificationEventPreferences WITH (HOLDLOCK) AS tgt
            USING (SELECT @TenantId AS TenantId, @EventCode AS EventCode) AS src
                ON tgt.TenantId = src.TenantId AND tgt.EventCode = src.EventCode
            WHEN MATCHED THEN
                UPDATE SET
                    SmsEnabled          = @SmsEnabled,
                    PushEnabled         = @PushEnabled,
                    WebEnabled          = @WebEnabled,
                    QuietHoursStartHour = @QuietStart,
                    QuietHoursEndHour   = @QuietEnd,
                    CriticalOverride    = @CriticalOverride,
                    UpdatedAt           = SYSUTCDATETIME(),
                    UpdatedBy           = @Actor
            WHEN NOT MATCHED THEN
                INSERT (TenantId, EventCode, SmsEnabled, PushEnabled, WebEnabled,
                        QuietHoursStartHour, QuietHoursEndHour, CriticalOverride, UpdatedBy)
                VALUES (@TenantId, @EventCode, @SmsEnabled, @PushEnabled, @WebEnabled,
                        @QuietStart, @QuietEnd, @CriticalOverride, @Actor);
            """,
            new
            {
                TenantId = tenantId,
                EventCode = code,
                request.SmsEnabled,
                request.PushEnabled,
                request.WebEnabled,
                QuietStart = request.QuietHoursStartHour,
                QuietEnd = request.QuietHoursEndHour,
                request.CriticalOverride,
                Actor = auditActor
            },
            cancellationToken: cancellationToken));

        var row = await connection.QueryFirstAsync<NotificationPreferenceDto>(new CommandDefinition("""
            SELECT TenantId, EventCode, SmsEnabled, PushEnabled, WebEnabled,
                   QuietHoursStartHour, QuietHoursEndHour, CriticalOverride,
                   UpdatedAt, UpdatedBy
            FROM dbo.TenantNotificationEventPreferences
            WHERE TenantId = @TenantId AND EventCode = @EventCode;
            """,
            new { TenantId = tenantId, EventCode = code },
            cancellationToken: cancellationToken));

        return row;
    }

    public async Task DeleteAsync(
        int tenantId, string eventCode, string actor, CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0 || string.IsNullOrWhiteSpace(eventCode))
            return;

        var code = eventCode.Trim().ToLowerInvariant();
        using var connection = dbFactory.CreateConnection();
        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM dbo.TenantNotificationEventPreferences
            WHERE TenantId = @TenantId AND EventCode = @EventCode;
            """,
            new { TenantId = tenantId, EventCode = code },
            cancellationToken: cancellationToken));
        _ = actor; // audit trail future: hook into AuditEngine here if needed
    }

    private sealed record ResolvedRow(
        bool SmsEnabled,
        bool PushEnabled,
        bool WebEnabled,
        int? QuietHoursStartHour,
        int? QuietHoursEndHour,
        bool CriticalOverride);
}
