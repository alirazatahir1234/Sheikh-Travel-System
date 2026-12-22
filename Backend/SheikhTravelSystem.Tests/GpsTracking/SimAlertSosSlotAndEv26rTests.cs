using Dapper;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;
using SheikhTravelSystem.Infrastructure.Persistence.Migrations;
using SheikhTravelSystem.Tests.Security.Sg01;

namespace SheikhTravelSystem.Tests.GpsTracking;

/// <summary>
/// SIM SMS &amp; Calls P0 (2026-12-22): EV26R trackers compiled 0 commands (no capability row), every
/// contact sat on SOS slot 1, and the compiler ignored the slot. Numbers here are made up.
/// </summary>
public class SimAlertSosSlotAndEv26rTests
{
    private static SosSlotCandidate C(int id, int slot, string phone, bool vehicle = false)
        => new(id, $"Contact {id}", phone, slot, vehicle);

    private static IReadOnlyList<SimNotificationRuleDto> DefaultRules() =>
        SimAlertEventCatalog.All.Select(d => new SimNotificationRuleDto(
            0, null, d.EventType, d.Label, d.DefaultSummary, d.DefaultPriority,
            IsEnabled: true,
            TrackerSimSmsEnabled: d.DefaultTrackerSimSms,
            ServerSmsFallbackEnabled: false,
            AutoCallMode: d.DefaultAutoCallMode,
            PushEnabled: true,
            GeofenceEvaluationMode: "ServerSide",
            CooldownSeconds: d.DefaultCooldownSeconds,
            SpeedThresholdKmh: d.DefaultSpeedThresholdKmh,
            Language: "en",
            SupportsAutoCall: d.SupportsAutoCall)).ToList();

    [Fact]
    public void AssignSosSlots_EachContactKeepsItsOwnSlot()
    {
        var a = TrackerSimCommandCompiler.AssignSosSlots(
            [C(3, 3, "03001110003"), C(1, 1, "03001110001"), C(2, 2, "03001110002")], 3);

        a.SlotPhones.Should().Equal("+923001110001", "+923001110002", "+923001110003");
        a.Moved.Should().BeEmpty();
        a.Dropped.Should().BeEmpty();
    }

    [Fact]
    public void AssignSosSlots_AllOnSlotOne_MovesLaterOnesToFreeSlots()
    {
        var a = TrackerSimCommandCompiler.AssignSosSlots(
            [C(1, 1, "03001110001"), C(2, 1, "03001110002"), C(3, 1, "03001110003")], 3);

        a.SlotPhones.Should().Equal("+923001110001", "+923001110002", "+923001110003");
        a.Moved.Select(m => (m.Contact.ContactId, m.DeviceSlot)).Should().Equal((2, 2), (3, 3));
    }

    [Fact]
    public void AssignSosSlots_VehicleContactWinsTheClash_AndFourthIsDropped()
    {
        var a = TrackerSimCommandCompiler.AssignSosSlots(
        [
            C(1, 1, "03001110001"),
            C(9, 1, "03001110009", vehicle: true),
            C(2, 2, "03001110002"),
            C(3, 3, "03001110003"),
        ], 3);

        a.Slots[0]!.ContactId.Should().Be(9);
        a.Dropped.Should().ContainSingle().Which.ContactId.Should().BeOneOf(1, 2, 3);
        a.Slots.Should().OnlyContain(s => s != null);
    }

    [Fact]
    public void AssignSosSlots_SameNumberTwice_IsPlacedOnce()
    {
        var a = TrackerSimCommandCompiler.AssignSosSlots(
            [C(1, 1, "03001110001"), C(2, 2, "+923001110001")], 3);

        a.SlotPhones.Should().Equal("+923001110001", "", "");
    }

    [Fact]
    public void Ev26rCompiler_WritesNumbersByPosition_EmptySlotStaysEmpty()
    {
        var payloads = TrackerSimCommandCompiler.CompileProvisioningPlan(
            "jimi_ev26r", "JimiGt06", true, true, true, false, 3,
            ["", "+923001110002", "+923001110003"], DefaultRules()).Select(c => c.Payload).ToList();

        payloads.Should().Contain("SOS,D,1,2,3#");
        payloads.Should().Contain("SOS,A,,+923001110002,+923001110003#");
        payloads.Should().Contain("CENTER,A,+923001110002#");
    }

    [Fact]
    public void Ev26rCapabilitySeed_CompilesAFullPlan_NotZeroCommands()
    {
        // Values of the jimi_ev26r row GpsSimAlertEv26rCapabilityMigration seeds.
        var commands = TrackerSimCommandCompiler.CompileProvisioningPlan(
            "jimi_ev26r", "JimiGt06",
            supportsDirectSms: true, supportsDirectVoiceCall: true, supportsPerEventToggle: true,
            supportsDeviceGeofence: true, maxAuthorizedNumbers: 3,
            authorizedPhones: ["+923001110001", "+923001110002", "+923001110003"],
            rules: DefaultRules());

        commands.Count.Should().BeGreaterThan(10);
        commands.Select(c => c.Payload).Should().Contain("SOS,A,+923001110001,+923001110002,+923001110003#");
        // POWERALM accepts calls on EV26R: SMS + call = mode 2.
        commands.Select(c => c.Payload).Should().Contain("POWERALM,ON,2#");
    }

