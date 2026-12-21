# Fleet Alerts — BWY-217 end-to-end rehearsal

Scope: prove the Fleet Alerts module (`/platform/fleet-alerts → SIM SMS & Calls`)
actually makes the Jimi **EV26R** tracker fitted to **BWY-217** send its own
SMS + Auto-Call to a registered owner number when an alarm fires. Nothing
in this module is "done" until this rehearsal passes.

Why this is a document, not a test:
- Delivery to the handset is the GSM carrier's job. The server cannot observe
  it, so no automated test can sign this off.
- The ACK string the device emits (`SET OK!` and friends) is only meaningful
  against the real firmware.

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

1. Open the vehicle's row → **Sync tracker commands**.
2. Watch the delivery history. For each catalog event, one row appears
   with `DeliveryChannel = TrackerSimSms` and `Status = CommandSent`.

**Expected commands** (EV26R / GT06 family, in order):
- `SOS,A,<owner>#` (SOS1 number)
- `SOSPERMIT,0,1#` (permit SOS to send SMS)
- `ACCALM,ON,1#` (ignition alarm, SMS only — P2 mode 1)
- `POWERALM,ON,1,10,10#` (external power loss, SMS only — P2 mode 1)
- `SENALM,ON,2#` (collision SMS + Auto-Call — P2 mode 2)
- `MOVING,ON,2#` (illegal movement SMS + Auto-Call — P2 mode 2)
- `PULLALM,ON,2#` (device tamper SMS + Auto-Call — P2 mode 2)
- `SPEED,ON,1,<thr>#` (overspeed SMS only)
- `FENCE,ON,1,...#` (geofence SMS only; server geofence skipped)

**Record for each**: the device reply text as logged. It should contain
`SET OK!`. Anything else (timeout, `SET FAIL`, nothing) means the command
did not land — do not continue, retry or escalate to Jimi (template email
at `SimAlertEventCatalog.BuildJimiTechnicalInquiryEmail`).

---

## 3. Fire ignition ON

1. Turn the key. Wait ≤ 30 s.
2. Check owner phone: expect one SMS from the tracker SIM. Message body
   should contain the vehicle name/plate, time, and a Google Maps URL.
3. Check `GpsAlerts.DeviceEventLogs`: one `ignition_on` row with device
   timestamp.
4. Check `GpsAlerts.NotificationLogs`: one `TrackerAutonomous` row,
   `Channel = TrackerSimSms`. No `ServerSms` row for the same event
   within the hour (dedup guard).

**If no SMS arrives**:
- Note which carrier the SIM is on (DetectPakistaniOperator).
- Check the tracker SIM has balance and SMS is enabled on the plan.
- Read back the device config: `PARAM#` → confirm `SOSPERMIT = 0,1`
  and `ACCALM = ON,1`.

---

## 4. Unplug external power (15 s)

1. Pull the power lead. Wait 15 s. Reconnect.
2. Expect: (a) one SMS, (b) one Auto-Call to the owner from the tracker
   SIM (P2 = 2). The call is a short beep tone — the device does not
   speak.
3. `NotificationLogs`: one `TrackerAutonomous` row for `power_cut`.

**Known gap**: whether the call was answered or missed is not visible to
the server. The UI must not claim otherwise (Phase 1 KPI tile already
drops the "Delivered" word).

---

## 5. Collision / SOS button

1. Press the hardwired SOS button (if fitted) OR tilt the device enough
   to trigger SENALM on a bench test.
2. Expect SMS + Auto-Call on the owner phone.
3. `NotificationLogs`: one row, `event_type = collision` or `sos`.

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
Traccar device id, the SIM operator, and any `SET FAIL` command the
device returned. File the notes next to this document. If anything is
red, the branch does not merge — investigate (usually: wrong firmware,
no balance, or SMS blocked by APN policy).

Not covered by this rehearsal — tracked separately:
- `TrackerCommandQueue` + retry/ACK rewrite (Phase 3 deferred).
- Device alarm-packet → `AlarmReceived` log hook (Phase 3 deferred).
- Carrier delivery-report webhook (no gateway integration yet).
