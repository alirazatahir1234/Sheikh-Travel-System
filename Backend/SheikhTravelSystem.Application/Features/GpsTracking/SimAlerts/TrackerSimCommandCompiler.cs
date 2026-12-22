using System.Globalization;

namespace SheikhTravelSystem.Application.Features.GpsTracking.SimAlerts;

public sealed record CompiledTrackerSimCommand(
    string Purpose,
    string EventType,
    string TraccarCommandType,
    string Payload,
    string Description);

public sealed record TrackerGeofenceSpec(
    string Name,
    double CenterLatitude,
    double CenterLongitude,
    int RadiusMeters);

/// <summary>A contact that wants to be on a tracker's SOS list, with the slot the admin chose.</summary>
public sealed record SosSlotCandidate(int ContactId, string ContactName, string PhoneNumber, int SlotIndex, bool IsVehicleSpecific);

/// <summary>
/// Where each contact lands on the tracker. <see cref="Slots"/>[0] is SOS1; a null entry is an empty slot.
/// <see cref="Moved"/> lists contacts that got another slot than the one they asked for;
/// <see cref="Dropped"/> lists contacts that did not fit at all.
/// </summary>
public sealed record SosSlotAssignment(
    IReadOnlyList<SosSlotCandidate?> Slots,
    IReadOnlyList<(SosSlotCandidate Contact, int DeviceSlot)> Moved,
    IReadOnlyList<SosSlotCandidate> Dropped)
{
    public IReadOnlyList<string> SlotPhones => Slots.Select(s => s?.PhoneNumber ?? "").ToList();
}

/// <summary>
/// Compiles direct Tracker-SIM provisioning commands (authorized customer numbers + per-event alarm modes +
/// optional device-side circular geofence + test location SMS) across Jimi/Concox GT06 (JM-VG03, VL103M, VL802, GT06N),
/// Teltonika FMB/FMC, Queclink @Track, and Sinotrack H02 protocols.
/// </summary>
public static class TrackerSimCommandCompiler
{
    /// <summary>
    /// Puts contacts on the tracker's SOS slots. Each contact gets the slot it asked for; on a clash a
    /// vehicle-specific contact wins over a fleet-wide one (then the lower Id wins) and the loser moves to the
    /// first free slot. Contacts past <paramref name="slotCount"/> are dropped. The same number twice
    /// keeps only its first placement.
    /// </summary>
    public static SosSlotAssignment AssignSosSlots(IEnumerable<SosSlotCandidate> candidates, int slotCount)
    {
        var count = Math.Clamp(slotCount, 1, 5);
        var slots = new SosSlotCandidate?[count];
        var moved = new List<(SosSlotCandidate, int)>();
        var dropped = new List<SosSlotCandidate>();
        var seenPhones = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var ordered = candidates
            .Select(c => (Contact: c, Phone: SimAlertEventCatalog.NormalizeCustomerPhone(c.PhoneNumber)))
            .Where(x => !string.IsNullOrWhiteSpace(x.Phone))
            .OrderBy(x => x.Contact.IsVehicleSpecific ? 0 : 1)
            .ThenBy(x => x.Contact.SlotIndex)
            .ThenBy(x => x.Contact.ContactId)
            .ToList();

        var unplaced = new List<SosSlotCandidate>();
        foreach (var (contact, phone) in ordered)
        {
            if (!seenPhones.Add(phone!))
                continue;
            var normalized = contact with { PhoneNumber = phone! };
            var wanted = contact.SlotIndex - 1;
            if (wanted >= 0 && wanted < count && slots[wanted] is null)
                slots[wanted] = normalized;
            else
                unplaced.Add(normalized);
        }

        foreach (var contact in unplaced)
        {
            var free = Array.FindIndex(slots, s => s is null);
            if (free < 0)
            {
                dropped.Add(contact);
                continue;
            }
            slots[free] = contact;
            moved.Add((contact, free + 1));
        }

        return new SosSlotAssignment(slots, moved, dropped);
    }