    [Fact]
    public void TrackerWithoutCallSupport_NeverGetsCallModes()
    {
        var payloads = TrackerSimCommandCompiler.CompileProvisioningPlan(
            "jimi_vg03", "JimiGt06", true, supportsDirectVoiceCall: false, true, false, 3,
            ["+923001110001"], DefaultRules()).Select(c => c.Payload).ToList();

        payloads.Should().Contain("POWERALM,ON,1#");
        // The reporting mode is the parameter right after ON for every alarm command except MOVING,ON,200,{mode}#.
        payloads.Where(p => p.Contains(",ON,")).Select(ModeOf).Should().NotContain(m => m == "2" || m == "3");
    }

    private static string ModeOf(string payload)
    {
        var parts = payload.TrimEnd('#').Split(',');
        return parts[0] == "MOVING" ? parts[3] : parts[2];
    }

    [Fact]
    public void Migration_SeedsEv26rAsVerifiedWithSmsAndCall()
    {
        GpsSimAlertEv26rCapabilityMigration.SeedEv26rCapabilitySql.Should()
            .Contain("N'jimi_ev26r'").And.Contain("N'Verified'").And.Contain("1, 1, 1");
    }

    /// <summary>
    /// Runs the migration's seed and slot-repair SQL inside a transaction that is rolled back.
    /// Opt-in: needs SHEIKHGO_SG01_SQL_CONNECTION (a Development DB, never production).
    /// </summary>
    [LiveSqlFact]
    public async Task LiveSql_SeedResolvesEv26r_AndSlotRepairIsIdempotent()
    {
        var cs = Environment.GetEnvironmentVariable(Sg01GpsIngestFactsLiveSqlTests.ConnectionEnvName);
        await using var conn = new SqlConnection(cs);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var t = (SqlTransaction)tx;

        await conn.ExecuteAsync(GpsSimAlertEv26rCapabilityMigration.SeedEv26rCapabilitySql,
            new { EventsJson = GpsSimAlertEv26rCapabilityMigration.AllEventsJson, Notes = "test" }, t);
        await conn.ExecuteAsync(GpsSimAlertEv26rCapabilityMigration.SeedEv26rCapabilitySql,
            new { EventsJson = GpsSimAlertEv26rCapabilityMigration.AllEventsJson, Notes = "test" }, t);

        var ev26r = (await conn.QueryAsync<string>("""
            SELECT FirmwareVerificationStatus FROM GpsAlerts.DeviceAlertCapabilities
            WHERE TenantId IS NULL AND GpsDeviceId IS NULL AND CatalogKey = N'jimi_ev26r' AND SupportsDirectTrackerSms = 1;
            """, transaction: t)).ToList();
        ev26r.Should().ContainSingle().Which.Should().Be("Verified");

        var tenantId = await conn.ExecuteScalarAsync<int>("SELECT TOP 1 Id FROM dbo.Tenants ORDER BY Id;", transaction: t);
        // A vehicle id no real row uses, so the scope holds only the three test contacts.
        const int scopeVehicleId = -987654;
        foreach (var n in new[] { "+923000000101", "+923000000102", "+923000000103" })
        {
            await conn.ExecuteAsync("""
                INSERT INTO GpsAlerts.CustomerAlertContacts (TenantId, VehicleId, ContactName, PhoneNumber, SlotIndex, IsActive)
                VALUES (@TenantId, @VehicleId, N'Slot test', @Phone, 1, 1);
                """, new { TenantId = tenantId, VehicleId = scopeVehicleId, Phone = n }, t);
        }

        await conn.ExecuteAsync(GpsSimAlertEv26rCapabilityMigration.RenumberDuplicateSlotsSql, transaction: t);
        var slots = (await conn.QueryAsync<int>("""
            SELECT SlotIndex FROM GpsAlerts.CustomerAlertContacts
            WHERE TenantId = @TenantId AND VehicleId = @VehicleId ORDER BY Id;
            """, new { TenantId = tenantId, VehicleId = scopeVehicleId }, t)).ToList();
        slots.Should().Equal(1, 2, 3);

        await conn.ExecuteAsync(GpsSimAlertEv26rCapabilityMigration.RenumberDuplicateSlotsSql, transaction: t);
        var slotsAfter = (await conn.QueryAsync<int>("""
            SELECT SlotIndex FROM GpsAlerts.CustomerAlertContacts
            WHERE TenantId = @TenantId AND VehicleId = @VehicleId ORDER BY Id;
            """, new { TenantId = tenantId, VehicleId = scopeVehicleId }, t)).ToList();
        slotsAfter.Should().Equal(1, 2, 3);

        await tx.RollbackAsync();
    }
}
