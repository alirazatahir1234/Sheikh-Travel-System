using System.Data;
using Dapper;
using SheikhTravelSystem.Application.Common.Exceptions;
using SheikhTravelSystem.Application.Features.Subscriptions;
using SheikhTravelSystem.Application.Features.Subscriptions.Rules;

namespace SheikhTravelSystem.Infrastructure.Persistence.Repositories;

public sealed partial class SubscriptionRepository
{
    // ── Overrides ───────────────────────────────────────────────────────────────────────────

    private sealed class OverrideRow
    {
        public int Id { get; set; }
        public int TenantId { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string Key { get; set; } = string.Empty;
        public int? Value { get; set; }
        public DateTime StartsOn { get; set; }
        public DateTime? ExpiresOn { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public int? RequestedByUserId { get; set; }
        public string? RequestedByName { get; set; }
        public DateTime RequestedAtUtc { get; set; }
        public int? ApprovedByUserId { get; set; }
        public string? ApprovedByName { get; set; }
        public DateTime? ApprovedAtUtc { get; set; }
        public string? TimeZoneId { get; set; }
    }

    private const string OverrideSelect = """
        SELECT o.Id, o.TenantId, o.Kind, o.[Key], o.Value, o.StartsOn, o.ExpiresOn, o.Status, o.Reason,
               o.RequestedByUserId, o.RequestedByName, o.RequestedAtUtc, o.ApprovedByUserId, o.ApprovedByName, o.ApprovedAtUtc
        FROM SubscriptionOverrides o
        """;

    private static OverrideRecord ToOverride(OverrideRow r) => new(
        r.Id, r.TenantId, r.Kind, r.Key, r.Value, Date(r.StartsOn), Date(r.ExpiresOn), r.Status, r.Reason,
        r.RequestedByUserId, r.RequestedByName, r.RequestedAtUtc, r.ApprovedByUserId, r.ApprovedByName, r.ApprovedAtUtc);

    private static async Task<IReadOnlyList<OverrideRecord>> LoadOverridesAsync(
        IDbConnection connection, IDbTransaction? tx, int tenantId, CancellationToken ct)
        => (await connection.QueryAsync<OverrideRow>(new CommandDefinition(
            OverrideSelect + " WHERE o.TenantId = @TenantId ORDER BY o.Id DESC",
            new { TenantId = tenantId }, transaction: tx, cancellationToken: ct))).Select(ToOverride).ToList();

    public async Task<IReadOnlyList<OverrideRecord>> GetOverridesAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await LoadOverridesAsync(connection, null, tenantId, ct);
    }

    private static async Task<OverrideRecord> LockOverrideAsync(
        IDbConnection connection, IDbTransaction tx, int tenantId, int overrideId, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<OverrideRow>(new CommandDefinition("""
            SELECT o.Id, o.TenantId, o.Kind, o.[Key], o.Value, o.StartsOn, o.ExpiresOn, o.Status, o.Reason,
                   o.RequestedByUserId, o.RequestedByName, o.RequestedAtUtc, o.ApprovedByUserId, o.ApprovedByName, o.ApprovedAtUtc
            FROM SubscriptionOverrides o WITH (UPDLOCK, ROWLOCK)
            WHERE o.Id = @Id AND o.TenantId = @TenantId
            """, new { Id = overrideId, TenantId = tenantId }, transaction: tx, cancellationToken: ct));
        return row is null ? throw new NotFoundException("Override", overrideId) : ToOverride(row);
    }

    private static string OverrideText(OverrideRecord o)
    {
        var label = SubscriptionLabels.Override(o.Kind, o.Key);
        var value = o.Kind is OverrideRecord.KindLimit or OverrideRecord.KindRule
            ? $" = {(o.Value is { } v ? v.ToString() : "unlimited")}"
            : string.Empty;
        var until = o.ExpiresOn is { } e ? $", until {e:d MMM yyyy}" : string.Empty;
        return $"{label}{value}{until}";
    }