    public static IReadOnlyList<CompiledTrackerSimCommand> CompileProvisioningPlan(
        string? catalogKey,
        string protocolFamily,
        bool supportsDirectSms,
        bool supportsDirectVoiceCall,
        bool supportsPerEventToggle,
        bool supportsDeviceGeofence,
        int maxAuthorizedNumbers,
        IReadOnlyList<string> authorizedPhones,
        IReadOnlyList<SimNotificationRuleDto> rules,
        IReadOnlyList<TrackerGeofenceSpec>? deviceGeofences = null)
    {
        // authorizedPhones is positional: entry n is SOS slot n+1, and "" is an empty slot
        // (see AssignSosSlots). A repeated number keeps its first slot only.
        var maxSlots = Math.Clamp(maxAuthorizedNumbers, 1, 5);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var slotPhones = authorizedPhones
            .Take(maxSlots)
            .Select(SimAlertEventCatalog.NormalizeCustomerPhone)
            .Select(p => !string.IsNullOrWhiteSpace(p) && seen.Add(p!) ? p! : "")
            .ToList();
        while (slotPhones.Count > 0 && slotPhones[^1].Length == 0)
            slotPhones.RemoveAt(slotPhones.Count - 1);
        var phones = slotPhones.Where(p => p.Length > 0).ToList();

        if (!supportsDirectSms && !supportsDirectVoiceCall)
            return [];

        return protocolFamily.Trim().ToLowerInvariant() switch
        {
            "teltonika" => CompileTeltonika(phones, rules, supportsDirectSms, supportsDirectVoiceCall),
            "queclink" => CompileQueclink(phones, rules, supportsDirectSms, supportsDirectVoiceCall),
            "sinotrackh02" => CompileSinotrackH02(phones),
            _ => CompileJimiGt06(
                catalogKey,
                slotPhones,
                rules,
                supportsDirectSms,
                supportsDirectVoiceCall,
                supportsPerEventToggle,
                supportsDeviceGeofence,
                deviceGeofences)
        };
    }

    public static CompiledTrackerSimCommand CompileTestSmsTrigger(string? catalogKey, string protocolFamily)
    {
        var family = (protocolFamily ?? "JimiGt06").Trim().ToLowerInvariant();
        if (family == "teltonika")
            return new("TestSimSms", "test_sms", "custom", "getgps", "Triggers Teltonika unit to reply with live GPS coordinates from its SIM.");
        if (family == "queclink")
            return new("TestSimSms", "test_sms", "custom", "AT+GTRTO=gl300,1,,,,,,FFFF$", "Requests immediate position SMS/report from Queclink SIM.");

        var payload = UsesEv26rCommandSet(catalogKey) ? "URL#" : "WHERE#";
        return new("TestSimSms", "test_sms", "custom", payload,
            $"Asks the Jimi/GT06 tracker for its location ({payload}). Sent over GPRS, the answer comes back to the server " +
            "as a device reply; it is not sent as an SMS to any phone.");
    }

