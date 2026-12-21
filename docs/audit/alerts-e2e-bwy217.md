# Fleet Alerts — BWY-217 end-to-end rehearsal

Scope: prove the Fleet Alerts module (`/platform/fleet-alerts → SIM SMS & Calls`)
actually makes the Jimi **EV26R** tracker fitted to **BWY-217** send its own
SMS + Auto-Call to a registered owner number when an alarm fires. Nothing
in this module is "done" until this rehearsal passes.

Why this is a document, not a test:
- Delivery to the handset is the GSM carrier's job. The server cannot observe
  it, so no automated test can sign this off.
- The reply the device sends back (`OK!`, `invalid command!`) is only
  meaningful against the real firmware.

Command syntax below follows the Jimi IoT EV26R Operational Commands Manual
V1.0 (2025-05-21). The BWY-217 tracker is labelled "VG03" in Traccar but
answered the EV26R commands (see the 2026-12-21 result at the end), so the
compiler sends `jimi_vg03` trackers the EV26R command set.

---

## 0. Prerequisites

- BWY-217 ignition ON, open sky, both LEDs steady.
- An owner mobile you control. It MUST NOT be on the opt-out list
  (`GpsAlerts.OptOutNumbers` — see Phase 2 migration).
- A company picked in the ERP header switcher. All-companies mode now 409s
  on writes (Phase 2 guard), which is intended.
- You can read the live `GpsAlerts.NotificationLogs` table (DBeaver / SSMS).

---

## 1. Register the owner phone as SOS1

1. In the ERP: `/platform/fleet-alerts → SIM SMS & Calls → Contacts`.
2. Add owner phone with the vehicle set to BWY-217, slot 1, language =
   whatever the owner reads. Save.

**Expected**:
- 201 Created, contact row visible with `IsSyncedToTracker = 0`.
- No 409 (if you see one, check: company picked? phone not on opt-out?
  vehicle already at 3 active contacts?).

---

## 2. Push the GPRS provisioning commands

1. Dashboard tab → Fleet Tracker SIM Roster → BWY-217 row → **Sync via GPRS**.
2. The command plan opens with a **Device Reply** column. Replies reach
   SheikhGo with the Traccar event sync (every ~10 s); the page checks again
   every 5 s for a minute. **Device Replies** on the row shows the last 24 h.

**Expected commands** for a `jimi_vg03` / `jimi_ev26r` tracker, every rule on
with tracker SMS, no device voice (the seeded VG03 capability), in order:

| Command | What it does | Reply seen on BWY-217 |
|---|---|---|
| `SOS,D,1,2,3#` | clears SOS slots 1–3 (an empty slot in `SOS,A` keeps its old number) | not sent yet |
| `SOS,A,<n1>,<n2>,<n3>#` | writes the ERP contacts into the slots | `OK! SOS1:… SOS2:… SOS3:…` |
| `SOSPERMIT,0,1#` | alarms go to **all** SOS numbers (factory default) | not sent yet |
| `CENTER,A,<n1>#` | admin number | `OK Center Number:…` |
| `ACCALM,ON,1,10,0#` | ignition alarm, SMS + GPRS, 10 s, any ACC change (`2` = ON only, `1` = OFF only) | `ACCALM,ON,1#` → `OK!` |
| `COLLIDE,ON,1,480,10,90,5#` | crash alarm: impact, then speed under 5 km/h (modes 0/1 only) | not sent yet |
| `SPEED,ON,10,<km/h>,1#` | overspeed for 10 s | `OK!` |
| `POWERALM,ON,1#` | external power cut (omitted P3/P4 = defaults 10 s / 1 s) | `OK!` |
| `PULLALM,ON,1#` | tracker removed (tamper) | not sent yet (`DISALM` → `invalid command!`) |
| `BATALM,ON,1#` | backup battery low | `OK!` |
| `SENALM,ON,0#` | parked vibration, **GPRS only**; kept on because the towing alarm starts from defense state | `SENALM,ON,1#` → `OK!` |
| `MOVING,ON,200,1#` | towing: parked car moved > 200 m | `OK! Moving Switch:ON; Radius:200m; Alarm type:1` |
| `SPEEDCHECK,ON,1,4,30,50#` | harsh acceleration / braking | not sent yet (`HARSHALM` → `invalid command!`) |
| `SWERVE,ON,1,30,60,3#` | harsh cornering | not sent yet |
| `FENCE,ON,0,<lat>,<lng>,<r>,,1#` | only when a rule uses a device-side geofence; empty trigger = either way | not sent |

**Record for each**: the device reply. `OK!` (or `OK! …`, `… set OK!`) means
the setting took. `invalid command!` means this firmware does not know the
command: note it, do not retry it, and ask Jimi (template email at
`SimAlertEventCatalog.BuildJimiTechnicalInquiryEmail`).

---

## 3. Fire ignition ON

1. Turn the key. Wait ≤ 30 s (ACCALM detection is 10 s).
2. Check every phone in the SOS slots: each should get one SMS from the
   tracker SIM. **The text is the tracker's own firmware text** (alarm name,
   position, a Maps link), not a SheikhGo template.
3. Check `GpsAlerts.DeviceEventLogs`: one `ignition_on` row with device
   timestamp.