    public async Task<int> AddOverrideAsync(
        int tenantId, string kind, string key, int? value, DateOnly startsOn, DateOnly? expiresOn, string reason,
        bool needsSecondApprover, SubscriptionActor actor, CancellationToken ct = default)
    {
        var utcNow = DateTimeOffset.UtcNow;
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        _ = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
            ?? throw new NotFoundException("Subscription", tenantId);

        var duplicate = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(*) FROM SubscriptionOverrides
            WHERE TenantId = @TenantId AND [Key] = @Key AND Status IN (N'Active', N'Pending')
              AND (Kind = @Kind OR (Kind IN (N'AddModule', N'RemoveModule') AND @Kind IN (N'AddModule', N'RemoveModule')))
            """, new { TenantId = tenantId, Kind = kind, Key = key }, transaction: tx, cancellationToken: ct));
        if (duplicate > 0)
            throw new SubscriptionRuleException($"An override for {SubscriptionLabels.Override(kind, key)} already exists. Remove it first.");

        var status = needsSecondApprover ? OverrideRecord.StatusPending : OverrideRecord.StatusActive;
        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO SubscriptionOverrides (
                TenantId, Kind, [Key], Value, StartsOn, ExpiresOn, Status, Reason,
                RequestedByUserId, RequestedByName, RequestedAtUtc, ApprovedByUserId, ApprovedByName, ApprovedAtUtc)
            VALUES (
                @TenantId, @Kind, @Key, @Value, @StartsOn, @ExpiresOn, @Status, @Reason,
                @UserId, @UserName, @Now,
                CASE WHEN @Status = N'Active' THEN @UserId END,
                CASE WHEN @Status = N'Active' THEN @UserName END,
                CASE WHEN @Status = N'Active' THEN @Now END);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new
        {
            TenantId = tenantId,
            Kind = kind,
            Key = key,
            Value = value,
            StartsOn = Db(startsOn),
            ExpiresOn = Db(expiresOn),
            Status = status,
            Reason = Truncate(reason, 500),
            actor.UserId,
            UserName = Truncate(actor.Name, 200),
            Now = utcNow.UtcDateTime
        }, transaction: tx, cancellationToken: ct));

        var record = new OverrideRecord(id, tenantId, kind, key, value, startsOn, expiresOn, status, reason,
            actor.UserId, actor.Name, utcNow.UtcDateTime, null, null, null);
        var added = new SubscriptionEventDraft(
            needsSecondApprover ? "OverrideRequested" : "OverrideAdded", SubscriptionEventDraft.CategoryOverride,
            $"Override {(needsSecondApprover ? "requested" : "added")}: {OverrideText(record)}", reason,
            Data: new { overrideId = id, kind, key, value, startsOn, expiresOn, status });

        await MutateInTransactionAsync(connection, tx, tenantId, null, actor, utcNow, (_, _, _) => null, ct, [added]);
        tx.Commit();
        return id;
    }

    public async Task ApproveOverrideAsync(int tenantId, int overrideId, SubscriptionActor actor, CancellationToken ct = default)
    {
        var utcNow = DateTimeOffset.UtcNow;
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        _ = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
            ?? throw new NotFoundException("Subscription", tenantId);
        var o = await LockOverrideAsync(connection, tx, tenantId, overrideId, ct);

        if (o.Status != OverrideRecord.StatusPending)
            throw new SubscriptionRuleException("This override is not waiting for approval.");
        if (o.RequestedByUserId is not null && o.RequestedByUserId == actor.UserId)
            throw new SubscriptionRuleException("A second approver must approve this override. You requested it.");

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE SubscriptionOverrides
            SET Status = N'Active', ApprovedByUserId = @UserId, ApprovedByName = @UserName, ApprovedAtUtc = @Now
            WHERE Id = @Id AND TenantId = @TenantId;
            """, new { Id = overrideId, TenantId = tenantId, actor.UserId, UserName = Truncate(actor.Name, 200), Now = utcNow.UtcDateTime },
            transaction: tx, cancellationToken: ct));

