using Dapper;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SheikhTravelSystem.Application.Common.Interfaces;
using SheikhTravelSystem.Application.Features.Notifications;
using SheikhTravelSystem.Domain.Enums;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Infrastructure.Services;
using SheikhTravelSystem.Tests.TravelNexus.LiveSql;

namespace SheikhTravelSystem.Tests.Notifications;

/// <summary>
/// The alert-SMS path on a real SQL Server: the three migrations, the engine's decision and SMS text,
/// the company switch, the limits and the send log, and the "Owner Phone" SMS that has no user account.
/// Runs on the throwaway database of <see cref="TravelNexusLiveDbFixture"/> (created, migrated and dropped
/// by the fixture). Without SHEIKHGO_TRAVELNEXUS_SQL_CONNECTION these are reported as SKIPPED.
/// Every test makes its own companies, so nothing here depends on another test's rows.
/// </summary>
[Collection(TravelNexusLiveSqlCollection.Name)]
public class AlertSmsLiveSqlTests(TravelNexusLiveDbFixture fixture)
{
    private sealed class RuleRow
    {
        public string EventType { get; set; } = string.Empty;
        public int MinPriority { get; set; }
        public string? ChannelsJson { get; set; }
    }

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];

    /// <summary>A company whose administrator has a real-looking mobile number, with the SMS switch on or off.</summary>
    private async Task<TenantSeed> NewCompanyAsync(string name, bool smsOn)
    {
        var company = await fixture.CreateTenantAsync(Unique(name), enableTravel: false);
        await using var db = fixture.OpenDb();
        await db.ExecuteAsync(
            "UPDATE Users SET Phone = @Phone WHERE Id = @Id AND TenantId = @TenantId",
            new { Phone = $"0300{1000000 + company.TenantId:D7}", Id = company.UserId, company.TenantId });
        if (smsOn)
        {
            await db.ExecuteAsync("""
                INSERT INTO PlatformSettings (TenantId, Category, [Key], Value, DataType)
                VALUES (@TenantId, N'Notifications', N'SmsEnabled', N'true', N'boolean');
                """, new { company.TenantId });
        }

        return company;
    }

    private async Task<(int Id, string Plate)> NewVehicleAsync(int tenantId)
    {
        var plate = Unique("SMS").ToUpperInvariant();
        await using var db = fixture.OpenDb();
        var id = await db.ExecuteScalarAsync<int>("""
            INSERT INTO Vehicles (TenantId, Name, RegistrationNumber)
            OUTPUT INSERTED.Id VALUES (@TenantId, N'SMS test truck', @Plate);
            """, new { TenantId = tenantId, Plate = plate });
        return (id, plate);
    }

    /// <summary>What the engine asked the notification service to create for one company.</summary>
    private IReadOnlyList<NotificationCreateOptions> Created(int tenantId) =>
        fixture.Notifications.Invocations
            .Where(i => i.Method.Name == nameof(INotificationService.CreateAndDispatchAsync))
            .Select(i => (NotificationCreateOptions)i.Arguments[0])
            .Where(o => o.TenantId == tenantId)
            .ToList();

    private async Task DispatchZoneExitAsync(TenantSeed company, int vehicleId)
    {
        using var session = fixture.Open(company);
        await session.Get<INotificationDecisionEngine>().DispatchIfAllowedAsync(new NotificationDecisionRequest(
            EventType: "geofence_exit",
            Title: "Geofence exit",
            Message: "A vehicle left the zone Depot.",
            Type: NotificationType.TripDelayed,
            ReferenceId: vehicleId,
            TenantId: company.TenantId,
            RequestedChannels: [NotificationChannels.InApp, NotificationChannels.Sms],
            SuggestedPriority: 3,
            CooldownScope: "g1",
            VehicleId: vehicleId,
            SmsEvent: "EXITED \"Depot\"",
            EventTimeUtc: DateTime.UtcNow));
    }

    [TravelLiveSqlFact]
    public async Task Sms_migrations_ran_on_an_empty_database_and_can_run_again_without_changing_anything()
    {
        await using var db = fixture.OpenDb();

        (await db.ExecuteScalarAsync<int?>("SELECT OBJECT_ID('dbo.SmsSendLog', 'U')")).Should().NotBeNull();
        (await db.ExecuteScalarAsync<int?>("SELECT COL_LENGTH('dbo.Notifications', 'RecipientPhone')")).Should().NotBeNull();
        (await db.ExecuteScalarAsync<int?>("SELECT OBJECT_ID('dbo.TenantNotificationEventPreferences', 'U')")).Should().NotBeNull();
        // The older per-user table with the similar name must still be the per-user one.
        (await db.ExecuteScalarAsync<int?>("SELECT COL_LENGTH('dbo.NotificationPreferences', 'UserId')")).Should().NotBeNull();

        async Task<List<RuleRow>> PlatformRulesAsync() => (await db.QueryAsync<RuleRow>(
            "SELECT EventType, MinPriority, ChannelsJson FROM AiCooldownRules WHERE TenantId IS NULL AND IsActive = 1")).ToList();

        void AssertRules(List<RuleRow> rules)
        {
            foreach (var eventType in new[]
                     {
                         "geofence_enter", "geofence_exit", "geofence_dwell", "geofence_overspeed", "geofence_idle",
                         "geofence_after_hours_exit", "speed_exceeded", "vehicle_offline", "low_fuel", "low_battery",
                         "ignition_on", "ignition_off",
                     })
            {
                rules.Where(r => r.EventType == eventType).Should().ContainSingle($"one platform rule for {eventType}")
                    .Which.ChannelsJson.Should().Contain("\"Sms\"", $"{eventType} must be allowed to reach SMS");
            }

            // SMS is removed below priority 3, so these must not be lower.
            rules.Single(r => r.EventType == "geofence_enter").MinPriority.Should().Be(3);
            rules.Single(r => r.EventType == "geofence_exit").MinPriority.Should().Be(3);
            rules.Single(r => r.EventType == "geofence_after_hours_exit").MinPriority.Should().Be(4);
            rules.Single(r => r.EventType == "low_fuel").MinPriority.Should().Be(3);
            rules.Single(r => r.EventType == "low_battery").MinPriority.Should().Be(3);
        }

        AssertRules(await PlatformRulesAsync());

        // A company that set its own rule keeps it: the migration only touches untouched platform rules.
        var company = await fixture.CreateTenantAsync(Unique("sms-rule"), enableTravel: false);
        await db.ExecuteAsync("""
            INSERT INTO AiCooldownRules (TenantId, EventType, CooldownMinutes, MinPriority, ChannelsJson, IsActive)
            VALUES (@TenantId, N'speed_exceeded', 7, 2, N'["InApp","Browser","Push"]', 1);
            """, new { company.TenantId });
        var rulesBefore = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM AiCooldownRules");

        for (var run = 0; run < 2; run++)
        {
            await NotificationPreferencesMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
            await SmsSendLogMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
            await AlertSmsChannelsMigration.ApplyAsync(fixture.Factory, NullLogger.Instance);
        }

        (await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM AiCooldownRules")).Should().Be(rulesBefore);
        AssertRules(await PlatformRulesAsync());
        var own = await db.QuerySingleAsync<RuleRow>(
            "SELECT EventType, MinPriority, ChannelsJson FROM AiCooldownRules WHERE TenantId = @TenantId AND EventType = N'speed_exceeded'",
            new { company.TenantId });
        own.ChannelsJson.Should().Be("[\"InApp\",\"Browser\",\"Push\"]");
        own.MinPriority.Should().Be(2);
    }

    [TravelLiveSqlFact]
    public async Task A_zone_exit_is_written_as_one_full_sms_only_where_the_company_switched_sms_on()
    {
        var on = await NewCompanyAsync("sms-on", smsOn: true);
        var off = await NewCompanyAsync("sms-off", smsOn: false);
        var (vehicleId, plate) = await NewVehicleAsync(on.TenantId);
        var (offVehicleId, _) = await NewVehicleAsync(off.TenantId);

        await DispatchZoneExitAsync(on, vehicleId);
        await DispatchZoneExitAsync(off, offVehicleId);

        var sms = Created(on.TenantId).Where(o => o.Channel == NotificationChannels.Sms).ToList();
        sms.Should().ContainSingle("the company's one administrator gets one SMS");
        sms[0].UserId.Should().Be(on.UserId);
        sms[0].Message.Should().StartWith("SheikhGo: ").And.Contain(plate).And.Contain("EXITED \"Depot\"");
        sms[0].Message.Length.Should().BeLessOrEqualTo(160);
        sms[0].SendNow.Should().BeFalse("an SMS is queued, not sent inside the GPS ingest");
        Created(on.TenantId).Should().Contain(o => o.Channel == NotificationChannels.InApp && o.UserId == on.UserId);

        Created(off.TenantId).Should().Contain(o => o.Channel == NotificationChannels.InApp && o.UserId == off.UserId);
        Created(off.TenantId).Should().NotContain(o => o.Channel == NotificationChannels.Sms);
    }

    [TravelLiveSqlFact]
    public async Task Another_companys_vehicle_never_gets_into_the_sms_text()
    {
        var owner = await NewCompanyAsync("sms-veh", smsOn: true);
        var other = await NewCompanyAsync("sms-oth", smsOn: true);
        var (vehicleId, plate) = await NewVehicleAsync(owner.TenantId);

        using (var session = fixture.Open(other))
        {
            (await session.Get<IAlertSmsWriter>().ComposeForVehicleAsync(other.TenantId, vehicleId, "Ignition ON", DateTime.UtcNow))
                .Should().BeNull();
        }

        using (var session = fixture.Open(owner))
        {
            (await session.Get<IAlertSmsWriter>().ComposeForVehicleAsync(owner.TenantId, vehicleId, "Ignition ON", DateTime.UtcNow))
                .Should().StartWith("SheikhGo: ").And.Contain(plate);
        }

        // The other company's request names the owner's vehicle id: nothing of that vehicle may come out.
        await DispatchZoneExitAsync(other, vehicleId);

        Created(other.TenantId).Should().NotContain(o => o.Message.Contains(plate) || o.Title.Contains(plate));
        Created(owner.TenantId).Should().BeEmpty();
    }

    [TravelLiveSqlFact]
    public async Task Sms_switch_send_log_and_limits_are_counted_per_company()
    {
        var a = await NewCompanyAsync("sms-cap", smsOn: true);
        var b = await NewCompanyAsync("sms-cpb", smsOn: false);
        const string number = "+923001112233";

        using var session = fixture.Open(a);
        var policy = session.Get<ISmsDeliveryPolicy>();

        (await policy.IsCompanySmsEnabledAsync(a.TenantId)).Should().BeTrue();
        (await policy.IsCompanySmsEnabledAsync(b.TenantId)).Should().BeFalse();

        (await policy.CheckCapsAsync(a.TenantId, number, priority: 3)).Allowed.Should().BeTrue();
        for (var i = 0; i < 20; i++)
        {
            await policy.RecordAsync(new SmsSendLogEntry(
                a.TenantId, a.UserId, null, SmsSendSources.Alert, number, "Sent", null, "Console", null, 1));
        }

        (await policy.CountSentLast24HoursAsync(a.TenantId)).Should().Be(20);
        (await policy.CountSentLast24HoursAsync(b.TenantId)).Should().Be(0);

        // 20 an hour to one number is the default limit.
        var held = await policy.CheckCapsAsync(a.TenantId, number, priority: 3);
        held.Allowed.Should().BeFalse();
        held.Reason.Should().NotBeNullOrWhiteSpace();
        (await policy.CheckCapsAsync(a.TenantId, number, priority: 4)).Allowed.Should().BeTrue("a critical alert is never held back");
        (await policy.CheckCapsAsync(a.TenantId, "+923004445566", priority: 3)).Allowed.Should().BeTrue("the limit is per number");
        (await policy.CheckCapsAsync(b.TenantId, number, priority: 3)).Allowed.Should().BeTrue("the count is per company");

        await using var db = fixture.OpenDb();
        var stored = (await db.QueryAsync<(string PhoneMasked, string PhoneHash)>(
            "SELECT PhoneMasked, PhoneHash FROM SmsSendLog WHERE TenantId = @TenantId", new { a.TenantId })).ToList();
        stored.Should().HaveCount(20);
        stored.Should().OnlyContain(r => !r.PhoneMasked.Contains("3001112233") && r.PhoneHash.Length == 64,
            "the log keeps a hash and the last digits, never the number");
    }

    [TravelLiveSqlFact]
    public async Task An_owner_phone_sms_is_stored_with_its_number_and_listed_for_its_own_company_only()
    {
        var a = await NewCompanyAsync("sms-own", smsOn: true);
        var b = await NewCompanyAsync("sms-onb", smsOn: true);
        var (vehicleId, _) = await NewVehicleAsync(a.TenantId);
        const string ownerPhone = "+923005556677";

        using var session = fixture.Open(a);
        // The fixture puts a recording mock in front of INotificationService; this is the real one behind it.
        var real = session.Services.GetServices<INotificationService>().OfType<NotificationService>().Single();

        var id = await real.CreateAndDispatchAsync(new NotificationCreateOptions(
            UserId: null,
            TenantId: a.TenantId,
            Title: "Geofence exit",
            Message: "SheikhGo: TEST-1 EXITED \"Depot\" 14:32 12-Dec.",
            Type: NotificationType.TripDelayed,
            ReferenceId: vehicleId,
            Priority: 3,
            Channel: NotificationChannels.Sms,
            RecipientType: "OwnerPhone",
            SendNow: false,
            Phone: ownerPhone,
            IsInboxVisible: false));
        id.Should().BeGreaterThan(0);

        await using var db = fixture.OpenDb();
        var row = await db.QuerySingleAsync<(string? RecipientPhone, int? UserId)>(
            "SELECT RecipientPhone, UserId FROM Notifications WHERE Id = @Id AND TenantId = @TenantId",
            new { Id = id, a.TenantId });
        row.RecipientPhone.Should().Be(ownerPhone);
        row.UserId.Should().BeNull();

        (await real.WasSmsSentToPhoneAsync(a.TenantId, ownerPhone, vehicleId, null, "Geofence exit", 5)).Should().BeTrue();
        (await real.WasSmsSentToPhoneAsync(b.TenantId, ownerPhone, vehicleId, null, "Geofence exit", 5)).Should().BeFalse();

        // The queue reads the number back from the row. No gateway is set up here, so nothing is sent.
        await real.DispatchPendingAsync();
        (await db.ExecuteScalarAsync<string>(
            "SELECT DeliveryStatus FROM Notifications WHERE Id = @Id", new { Id = id })).Should().NotBe("Sent");

        var history = session.Get<INotificationHistoryRepository>();
        var mine = await history.GetDeliveriesAsync(new NotificationHistoryQuery(a.TenantId, null, null, null, null, null, 1, 50));
        mine.Items.Should().ContainSingle(r => r.Pipeline == "Erp" && r.Id == id)
            .Which.Recipient.Should().Be("Owner phone ***677");
        mine.Items.Should().OnlyContain(r => r.TenantId == a.TenantId);
        mine.Items.Should().NotContain(r => (r.Recipient ?? string.Empty).Contains("3005556677"));

        var theirs = await history.GetDeliveriesAsync(new NotificationHistoryQuery(b.TenantId, null, null, null, null, null, 1, 50));
        theirs.Items.Should().BeEmpty("the other company has no deliveries of its own and must not see this one");
    }
}