4. `GpsAlerts.NotificationLogs` gets a `TrackerAutonomous` row only once the
   model's capability is marked `Verified` (Tab 4). While it is
   `PendingConfirmation` the server does not claim the tracker sent anything.

**If no SMS arrives**:
- Note which carrier the SIM is on (DetectPakistaniOperator).
- Check the tracker SIM has balance and SMS is enabled on the plan.
- Read back the device config: `PARAM#` (SOS numbers), `SOSPERMIT#`
  (expect `0,1`), `ACCALM#` (expect `ON,1,10,0`).

---

## 4. Unplug external power (15 s)

1. Pull the power lead. Wait 15 s. Reconnect.
2. Expect one SMS to every SOS number. An Auto-Call as well only if the
   capability says the tracker can call (then `POWERALM,ON,2#` was sent);
   the seeded VG03 capability says no, so `POWERALM,ON,1#` = SMS only.
3. If the tracker is pulled off its mount while unpowered, `PULLALM` may
   report removal instead: "If the removal alert is reported first, the
   power disconnection alarm will not be reported" (manual §6.10).

**Known gap**: whether a call was answered or missed is not visible to
the server. The UI must not claim otherwise (Phase 1 KPI tile already
drops the "Delivered" word).

---

## 5. Collision / SOS button

1. `COLLIDE` needs a real impact while moving, then the speed dropping
   under 5 km/h (manual §6.8): it cannot fire on a parked or bench device,
   and a speed bump followed by a quick stop can false-trigger it. Do not
   stage a crash: record whether one happens in normal use.
2. A bump on the **parked** car is `SENALM` (vibration). It now reports
   over GPRS only, so it shows in SheikhGo and does not SMS.
3. SOS button (if fitted): expect SMS to the SOS numbers.

---

## 6. Rate-limit + opt-out sanity

1. Hit **Send test SMS** 6 times in a row.
   **Expected**: first 5 return `CommandSent`, the 6th returns a 409
   with the per-minute cap message.
2. Add the owner phone to `GpsAlerts.OptOutNumbers` (manual INSERT for
   the rehearsal).
3. Try to save a contact with the same number.
   **Expected**: 409 "on the opt-out list".
4. Delete the opt-out row to restore state.

---

## 7. Dedup check

1. Toggle ignition ON / OFF rapidly (3 flaps in 30 s).
2. Owner phone should receive at most 1 SMS per hour per flap kind.
3. `NotificationQueue` should show one Pending row, not three
   (Phase 3 dedup inside `EnqueueAsync`).

---

## Sign-off

The rehearsal passes when every step above matches. Note the date, the
Traccar device id, the SIM operator, and any `invalid command!` the
device returned. File the notes next to this document. If anything is
red, the branch does not merge — investigate (usually: wrong firmware,
no balance, or SMS blocked by APN policy).

## Result — 2026-12-21, first sync (steps 1–2)

Run from a local API whose compiler predated the EV26R command set; the
evidence (redacted) is in Appendix B of
[`docs/gps/jimi-tracker-capability-matrix.md`](../gps/jimi-tracker-capability-matrix.md).

- 12 of 12 commands dispatched over GPRS; 12 replies came back within
  6 seconds, as Traccar `commandResult` events. They were stored, but the
  page did not show them — it now does (Device Reply column, Device Replies
  list: `GET api/gps/sim-alerts/devices/{id}/command-replies`).
- 10 commands answered `OK!`. `DISALM` and `HARSHALM` answered
  `invalid command!`: neither is in the EV26R manual. The compiler now sends
  `PULLALM`, and `SPEEDCHECK` + `SWERVE`.
- The `SOS` reply listed two numbers in SOS2 / SOS3 that no ERP contact has.
  `SOS,A` with an empty slot keeps the old number, so alarms go to those two
  phones too. The compiler now clears the slots first (`SOS,D,1,2,3#`), so
  the next sync removes them: add them as contacts first if they should stay.
- "collision" had been mapped to `SENALM`, which is the parked vibration
  alarm (manual §6.1), so crashes while driving raised no alarm and a bump
  on the parked car SMSed every SOS number. Collision is now `COLLIDE`;
  `SENALM` stays on GPRS-only for the towing alarm.
- That local build also sent `TIMER,10,1800#` and `SENDS,5#` (accepted):
  with ACC OFF the tracker now uploads a position every 30 minutes instead
  of 10 seconds. This branch does not send TIMER; send `TIMER,10,10#` to go
  back to the factory interval if wanted.
- Read-only queries at 12:13–12:14 UTC: `VERSION#` →
  `EV26R_EV26R_WAAM_V13.5_260330.1712` (the "VG03" label is wrong: it is an
  EV26R), `SOSPERMIT:0,1`, `ACCALM: ON,1,10,0`. So the next ignition ON and
  the next ignition OFF should each SMS all three SOS numbers, if the
  tracker SIM can send SMS.
- Two queries sent while the parked unit slept got no reply; resent two
  minutes later they answered at once. Sync while the ignition is ON (or
  right after switching it off), and re-sync if a row shows "No reply".
- Steps 3–7 not run yet: no ignition change had happened since the sync.

Not covered by this rehearsal — tracked separately:
- `TrackerCommandQueue` + retry/ACK rewrite (Phase 3 deferred).
- Device alarm-packet → `AlarmReceived` log hook (Phase 3 deferred).
- Carrier delivery-report webhook (no gateway integration yet).