        var approved = new SubscriptionEventDraft("OverrideApproved", SubscriptionEventDraft.CategoryOverride,
            $"Override approved: {OverrideText(o)}", o.Reason, Data: new { overrideId, requestedBy = o.RequestedByUserId });
        await MutateInTransactionAsync(connection, tx, tenantId, null, actor, utcNow, (_, _, _) => null, ct, [approved]);
        tx.Commit();
    }

    public async Task CloseOverrideAsync(
        int tenantId, int overrideId, string newStatus, string reason, SubscriptionActor actor, CancellationToken ct = default)
    {
        var utcNow = DateTimeOffset.UtcNow;
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        _ = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
            ?? throw new NotFoundException("Subscription", tenantId);
        var o = await LockOverrideAsync(connection, tx, tenantId, overrideId, ct);

        var allowed = (o.Status, newStatus) switch
        {
            (OverrideRecord.StatusPending, OverrideRecord.StatusRejected) => true,
            (OverrideRecord.StatusActive, OverrideRecord.StatusRemoved) => true,
            (OverrideRecord.StatusActive, OverrideRecord.StatusExpired) => true,
            _ => false
        };
        if (!allowed)
            throw new SubscriptionRuleException($"An override that is {o.Status} cannot become {newStatus}.");

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE SubscriptionOverrides
            SET Status = @Status, ClosedByUserId = @UserId, ClosedAtUtc = @Now, ClosedReason = @Reason
            WHERE Id = @Id AND TenantId = @TenantId;
            """, new { Id = overrideId, TenantId = tenantId, Status = newStatus, actor.UserId, Now = utcNow.UtcDateTime, Reason = Truncate(reason, 500) },
            transaction: tx, cancellationToken: ct));

        var closed = new SubscriptionEventDraft($"Override{newStatus}", SubscriptionEventDraft.CategoryOverride,
            $"Override {newStatus.ToLowerInvariant()}: {OverrideText(o)}", reason, Data: new { overrideId });
        await MutateInTransactionAsync(connection, tx, tenantId, null, actor, utcNow, (_, _, _) => null, ct, [closed]);
        tx.Commit();
    }

    public async Task SetOverrideExpiryAsync(
        int tenantId, int overrideId, DateOnly? expiresOn, string reason, SubscriptionActor actor, CancellationToken ct = default)
    {
        var utcNow = DateTimeOffset.UtcNow;
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        _ = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
            ?? throw new NotFoundException("Subscription", tenantId);
        var o = await LockOverrideAsync(connection, tx, tenantId, overrideId, ct);

        if (o.Status is not (OverrideRecord.StatusActive or OverrideRecord.StatusPending))
            throw new SubscriptionRuleException($"An override that is {o.Status} cannot be changed.");

        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE SubscriptionOverrides SET ExpiresOn = @ExpiresOn WHERE Id = @Id AND TenantId = @TenantId",
            new { Id = overrideId, TenantId = tenantId, ExpiresOn = Db(expiresOn) }, transaction: tx, cancellationToken: ct));

        var changed = new SubscriptionEventDraft("OverrideExpiryChanged", SubscriptionEventDraft.CategoryOverride,
            $"Override expiry changed: {SubscriptionLabels.Override(o.Kind, o.Key)} → {(expiresOn is { } e ? e.ToString("d MMM yyyy") : "no end date")}",
            reason, Data: new { overrideId, before = o.ExpiresOn, after = expiresOn });
        await MutateInTransactionAsync(connection, tx, tenantId, null, actor, utcNow, (_, _, _) => null, ct, [changed]);
        tx.Commit();
    }

    public async Task<IReadOnlyList<int>> ExpireOverridesAsync(DateTimeOffset utcNow, CancellationToken ct = default)
    {
        List<OverrideRow> due;
        using (var connection = Open())
        {
            // Platform scope (engine): overrides of any tenant whose end date may have passed.
            due = (await connection.QueryAsync<OverrideRow>(new CommandDefinition("""
                SELECT o.Id, o.TenantId, o.Kind, o.[Key], o.Value, o.StartsOn, o.ExpiresOn, o.Status, o.Reason,
                       o.RequestedByUserId, o.RequestedByName, o.RequestedAtUtc, o.ApprovedByUserId, o.ApprovedByName, o.ApprovedAtUtc,
                       s.TimeZoneId
                FROM SubscriptionOverrides o
                INNER JOIN TenantSubscriptions s ON s.TenantId = o.TenantId
                WHERE o.Status = N'Active' AND o.ExpiresOn IS NOT NULL AND o.ExpiresOn <= @Latest
                """, new { Latest = utcNow.UtcDateTime.Date.AddDays(1) }, cancellationToken: ct))).ToList();
        }

        var touched = new List<int>();
        foreach (var row in due)
        {
            var today = SubscriptionClock.Today(utcNow, row.TimeZoneId);
            if (Date(row.ExpiresOn!.Value) >= today) continue; // the last day is still in force

            await CloseOverrideAsync(row.TenantId, row.Id, OverrideRecord.StatusExpired, "Override reached its end date",
                SubscriptionActor.System, ct);
            touched.Add(row.TenantId);
        }

        return touched.Distinct().ToList();
    }

    public async Task<IReadOnlyList<PendingOverrideRecord>> GetPendingOverridesAsync(CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: the approval queue lists pending overrides of every tenant.
        var rows = await connection.QueryAsync<(int Id, int TenantId, string TenantName, string Kind, string Key, DateTime? ExpiresOn, int? RequestedByUserId)>(
            new CommandDefinition("""
                SELECT o.Id, o.TenantId, t.Name AS TenantName, o.Kind, o.[Key], o.ExpiresOn, o.RequestedByUserId
                FROM SubscriptionOverrides o
                INNER JOIN Tenants t ON t.Id = o.TenantId
                WHERE o.Status = N'Pending'
                ORDER BY o.RequestedAtUtc
                """, cancellationToken: ct));
        return rows.Select(r => new PendingOverrideRecord(r.Id, r.TenantId, r.TenantName, r.Kind, r.Key, Date(r.ExpiresOn), r.RequestedByUserId)).ToList();
    }

    // ── Device licences ─────────────────────────────────────────────────────────────────────

    private sealed class LicenceRow
    {
        public int Id { get; set; }
        public int GpsDeviceId { get; set; }
        public string? UniqueId { get; set; }
        public string? Model { get; set; }
        public string? VehiclePlate { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? Reason { get; set; }
        public string? Note { get; set; }
        public DateTime ActivatedOn { get; set; }
        public DateTime? ResumeOn { get; set; }
        public bool StopBilling { get; set; }
        public DateTime StatusChangedAtUtc { get; set; }
        public DateTime? LastSeenAt { get; set; }
        public int? TraccarDeviceId { get; set; }
        public bool? TraccarDisabled { get; set; }
        public bool DeviceDisabled { get; set; }
    }

    /// <summary>868•••••••41207: enough to recognise a tracker, not enough to clone one.</summary>
    public static string MaskImei(string? imei)
    {
        var value = imei?.Trim() ?? string.Empty;
        if (value.Length >= 10) return $"{value[..3]}•••••••{value[^5..]}";
        if (value.Length > 2) return new string('•', value.Length - 2) + value[^2..];
        return new string('•', value.Length);
    }

    public async Task<IReadOnlyList<DeviceLicenceDto>> GetDeviceLicencesAsync(
        int tenantId, DateOnly? subscriptionValidTo, CancellationToken ct = default)
    {
        using var connection = Open();
        var rows = await connection.QueryAsync<LicenceRow>(new CommandDefinition("""
            SELECT l.Id, l.GpsDeviceId, g.UniqueId, g.Model, v.RegistrationNumber AS VehiclePlate,
                   l.Status, l.Reason, l.Note, l.ActivatedOn, l.ResumeOn, l.StopBilling, l.StatusChangedAtUtc,
                   g.LastSeenAt, g.TraccarDeviceId, l.TraccarDisabled,
                   CAST(COALESCE(g.Disabled, 0) AS BIT) AS DeviceDisabled
            FROM DeviceLicences l
            INNER JOIN GpsDevices g ON g.Id = l.GpsDeviceId
            LEFT JOIN Vehicles v ON v.Id = g.VehicleId AND v.TenantId = l.TenantId
            WHERE l.TenantId = @TenantId
            ORDER BY CASE l.Status WHEN N'Active' THEN 0 WHEN N'Suspended' THEN 1 ELSE 2 END, l.Id
            """, new { TenantId = tenantId }, cancellationToken: ct));

        return rows.Select(r =>
        {
            var traccar = r.Status == "Deactivated" ? "Removed"
                : r.TraccarDeviceId is null ? "NotLinked"
                : r.TraccarDisabled == true || r.DeviceDisabled ? "Disabled"
                : "Enabled";
            var (validTo, validToDate) = r.Status switch
            {
                "Active" => ("FollowsSubscription", subscriptionValidTo),
                "Deactivated" => ("Released", (DateOnly?)Date(r.StatusChangedAtUtc)),
                _ => ("None", (DateOnly?)null)
            };
            return new DeviceLicenceDto(
                r.Id, r.GpsDeviceId, MaskImei(r.UniqueId), r.Model, r.VehiclePlate, r.Status, r.Reason, r.Note,
                Date(r.ActivatedOn), Date(r.ResumeOn), r.StopBilling, validTo, validToDate,
                r.LastSeenAt is { } seen ? DateTime.SpecifyKind(seen, DateTimeKind.Utc) : null, traccar);
        }).ToList();
    }

    public async Task<int?> ChangeDeviceLicenceAsync(
        int tenantId, int licenceId, DeviceLicenceChange change, SubscriptionActor actor, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using var connection = Open();
        using var tx = connection.BeginTransaction();
        var state = await LoadStateAsync(connection, tx, tenantId, forUpdate: true, utcNow, ct)
                    ?? throw new NotFoundException("Subscription", tenantId);

        var licence = await connection.QuerySingleOrDefaultAsync<LicenceRow>(new CommandDefinition("""
            SELECT l.Id, l.GpsDeviceId, g.UniqueId, g.Model, v.RegistrationNumber AS VehiclePlate, l.Status,
                   l.ActivatedOn, l.StopBilling, l.StatusChangedAtUtc
            FROM DeviceLicences l WITH (UPDLOCK, ROWLOCK)
            INNER JOIN GpsDevices g ON g.Id = l.GpsDeviceId
            LEFT JOIN Vehicles v ON v.Id = g.VehicleId AND v.TenantId = l.TenantId
            WHERE l.Id = @Id AND l.TenantId = @TenantId
            """, new { Id = licenceId, TenantId = tenantId }, transaction: tx, cancellationToken: ct))
            ?? throw new NotFoundException("Device licence", licenceId);

        var target = change.Action switch
        {
            "Activate" => "Active",
            "Suspend" => "Suspended",
            "Deactivate" => "Deactivated",
            _ => throw new SubscriptionRuleException($"Unknown licence action '{change.Action}'.")
        };
        var allowed = (licence.Status, target) switch
        {
            ("Suspended", "Active") or ("Deactivated", "Active") => true,
            ("Active", "Suspended") => true,
            ("Active", "Deactivated") or ("Suspended", "Deactivated") => true,
            _ => false
        };
        if (!allowed)
            throw new SubscriptionRuleException($"A licence that is {licence.Status} cannot become {target}.");

        if (target == "Active")
        {
            var active = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM DeviceLicences WHERE TenantId = @TenantId AND Status = N'Active'",
                new { TenantId = tenantId }, transaction: tx, cancellationToken: ct));
            if (active + 1 > state.LicensedUnits)
                throw new SubscriptionRuleException(
                    $"All {state.LicensedUnits} licensed units are in use. Raise the units on the subscription first.");
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE DeviceLicences
            SET Status = @Status,
                Reason = @Reason,
                Note = @Note,
                StopBilling = @StopBilling,
                ResumeOn = CASE WHEN @Status = N'Suspended' THEN @ResumeOn ELSE NULL END,
                StatusChangedAtUtc = @Now,
                UpdatedByUserId = @UserId
            WHERE Id = @Id AND TenantId = @TenantId;
            """, new
        {
            Id = licenceId,
            TenantId = tenantId,
            Status = target,
            Reason = Truncate(change.Reason, 300),
            Note = Truncate(change.Note, 500),
            change.StopBilling,
            ResumeOn = Db(change.ResumeOn),
            Now = utcNow.UtcDateTime,
            actor.UserId
        }, transaction: tx, cancellationToken: ct));

        var device = string.IsNullOrWhiteSpace(licence.VehiclePlate) ? MaskImei(licence.UniqueId) : licence.VehiclePlate;
        var verb = target switch { "Active" => "activated", "Suspended" => "suspended", _ => "deactivated" };
        var licenceEvent = new SubscriptionEventDraft($"DeviceLicence{target}", SubscriptionEventDraft.CategoryDevice,
            $"Device licence {verb}: {device}", change.Reason,
            Data: new { licenceId, licence.GpsDeviceId, before = licence.Status, after = target, change.ResumeOn, change.StopBilling });

        await InsertEventAsync(connection, tx, tenantId, state.Id, licenceEvent, actor, utcNow, ct);
        await EnqueueAsync(connection, tx, tenantId, SubscriptionOutboxTypes.DeviceLicenceChanged,
            new { tenantId, licenceId, gpsDeviceId = licence.GpsDeviceId, status = target }, ct);
        await EnqueueAsync(connection, tx, tenantId, SubscriptionOutboxTypes.EntitlementsChanged,
            new { tenantId, status = state.Status.ToString(), previousStatus = state.Status.ToString(), syncModules = false }, ct);
        tx.Commit();
        return licence.GpsDeviceId;
    }

    public async Task<IReadOnlyList<int>> MaintainDeviceLicencesAsync(DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope (engine): one pass over every tenant's devices.
        var created = (await connection.QueryAsync<int>(new CommandDefinition("""
            INSERT INTO DeviceLicences (TenantId, GpsDeviceId, Status, ActivatedOn)
            OUTPUT inserted.TenantId
            SELECT g.TenantId, g.Id, N'Active', CAST(@Now AS DATE)
            FROM GpsDevices g
            INNER JOIN Tenants t ON t.Id = g.TenantId
            WHERE g.IsDeleted = 0
              AND NOT EXISTS (SELECT 1 FROM DeviceLicences l WHERE l.GpsDeviceId = g.Id);
            """, new { Now = utcNow.UtcDateTime }, cancellationToken: ct))).ToList();

        // Platform scope (engine): a removed device gives its licence back, whichever tenant owns it.
        var released = (await connection.QueryAsync<int>(new CommandDefinition("""
            UPDATE l
            SET Status = N'Deactivated', Reason = N'Device removed', ResumeOn = NULL, StatusChangedAtUtc = @Now
            OUTPUT inserted.TenantId
            FROM DeviceLicences l
            INNER JOIN GpsDevices g ON g.Id = l.GpsDeviceId
            WHERE g.IsDeleted = 1 AND l.Status <> N'Deactivated';
            """, new { Now = utcNow.UtcDateTime }, cancellationToken: ct))).ToList();

        // Platform scope (engine): licences due to resume today; each is then changed inside its own tenant.
        var due = (await connection.QueryAsync<(int Id, int TenantId)>(new CommandDefinition("""
            SELECT l.Id, l.TenantId
            FROM DeviceLicences l
            WHERE l.Status = N'Suspended' AND l.ResumeOn IS NOT NULL AND l.ResumeOn <= CAST(@Now AS DATE)
            """, new { Now = utcNow.UtcDateTime }, cancellationToken: ct))).ToList();

        var touched = created.Concat(released).ToList();
        foreach (var (id, tenantId) in due)
        {
            try
            {
                await ChangeDeviceLicenceAsync(tenantId, id,
                    new DeviceLicenceChange("Activate", "Resumed on the planned date", null, true, null),
                    SubscriptionActor.System, utcNow, ct);
                touched.Add(tenantId);
            }
            catch (SubscriptionRuleException)
            {
                // No free unit: the licence stays suspended and shows up as over the limit.
            }
        }

        return touched.Distinct().ToList();
    }

    public async Task<IReadOnlyList<(int LicenceId, int GpsDeviceId, int? TraccarDeviceId, string Status, bool? TraccarDisabled)>> GetDeviceLicenceLinksAsync(
        int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        return (await connection.QueryAsync<(int LicenceId, int GpsDeviceId, int? TraccarDeviceId, string Status, bool? TraccarDisabled)>(
            new CommandDefinition("""
                SELECT l.Id AS LicenceId, l.GpsDeviceId, g.TraccarDeviceId, l.Status, l.TraccarDisabled
                FROM DeviceLicences l
                INNER JOIN GpsDevices g ON g.Id = l.GpsDeviceId
                WHERE l.TenantId = @TenantId
                """, new { TenantId = tenantId }, cancellationToken: ct))).ToList();
    }

    public async Task SetTraccarDisabledAsync(int tenantId, int licenceId, bool disabled, CancellationToken ct = default)
    {
        using var connection = Open();
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE DeviceLicences SET TraccarDisabled = @Disabled WHERE Id = @Id AND TenantId = @TenantId",
            new { Id = licenceId, TenantId = tenantId, Disabled = disabled }, cancellationToken: ct));
    }

    // ── Activity, notices, change requests ──────────────────────────────────────────────────

    private sealed class ActivityRow
    {
        public long Id { get; set; }
        public DateTime OccurredAtUtc { get; set; }
        public string Category { get; set; } = string.Empty;
        public string EventType { get; set; } = string.Empty;
        public string ActorType { get; set; } = string.Empty;
        public string? ActorName { get; set; }
        public string Summary { get; set; } = string.Empty;
        public string? Reason { get; set; }
        public string? FromStatus { get; set; }
        public string? ToStatus { get; set; }
    }

    public async Task<IReadOnlyList<ActivityEntryDto>> GetActivityAsync(int tenantId, string? category, int take, CancellationToken ct = default)
    {
        using var connection = Open();
        var rows = await connection.QueryAsync<ActivityRow>(new CommandDefinition("""
            SELECT TOP (@Take) Id, OccurredAtUtc, Category, EventType, ActorType, ActorName, Summary, Reason, FromStatus, ToStatus
            FROM SubscriptionEvents
            WHERE TenantId = @TenantId AND (@Category IS NULL OR Category = @Category)
            ORDER BY OccurredAtUtc DESC, Id DESC
            """, new { TenantId = tenantId, Category = category, Take = Math.Clamp(take, 1, 500) }, cancellationToken: ct));

        return rows.Select(r => new ActivityEntryDto(
            r.Id, DateTime.SpecifyKind(r.OccurredAtUtc, DateTimeKind.Utc), r.Category, r.EventType, r.ActorType, r.ActorName,
            r.Summary, r.Reason,
            SubscriptionStatusText.TryParse(r.FromStatus, out var from) ? from : null,
            SubscriptionStatusText.TryParse(r.ToStatus, out var to) ? to : null)).ToList();
    }

    public async Task<bool> TryRecordNoticeAsync(int tenantId, string dedupeKey, string eventType, string summary, CancellationToken ct = default)
    {
        using var connection = Open();
        var subscriptionId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT Id FROM TenantSubscriptions WHERE TenantId = @TenantId", new { TenantId = tenantId }, cancellationToken: ct));
        return await InsertEventAsync(connection, null, tenantId, subscriptionId,
            new SubscriptionEventDraft(eventType, SubscriptionEventDraft.CategoryNotice, summary, DedupeKey: dedupeKey),
            SubscriptionActor.System, DateTimeOffset.UtcNow, ct);
    }

    public async Task AppendEventAsync(int tenantId, SubscriptionEventDraft draft, SubscriptionActor actor, CancellationToken ct = default)
    {
        using var connection = Open();
        var subscriptionId = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT Id FROM TenantSubscriptions WHERE TenantId = @TenantId", new { TenantId = tenantId }, cancellationToken: ct));
        await InsertEventAsync(connection, null, tenantId, subscriptionId, draft, actor, DateTimeOffset.UtcNow, ct);
    }

    public async Task<(int Count, DateTime? LastAtUtc)> GetReminderStatsAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.QuerySingleAsync<(int Count, DateTime? LastAtUtc)>(new CommandDefinition("""
            SELECT COUNT(*) AS [Count], MAX(OccurredAtUtc) AS LastAtUtc
            FROM SubscriptionEvents
            WHERE TenantId = @TenantId AND Category = N'Notice'
            """, new { TenantId = tenantId }, cancellationToken: ct));
    }

    public async Task<int> CreateChangeRequestAsync(
        int tenantId, string kind, string? planCode, int? units, string? billingCycle, string? note,
        SubscriptionActor actor, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO SubscriptionChangeRequests (
                TenantId, Kind, RequestedPlanCode, RequestedUnits, RequestedBillingCycle, Note, Status,
                RequestedByUserId, RequestedByName)
            VALUES (@TenantId, @Kind, @PlanCode, @Units, @BillingCycle, @Note, N'Open', @UserId, @UserName);
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """, new
        {
            TenantId = tenantId,
            Kind = kind,
            PlanCode = planCode,
            Units = units,
            BillingCycle = billingCycle,
            Note = Truncate(note, 500),
            actor.UserId,
            UserName = Truncate(actor.Name, 200)
        }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<ChangeRequestRecord>> GetOpenChangeRequestsAsync(int? tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        // With a tenant id: that tenant's own requests. Without: the platform queue.
        var rows = await connection.QueryAsync<(int Id, int TenantId, string TenantName, string Kind, string? RequestedPlanCode,
            int? RequestedUnits, string? RequestedBillingCycle, string? Note, string? RequestedByName, DateTime RequestedAtUtc)>(
            new CommandDefinition("""
                SELECT r.Id, r.TenantId, t.Name AS TenantName, r.Kind, r.RequestedPlanCode, r.RequestedUnits,
                       r.RequestedBillingCycle, r.Note, r.RequestedByName, r.RequestedAtUtc
                FROM SubscriptionChangeRequests r
                INNER JOIN Tenants t ON t.Id = r.TenantId
                WHERE r.Status = N'Open' AND (@TenantId IS NULL OR r.TenantId = @TenantId)
                ORDER BY r.RequestedAtUtc
                """, new { TenantId = tenantId }, cancellationToken: ct));
        return rows.Select(r => new ChangeRequestRecord(
            r.Id, r.TenantId, r.TenantName, r.Kind, r.RequestedPlanCode, r.RequestedUnits, r.RequestedBillingCycle,
            r.Note, r.RequestedByName, r.RequestedAtUtc)).ToList();
    }

    public async Task<int> CloseChangeRequestAsync(int requestId, string status, string? note, SubscriptionActor actor, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: staff close a request by its id; the tenant it belongs to is returned for the audit event.
        var tenantId = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition("""
            UPDATE SubscriptionChangeRequests
            SET Status = @Status, HandledByUserId = @UserId, HandledAtUtc = SYSUTCDATETIME(), HandledNote = @Note
            OUTPUT inserted.TenantId
            WHERE Id = @Id AND Status = N'Open';
            """, new { Id = requestId, Status = status, actor.UserId, Note = Truncate(note, 500) }, cancellationToken: ct));
        return tenantId ?? throw new NotFoundException("Change request", requestId);
    }

    public async Task<IReadOnlyList<int>> GetBillingUserIdsAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        return (await connection.QueryAsync<int>(new CommandDefinition("""
            SELECT DISTINCT u.Id
            FROM Users u
            INNER JOIN UserRoles ur ON ur.UserId = u.Id
            INNER JOIN Roles r ON r.Id = ur.RoleId AND r.TenantId = u.TenantId AND r.IsActive = 1
            INNER JOIN RolePermissions rp ON rp.RoleId = r.Id
            INNER JOIN Permissions p ON p.Id = rp.PermissionId
            WHERE u.TenantId = @TenantId AND u.IsDeleted = 0 AND u.IsActive = 1
              AND p.PermissionCode = @Permission
            """, new { TenantId = tenantId, Permission = SubscriptionPermissions.TenantBillingView }, cancellationToken: ct))).ToList();
    }

    public async Task<(DateTime? CreatedAtUtc, string? TerminationRequestedByName)> GetTenantProfileAsync(int tenantId, CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.QuerySingleOrDefaultAsync<(DateTime? CreatedAtUtc, string? TerminationRequestedByName)>(new CommandDefinition("""
            SELECT t.CreatedAt AS CreatedAtUtc, u.FullName AS TerminationRequestedByName
            FROM Tenants t
            LEFT JOIN TenantSubscriptions s ON s.TenantId = t.Id
            LEFT JOIN Users u ON u.Id = s.TerminationRequestedByUserId
            WHERE t.Id = @TenantId
            """, new { TenantId = tenantId }, cancellationToken: ct));
    }

    private sealed class MigrationReviewRow
    {
        public int TenantId { get; set; }
        public string? TenantName { get; set; }
        public string? OldStatus { get; set; }
        public bool? OldTenantIsActive { get; set; }
        public decimal? OldMonthlyAmount { get; set; }
        public string? OldCurrencyCode { get; set; }
        public string NewStatus { get; set; } = string.Empty;
        public string? PlanCode { get; set; }
        public int? PlanVersion { get; set; }
        public string? BillingCycle { get; set; }
        public decimal? UnitPrice { get; set; }
        public int? LicensedUnits { get; set; }
        public decimal? RecurringAmount { get; set; }
        public string? CurrencyCode { get; set; }
        public DateTime? OldestUnpaidDueOn { get; set; }
        public DateTime? SuspendsOn { get; set; }
        public string? Reason { get; set; }
        public DateTime MigratedAtUtc { get; set; }
    }

    public async Task<IReadOnlyList<MigrationReviewRowDto>> GetMigrationReviewAsync(CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: the migration's own record, one row per company.
        var rows = await connection.QueryAsync<MigrationReviewRow>(new CommandDefinition("""
            SELECT TenantId, TenantName, OldStatus, OldTenantIsActive, OldMonthlyAmount, OldCurrencyCode, NewStatus,
                   PlanCode, PlanVersion, BillingCycle, UnitPrice, LicensedUnits, RecurringAmount, CurrencyCode,
                   OldestUnpaidDueOn, SuspendsOn, Reason, MigratedAtUtc
            FROM SubscriptionMigrationReview
            ORDER BY CASE WHEN COALESCE(OldStatus, N'Active') = NewStatus THEN 1 ELSE 0 END, SuspendsOn, TenantName
            """, cancellationToken: ct));
        return rows.Select(r => new MigrationReviewRowDto(
            r.TenantId, r.TenantName, r.OldStatus, r.OldTenantIsActive, r.OldMonthlyAmount, r.OldCurrencyCode,
            SubscriptionStatusText.ParseOr(r.NewStatus, SubscriptionStatus.Active), r.PlanCode, r.PlanVersion, r.BillingCycle,
            r.UnitPrice, r.LicensedUnits, r.RecurringAmount, r.CurrencyCode, Date(r.OldestUnpaidDueOn), Date(r.SuspendsOn),
            r.Reason, DateTime.SpecifyKind(r.MigratedAtUtc, DateTimeKind.Utc))).ToList();
    }

    // ── Outbox ──────────────────────────────────────────────────────────────────────────────

    public async Task<long> GetOutboxHeadAsync(CancellationToken ct = default)
    {
        using var connection = Open();
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COALESCE(MAX(Id), 0) FROM SubscriptionOutbox", cancellationToken: ct));
    }

    public async Task<IReadOnlyList<OutboxMessage>> GetOutboxSinceAsync(long afterId, int take, CancellationToken ct = default)
    {
        using var connection = Open();
        return (await connection.QueryAsync<OutboxMessage>(new CommandDefinition("""
            SELECT TOP (@Take) Id, Type, TenantId, Payload, Attempts
            FROM SubscriptionOutbox
            WHERE Id > @AfterId
            ORDER BY Id
            """, new { AfterId = afterId, Take = take }, cancellationToken: ct))).ToList();
    }

    public async Task<IReadOnlyList<OutboxMessage>> ClaimOutboxAsync(int take, CancellationToken ct = default)
    {
        using var connection = Open();
        return (await connection.QueryAsync<OutboxMessage>(new CommandDefinition("""
            ;WITH next AS (
                SELECT TOP (@Take) Id, Type, TenantId, Payload, Attempts, ProcessedAtUtc
                FROM SubscriptionOutbox WITH (ROWLOCK, READPAST, UPDLOCK)
                WHERE ProcessedAtUtc IS NULL AND Attempts < 5
                ORDER BY Id
            )
            UPDATE next
            SET ProcessedAtUtc = SYSUTCDATETIME(), Attempts = Attempts + 1
            OUTPUT inserted.Id, inserted.Type, inserted.TenantId, inserted.Payload, inserted.Attempts;
            """, new { Take = take }, cancellationToken: ct))).ToList();
    }

    public async Task ReleaseOutboxAsync(long id, string error, CancellationToken ct = default)
    {
        using var connection = Open();
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE SubscriptionOutbox
            SET LastError = @Error,
                ProcessedAtUtc = CASE WHEN Attempts < 5 THEN NULL ELSE ProcessedAtUtc END
            WHERE Id = @Id;
            """, new { Id = id, Error = Truncate(error, 1000) }, cancellationToken: ct));
    }

    // ── Engine ──────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<int>> GetLiveTenantIdsAsync(CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope (engine): every subscription that can still change.
        return (await connection.QueryAsync<int>(new CommandDefinition(
            "SELECT TenantId FROM TenantSubscriptions WHERE Status <> N'Terminated' ORDER BY TenantId",
            cancellationToken: ct))).ToList();
    }

    public async Task<LifecycleRunStats?> RunExclusiveAsync(
        Func<CancellationToken, Task<LifecycleRunStats>> body, DateTimeOffset utcNow, CancellationToken ct = default)
    {
        using var connection = Open();

        // One node of the farm only. The lock belongs to this session and goes when it closes.
        var got = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            DECLARE @rc INT;
            EXEC @rc = sp_getapplock @Resource = N'subscription-lifecycle', @LockMode = N'Exclusive',
                                     @LockOwner = N'Session', @LockTimeout = 0;
            SELECT @rc;
            """, cancellationToken: ct));
        if (got < 0) return null;

        var runId = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO SubscriptionLifecycleRuns (StartedAtUtc) VALUES (@Now);
            SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
            """, new { Now = utcNow.UtcDateTime }, cancellationToken: ct));

        try
        {
            var stats = await body(ct);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE SubscriptionLifecycleRuns
                SET FinishedAtUtc = SYSUTCDATETIME(), Evaluated = @Evaluated, Changed = @Changed,
                    InvoicesIssued = @InvoicesIssued, NoticesSent = @NoticesSent
                WHERE Id = @Id;
                """, new { Id = runId, stats.Evaluated, stats.Changed, stats.InvoicesIssued, stats.NoticesSent },
                cancellationToken: CancellationToken.None));
            return stats;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE SubscriptionLifecycleRuns SET FinishedAtUtc = SYSUTCDATETIME(), Error = @Error WHERE Id = @Id",
                new { Id = runId, Error = Truncate(ex.Message, 1000) }, cancellationToken: CancellationToken.None));
            throw;
        }
        finally
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "EXEC sp_releaseapplock @Resource = N'subscription-lifecycle', @LockOwner = N'Session';",
                cancellationToken: CancellationToken.None));
        }
    }

    private sealed class CollectedRow
    {
        public string CurrencyCode { get; set; } = string.Empty;
        public decimal ThisMonth { get; set; }
        public decimal AllTime { get; set; }
    }

    public async Task<IReadOnlyList<CollectedTotal>> GetCollectedAsync(
        DateOnly monthStart, DateTime monthStartUtc, CancellationToken ct = default)
    {
        using var connection = Open();
        // Platform scope: SheikhGo's own revenue across every company (Subscriptions.View, audited by the caller).
        var rows = await connection.QueryAsync<CollectedRow>(new CommandDefinition("""
            SELECT UPPER(LTRIM(RTRIM(h.CurrencyCode))) AS CurrencyCode,
                   SUM(CASE WHEN (h.ReceivedOn IS NOT NULL AND h.ReceivedOn >= @MonthStart)
                              OR (h.ReceivedOn IS NULL AND h.PaidAt >= @MonthStartUtc)
                            THEN h.Amount ELSE 0 END) AS ThisMonth,
                   SUM(h.Amount) AS AllTime
            FROM TenantBillingHistory h
            WHERE h.Kind = N'Payment' AND h.Status = N'Completed'
            GROUP BY UPPER(LTRIM(RTRIM(h.CurrencyCode)))
            """, new { MonthStart = monthStart.ToDateTime(TimeOnly.MinValue), MonthStartUtc = monthStartUtc },
            cancellationToken: ct));
        return rows
            .Where(r => r.AllTime != 0)
            .Select(r => new CollectedTotal(r.CurrencyCode, r.ThisMonth, r.AllTime))
            .OrderByDescending(r => r.AllTime)
            .ToList();
    }

    public async Task<LifecycleRunInfo?> GetLastLifecycleRunAsync(CancellationToken ct = default)
    {
        using var connection = Open();
        var row = await connection.QueryFirstOrDefaultAsync<(DateTime StartedAtUtc, DateTime? FinishedAtUtc, int Evaluated, int Changed, string? Error)>(
            new CommandDefinition("""
                SELECT TOP 1 StartedAtUtc, FinishedAtUtc, Evaluated, Changed, Error
                FROM SubscriptionLifecycleRuns
                WHERE FinishedAtUtc IS NOT NULL AND Error IS NULL
                ORDER BY Id DESC
                """, cancellationToken: ct));
        return row.StartedAtUtc == default
            ? null
            : new LifecycleRunInfo(DateTime.SpecifyKind(row.StartedAtUtc, DateTimeKind.Utc), row.FinishedAtUtc, row.Evaluated, row.Changed, row.Error);
    }

    // ── Limits ──────────────────────────────────────────────────────────────────────────────

    public Task EnsureCapacityAsync(
        IDbConnection connection, IDbTransaction transaction, int tenantId, string limitKey, int adding = 1, CancellationToken ct = default)
        => SubscriptionLimitGuard.EnsureCapacityAsync(connection, transaction, tenantId, limitKey, adding, ct);

    public async Task SyncLegacyLimitsAsync(
        int tenantId, int? users, int? drivers, int? branches, int? storageGb, int? aiCredits, CancellationToken ct = default)
    {
        using var connection = Open();
        // The older readers of the subscription row see the same effective limits as the entitlement.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE TenantSubscriptions
            SET MaxUsers = @Users, MaxDrivers = @Drivers, MaxBranches = @Branches,
                StorageQuotaGb = @StorageGb, AICredits = @AiCredits
            WHERE TenantId = @TenantId AND PlanVersionId IS NOT NULL
              AND (ISNULL(MaxUsers, -1) <> ISNULL(@Users, -1) OR ISNULL(MaxDrivers, -1) <> ISNULL(@Drivers, -1)
                   OR ISNULL(MaxBranches, -1) <> ISNULL(@Branches, -1) OR ISNULL(StorageQuotaGb, -1) <> ISNULL(@StorageGb, -1)
                   OR ISNULL(AICredits, -1) <> ISNULL(@AiCredits, -1));
            """, new { TenantId = tenantId, Users = users, Drivers = drivers, Branches = branches, StorageGb = storageGb, AiCredits = aiCredits },
            cancellationToken: ct));
    }
}