    /// <summary>
    /// True for the models that get the EV26R command set (Jimi IoT EV26R Operational Commands
    /// Manual V1.0, 2025-05-21). Field evidence, BWY-217 rehearsal 2026-12-21: a tracker Traccar
    /// labels "VG03" answered "invalid command!" to DISALM and HARSHALM and "OK!" to every
    /// EV26R-manual command it was sent, and VERSION# reported EV26R firmware (V13.5). So
    /// jimi_vg03 compiles the EV26R set too. Other GT06-family
    /// models keep their old commands until a device of that model has been tested.
    /// </summary>
    public static bool UsesEv26rCommandSet(string? catalogKey) =>
        string.Equals(catalogKey, "jimi_vg03", StringComparison.OrdinalIgnoreCase)
        || string.Equals(catalogKey, "jimi_ev26r", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<CompiledTrackerSimCommand> CompileJimiGt06(
        string? catalogKey,
        IReadOnlyList<string> slotPhones,
        IReadOnlyList<SimNotificationRuleDto> rules,
        bool supportsSms,
        bool supportsVoice,
        bool supportsPerEvent,
        bool supportsDeviceGeofence,
        IReadOnlyList<TrackerGeofenceSpec>? geofences)
    {
        var cmds = new List<CompiledTrackerSimCommand>();
        var ev26r = UsesEv26rCommandSet(catalogKey);
        var phones = slotPhones.Where(p => p.Length > 0).ToList();

        // SOS,A writes by position: an empty slot keeps the number already there
        // (EV26R manual §3 rule 6, same on VG03 / VL103M / VL802 / GT06N). The BWY-217
        // rehearsal found two leftover numbers in SOS2/SOS3 that no ERP contact had,
        // and firmware ACCALM sends to all three slots. Clear every slot first, and
        // the master CENTER slot, so the tracker holds only what ERP currently has —
        // including the "ERP has nothing" case, where the device must end up empty.
        cmds.Add(new(
            "ClearAuthorizedNumbers",
            "contacts",
            "custom",
            "SOS,D,1,2,3#",
            "Clears tracker SOS slots 1–3 so no leftover number from a previous owner keeps receiving alarms."));

        cmds.Add(new(
            "ClearCenterNumber",
            "contacts",
            "custom",
            "CENTER,D#",
            "Clears the master CENTER number so no leftover owner number keeps control of the tracker."));

        if (phones.Count > 0)
        {
            var s1 = slotPhones.ElementAtOrDefault(0) ?? "";
            var s2 = slotPhones.ElementAtOrDefault(1) ?? "";
            var s3 = slotPhones.ElementAtOrDefault(2) ?? "";
            var master = phones[0];

            cmds.Add(new(
                "AuthorizeNumbers",
                "contacts",
                "custom",
                $"SOS,A,{s1},{s2},{s3}#",
                $"Programs up to 3 authorized customer SIM numbers ({string.Join(", ", phones)}) into tracker SOS slots 1–3."));

            if (ev26r)
            {
                // SOSPERMIT,0,1# is the EV26R factory default (manual §4.14): P1 = 0 lets any number
                // query or change settings by SMS; P2 = 1 sends alarms to ALL SOS numbers (P2 = 0
                // would send them to SOS1 only). The tracker already SMSes on this default; we send
                // it so an earlier SOSPERMIT,x,0 cannot leave SOS2 and SOS3 without alerts.
                cmds.Add(new(
                    "SetAlertRecipients",
                    "contacts",
                    "custom",
                    "SOSPERMIT,0,1#",
                    "Sends alarm SMS to all SOS numbers, not only SOS1 (SOSPERMIT,0,1 — the factory default)."));
            }

            cmds.Add(new(
                "SetCenterNumber",
                "contacts",
                "custom",
                $"CENTER,A,{master}#",
                $"Sets primary vehicle owner number ({master}) as master CENTER number."));
        }

        if (!supportsPerEvent)
            return cmds;

        // Per-command reporting-method capability from the EV26R manual (sec. 6.1–6.15):
        //   SENALM, POWERALM, PULLALM (tamper), MOVING, SOS                          → modes 0/1/2/3
        //   COLLIDE, ACCALM, SPEED, BATALM, SWERVE, SPEEDCHECK, FENCE                → modes 0/1 only
        // We clamp the compiled P2 so we never emit a mode the device will reject. On the EV26R
        // set, collision is COLLIDE (0/1); other GT06 models still use SENALM for it (0–3).
        bool CommandAcceptsCall(string eventType) => eventType.ToLowerInvariant() switch
        {
            "collision" => !ev26r,
            "power_cut" or "device_tamper" or "vehicle_movement" or "sos" => true,
            _ => false,
        };

        int ModeFor(SimNotificationRuleDto? r)
        {
            if (r is null || !r.IsEnabled)
                return -1;

            var wantSms = supportsSms && r.TrackerSimSmsEnabled;
            var wantCall = supportsVoice
                           && r.AutoCallMode is "TrackerSim" or "TrackerThenServerFallback"
                           && CommandAcceptsCall(r.EventType);

            if (wantSms && wantCall) return 2; // 2 = GPRS + SMS + Call
            if (wantSms) return 1;             // 1 = GPRS + SMS
            if (wantCall) return 3;            // 3 = GPRS + Call
            return 0;                          // 0 = GPRS only
        }

        var ruleMap = rules.ToDictionary(r => r.EventType, StringComparer.OrdinalIgnoreCase);

        // 1. Ignition ON / OFF (ACCALM)
        var ignOn = ruleMap.GetValueOrDefault("ignition_on");
        var ignOff = ruleMap.GetValueOrDefault("ignition_off");
        var ignOnMode = ModeFor(ignOn);
        var ignOffMode = ModeFor(ignOff);
        var ignMode = Math.Max(ignOnMode, ignOffMode);
        if (ignMode > 0 && ev26r)
        {
            // ACCALM,ON,P2,P3,P4# (manual §6.15): P3 = 10 s detection (default), P4 = which edge
            // alerts: 0 any change, 1 ACC OFF only, 2 ACC ON only. Only the edges the ERP enables.
            var trigger = (ignOnMode > 0, ignOffMode > 0) switch
            {
                (true, false) => 2,
                (false, true) => 1,
                _ => 0,
            };
            var edges = trigger switch { 2 => "Ignition ON", 1 => "Ignition OFF", _ => "Ignition ON and OFF" };
            cmds.Add(new("ConfigureAlarm", "ignition_on", "custom", $"ACCALM,ON,{ignMode},10,{trigger}#",
                $"Enables direct tracker SIM alert on {edges} (mode {ignMode}, 10 s detection)."));
        }
        else
        {
            cmds.Add(ignMode > 0
                ? new("ConfigureAlarm", "ignition_on", "custom", $"ACCALM,ON,{ignMode}#", $"Enables direct tracker SIM alert on Ignition ON/OFF (mode {ignMode}).")
                : new("ConfigureAlarm", "ignition_on", "custom", "ACCALM,OFF#", "Keeps Ignition reporting on GPRS without direct tracker SIM SMS."));
        }

        // 2. Collision
        var colRule = ruleMap.GetValueOrDefault("collision");
        var colMode = ModeFor(colRule);
        if (ev26r)
        {
            // COLLIDE is the EV26R crash alarm (manual §6.8): impact, then low speed. It takes
            // modes 0/1 only, so no Auto-Call. Manual defaults: impact level 480, 10 s, 90 s, 5 km/h.
            var callDropped = colRule?.IsEnabled == true && colRule.AutoCallMode != "Off" && supportsVoice;
            cmds.Add(colMode > 0
                ? new("ConfigureAlarm", "collision", "custom", $"COLLIDE,ON,{colMode},480,10,90,5#",
                    $"Enables collision alarm (impact followed by low speed) direct SIM SMS (mode {colMode})." +
                    (callDropped ? " COLLIDE cannot place a call: SMS only." : ""))
                : new("ConfigureAlarm", "collision", "custom", "COLLIDE,OFF#", "Disables the tracker's collision alarm SMS."));
        }
        else
        {
            cmds.Add(colMode > 0
                ? new("ConfigureAlarm", "collision", "custom", $"SENALM,ON,{colMode}#", $"Enables G-sensor collision/impact SIM alert (mode {colMode}).")
                : new("ConfigureAlarm", "collision", "custom", "SENALM,OFF#", "Disables direct SIM SMS on G-sensor vibration/impact."));
        }

        // 3. Overspeed (SPEED,ON,10,{kmh},{mode}#)
        var speedRule = ruleMap.GetValueOrDefault("speed_exceeded");
        var speedMode = ModeFor(speedRule);
        var limitKmh = Math.Clamp(speedRule?.SpeedThresholdKmh ?? 100, 30, 220);
        cmds.Add(speedMode > 0
            ? new("ConfigureAlarm", "speed_exceeded", "custom", $"SPEED,ON,10,{limitKmh},{speedMode}#", $"Enables Overspeed > {limitKmh} km/h (10s sustain) direct SIM alert (mode {speedMode}).")
            : new("ConfigureAlarm", "speed_exceeded", "custom", "SPEED,OFF#", "Disables device-side overspeed SIM SMS (server-side overspeed stays active)."));

        // 4. Power Disconnect (POWERALM)
        var pwrMode = ModeFor(ruleMap.GetValueOrDefault("power_cut"));
        cmds.Add(pwrMode > 0
            ? new("ConfigureAlarm", "power_cut", "custom", $"POWERALM,ON,{pwrMode}#", $"Enables external power-cut direct SIM SMS/Call (mode {pwrMode}).")
            : new("ConfigureAlarm", "power_cut", "custom", "POWERALM,OFF#", "Disables direct SIM SMS on external power cut."));

        // 5. Device Tamper — EV26R: PULLALM, the removal alarm (manual §6.10, modes 0–3). The
        //    BWY-217 tracker answered "invalid command!" to DISALM.
        var tamperMode = ModeFor(ruleMap.GetValueOrDefault("device_tamper"));
        var tamperCmd = ev26r ? "PULLALM" : "DISALM";
        cmds.Add(tamperMode > 0
            ? new("ConfigureAlarm", "device_tamper", "custom", $"{tamperCmd},ON,{tamperMode}#",
                ev26r
                    ? $"Enables tracker removal (tamper) direct SIM alert (mode {tamperMode})."
                    : $"Enables light/removal tamper direct SIM alert (mode {tamperMode}).")
            : new("ConfigureAlarm", "device_tamper", "custom", $"{tamperCmd},OFF#", "Disables direct SIM SMS on tamper sensor."));

        // 6. Low Battery (BATALM)
        var batMode = ModeFor(ruleMap.GetValueOrDefault("low_battery"));
        cmds.Add(batMode > 0
            ? new("ConfigureAlarm", "low_battery", "custom", $"BATALM,ON,{batMode}#", $"Enables backup battery low direct SIM SMS (mode {batMode}).")
            : new("ConfigureAlarm", "low_battery", "custom", "BATALM,OFF#", "Disables direct SIM SMS on low backup battery."));

        // 7. Unexpected Vehicle Movement / Towing (MOVING,ON,200,{mode}#)
        var movMode = ModeFor(ruleMap.GetValueOrDefault("vehicle_movement"));
        if (ev26r)
        {
            // SENALM is the PARKED vibration alarm (manual §6.1), not a crash alarm, and the tracker
            // only enters defense state — which the towing alarm starts from (§6.4) — while SENALM
            // is on. So: on while towing alerts are wanted, but GPRS-only (mode 0), so a bump on a
            // parked car reaches the server without SMSing every SOS number; off otherwise.
            cmds.Add(movMode > 0
                ? new("ConfigureAlarm", "vehicle_movement", "custom", "SENALM,ON,0#",
                    "Keeps the parked vibration sensor on (needed for the towing alarm), reported over GPRS only — no SMS per bump.")
                : new("ConfigureAlarm", "vehicle_movement", "custom", "SENALM,OFF#",
                    "Turns the parked vibration alarm off (no towing alert wanted)."));
        }
        cmds.Add(movMode > 0
            ? new("ConfigureAlarm", "vehicle_movement", "custom", $"MOVING,ON,200,{movMode}#", $"Enables parked movement/towing (>200m) direct SIM alert (mode {movMode}).")
            : new("ConfigureAlarm", "vehicle_movement", "custom", "MOVING,OFF#", "Disables device-side parked movement SIM SMS."));

        // 8. Harsh Driving
        if (ev26r)
        {
            // EV26R has two commands (manual §6.6, §6.7), modes 0/1 only, manual default thresholds.
            // The BWY-217 tracker answered "invalid command!" to HARSHALM.
            var accelBrakeMode = Math.Max(
                ModeFor(ruleMap.GetValueOrDefault("harsh_braking")),
                ModeFor(ruleMap.GetValueOrDefault("harsh_acceleration")));
            cmds.Add(accelBrakeMode > 0
                ? new("ConfigureAlarm", "harsh_braking", "custom", $"SPEEDCHECK,ON,{accelBrakeMode},4,30,50#",
                    $"Enables harsh acceleration (+30 km/h in 4 s) and harsh braking (−50 km/h in 4 s) direct SIM alert (mode {accelBrakeMode}).")
                : new("ConfigureAlarm", "harsh_braking", "custom", "SPEEDCHECK,OFF#", "Disables the harsh acceleration / braking alarm."));

            var turnMode = ModeFor(ruleMap.GetValueOrDefault("harsh_cornering"));
            cmds.Add(turnMode > 0
                ? new("ConfigureAlarm", "harsh_cornering", "custom", $"SWERVE,ON,{turnMode},30,60,3#",
                    $"Enables harsh cornering (30° in 3 s above 60 km/h) direct SIM alert (mode {turnMode}).")
                : new("ConfigureAlarm", "harsh_cornering", "custom", "SWERVE,OFF#", "Disables the harsh cornering alarm."));
        }

        // Jimi VL103M / VL802 extended harsh driving alarm (not tested on a device yet)
        var isJimi4G = string.Equals(catalogKey, "jimi_vl103m", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(catalogKey, "jimi_vl802", StringComparison.OrdinalIgnoreCase);
        if (isJimi4G)
        {
            var harshMode = new[]
            {
                ModeFor(ruleMap.GetValueOrDefault("harsh_cornering")),
                ModeFor(ruleMap.GetValueOrDefault("harsh_braking")),
                ModeFor(ruleMap.GetValueOrDefault("harsh_acceleration"))
            }.Max();

            if (harshMode > 0)
            {
                cmds.Add(new("ConfigureAlarm", "harsh_cornering", "custom", $"HARSHALM,ON,{harshMode}#",
                    $"Enables Jimi harsh cornering/braking/acceleration direct SIM alert (mode {harshMode})."));
            }
        }

        // 9. Optional Device-Side Geofence (Option B / Hybrid)
        var geoEnter = ruleMap.GetValueOrDefault("geofence_enter");
        var geoExit = ruleMap.GetValueOrDefault("geofence_exit");
        var usesDeviceGeo = supportsDeviceGeofence && (
            geoEnter?.GeofenceEvaluationMode is "DeviceSide" or "HybridBoth"
            || geoExit?.GeofenceEvaluationMode is "DeviceSide" or "HybridBoth");

        if (usesDeviceGeo && geofences is { Count: > 0 })
        {
            var g = geofences[0];
            var geoMode = Math.Max(Math.Max(ModeFor(geoEnter), ModeFor(geoExit)), 1);
            var bothWays = geoEnter?.IsEnabled == true && geoExit?.IsEnabled == true;
            // EV26R manual §6.13: the trigger is IN, OUT or empty, and empty means "crossed the
            // border either way". "INOUT" is not a value it lists.
            var direction = bothWays
                ? (ev26r ? "" : "INOUT")
                : geoExit?.IsEnabled == true ? "OUT" : "IN";
            var directionLabel = bothWays ? "IN and OUT" : direction;
            var radiusHundredMeters = Math.Clamp((int)Math.Round(g.RadiusMeters / 100.0), 1, 99);
            var lat = g.CenterLatitude.ToString("0.000000", CultureInfo.InvariantCulture);
            var lng = g.CenterLongitude.ToString("0.000000", CultureInfo.InvariantCulture);

            cmds.Add(new(
                "ConfigureDeviceGeofence",
                "geofence_exit",
                "custom",
                $"FENCE,ON,0,{lat},{lng},{radiusHundredMeters},{direction},{geoMode}#",
                $"Programs circular geofence '{g.Name}' ({radiusHundredMeters * 100}m, {directionLabel}) directly into tracker firmware."));
        }

        return cmds;
    }

    private static IReadOnlyList<CompiledTrackerSimCommand> CompileTeltonika(
        IReadOnlyList<string> phones,
        IReadOnlyList<SimNotificationRuleDto> rules,
        bool supportsSms,
        bool supportsVoice)
    {
        var cmds = new List<CompiledTrackerSimCommand>();

        // Teltonika GSM Predefined Numbers (params 7000..7004) persist in the device
        // flash: a tracker moved between customers keeps the old owner's numbers and
        // the firmware SMS/call events reach them. Setting each slot to empty
        // ("setparam 7000:;7001:;...") wipes the list before we write the new one —
        // same P0 cross-tenant leak the Jimi branch fixed on BWY-217.
        var clearPairs = Enumerable.Range(7000, 5).Select(id => $"{id}:");
        cmds.Add(new(
            "ClearAuthorizedNumbers",
            "contacts",
            "custom",
            $"setparam {string.Join(";", clearPairs)}",
            "Clears Teltonika GSM Predefined Numbers (7000..7004) so no leftover number from a previous owner keeps receiving SMS or calls."));

        if (phones.Count > 0)
        {
            var pairs = phones.Select((p, idx) => $"{7000 + idx}:{p}");
            cmds.Add(new(
                "AuthorizeNumbers",
                "contacts",
                "custom",
                $"setparam {string.Join(";", pairs)}",
                "Programs Teltonika GSM Predefined Numbers list (params 7000..7004) for direct SIM SMS & Call events."));
        }

        if (supportsSms || supportsVoice)
        {
            var overspeed = rules.FirstOrDefault(r => string.Equals(r.EventType, "speed_exceeded", StringComparison.OrdinalIgnoreCase));
            var speedLimit = Math.Clamp(overspeed?.SpeedThresholdKmh ?? 100, 30, 220);
            cmds.Add(new(
                "ConfigureAlarm",
                "all",
                "custom",
                $"setparam 11100:2;11104:{speedLimit};11400:2;11300:2",
                $"Configures Teltonika Crash (11400), Overspeed {speedLimit} km/h (11100), and Towing/Unplug SIM SMS triggers."));
        }

        return cmds;
    }

    private static IReadOnlyList<CompiledTrackerSimCommand> CompileQueclink(
        IReadOnlyList<string> phones,
        IReadOnlyList<SimNotificationRuleDto> rules,
        bool supportsSms,
        bool supportsVoice)
    {
        var cmds = new List<CompiledTrackerSimCommand>();

        // Queclink @Track GTDIS phonebook is stored in flash. An actionMask of 0 with
        // empty phone fields disables every direct SIM channel for the stored list, so
        // the previous owner's numbers stop receiving SMS / calls when the tracker
        // moves to another customer — same clear-before-add rule as the Jimi family.
        if (supportsSms || supportsVoice)
        {
            cmds.Add(new(
                "ClearAuthorizedNumbers",
                "contacts",
                "custom",
                "AT+GTDIS=gv300,0,,,,,,FFFF$",
                "Clears Queclink @Track phonebook (actionMask=0, empty slots) so no leftover number from a previous owner keeps receiving SMS or calls."));
        }

        if (phones.Count > 0 && (supportsSms || supportsVoice))
        {
            var p1 = phones.ElementAtOrDefault(0) ?? "";
            var p2 = phones.ElementAtOrDefault(1) ?? "";
            var p3 = phones.ElementAtOrDefault(2) ?? "";
            var actionMask = supportsSms && supportsVoice ? 3 : (supportsSms ? 1 : 2);
            cmds.Add(new(
                "AuthorizeNumbers",
                "contacts",
                "custom",
                $"AT+GTDIS=gv300,{actionMask},{p1},{p2},{p3},,,FFFF$",
                "Configures Queclink @Track direct SIM SMS / Voice Call phonebook."));

            var speedRule = rules.FirstOrDefault(r => string.Equals(r.EventType, "speed_exceeded", StringComparison.OrdinalIgnoreCase));
            if (speedRule is { IsEnabled: true, TrackerSimSmsEnabled: true })
            {
                var speed = Math.Clamp(speedRule.SpeedThresholdKmh ?? 100, 30, 220);
                cmds.Add(new(
                    "ConfigureAlarm",
                    "speed_exceeded",
                    "custom",
                    $"AT+GTSPD=gv300,1,0,{speed},10,300,0,0,0,0,,,,,,,,,,,,FFFF$",
                    $"Configures Queclink device-side overspeed threshold at {speed} km/h."));
            }
        }
        return cmds;
    }

    private static IReadOnlyList<CompiledTrackerSimCommand> CompileSinotrackH02(IReadOnlyList<string> phones)
    {
        var cmds = new List<CompiledTrackerSimCommand>();
        for (var i = 0; i < Math.Min(phones.Count, 3); i++)
        {
            cmds.Add(new(
                "AuthorizeNumbers",
                "contacts",
                "custom",
                $"{phones[i].TrimStart('+')}0000 {i + 1}",
                $"Authorizes VIP phone #{i + 1} ({phones[i]}) on Sinotrack H02 SIM."));
        }
        return cmds;
    }
}
