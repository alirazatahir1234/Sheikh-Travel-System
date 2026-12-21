# Jimi IoT tracker — customer SIM alert capability matrix

Status: **DRAFT — awaiting Jimi reply.**
Branch: `docs/alerts-jimi-capability-matrix`.
Related: [`Backend/SheikhTravelSystem.Application/Features/GpsTracking/SimAlerts/SimAlertEventCatalog.cs`](../../Backend/SheikhTravelSystem.Application/Features/GpsTracking/SimAlerts/SimAlertEventCatalog.cs), [`TrackerSimCommandCompiler.cs`](../../Backend/SheikhTravelSystem.Application/Features/GpsTracking/SimAlerts/TrackerSimCommandCompiler.cs).

## Why this doc exists

The Customer SIM Alert System sends SMS and (where supported) auto-dial voice calls directly from the tracker's installed SIM to the vehicle owner. Every event in the 14-row catalogue is only promised through a given channel once the device firmware is **confirmed** to support that channel. This matrix is the single source of truth. Rows flip from "pending" to "supported" / "unsupported" only when a written reply from Jimi IoT (or a successful real-device test) is pasted into the relevant appendix.

## Trackers in scope

| Column key | Model | Protocol | Notes |
|---|---|---|---|
| **EV26R** | Jimi EV26R 4G | GT06 over TCP :5023 | Catalogue code currently assumes EV26R SMS command set (SENALM / BATALM / POWERALM / MOVING / SPEED / ACCALM / FENCE / PULLALM / COLLIDE / SWERVE / SPEEDCHECK) — see `SimAlertEventCatalog.cs:25-30`. Firmware batch to confirm. |
| **VG03**  | Jimi JM-VG03  | GT06 over TCP :5023 | User-stated production model. Jimi reply must confirm which EV26R alarm commands are also available on VG03 firmware, or give the VG03 equivalents. |

The HTTP admin interface on `:8082` is Traccar's own API, not the device protocol. Device alarms flow in over **5023** (GT06) and are mapped into SheikhGo by `TraccarAlertEventMapper` → `SimAlertEventCatalog.MapToCatalogEventType`.

## Legend

- **Server SMS** — SheikhGo gateway (BizSMS / Jazz CPaaS) sends the SMS. Always available once the gateway is configured.
- **Device-SIM SMS** — the tracker's own SIM sends the SMS. Requires firmware support for the alarm command + reporting-method 1.
- **Device Auto-Call** — the tracker auto-dials one of the SOS slots. Requires firmware support for reporting-method 2 or 3.
- **Server Voice fallback** — SheikhGo places the voice call through Twilio Programmable Voice (Phase 2 critical escalation).
- **?** — pending Jimi reply.
- **Y / N** — confirmed in writing (reply pasted in appendix).
- **Y*** — confirmed by real-device test only (test log pasted in appendix); upgrade to **Y** once vendor confirms.

## Matrix

| # | Event type | Priority | Server SMS | Device-SIM SMS EV26R | Device-SIM SMS VG03 | Device Auto-Call EV26R | Device Auto-Call VG03 | Server Voice fallback (Phase 2) |
|---|---|---|---|---|---|---|---|---|
| 1 | `ignition_on` | Normal | Y | ? | ? | — | — | — |
| 2 | `ignition_off` | Normal | Y | ? | ? | — | — | — |
| 3 | `geofence_enter` | High | Y | ? | ? | — | — | — |
| 4 | `geofence_exit` | High | Y | ? | ? | — | — | — |
| 5 | `collision` | **Critical** | Y | ? | ? | ? | ? | Y (required) |
| 6 | `harsh_cornering` | Medium | Y | ? | ? | — | — | — |
| 7 | `harsh_braking` | Medium | Y | ? | ? | — | — | — |
| 8 | `harsh_acceleration` | Medium | Y | ? | ? | — | — | — |
| 9 | `speed_exceeded` | High | Y | ? | ? | — | — | — |
| 10 | `power_cut` | **Critical** | Y | ? | ? | ? | ? | Y (required) |
| 11 | `device_tamper` | **Critical** | Y | ? | ? | ? | ? | Y (required) |
| 12 | `low_battery` | High | Y | ? | ? | — | — | — |
| 13 | `vehicle_movement` | High | Y | ? | ? | ? | ? | — |
| 14 | `sos` | **Critical** | Y | ? | ? | ? | ? | Y (required) |

"Device Auto-Call" columns are intentionally **?** for the five rows the catalogue currently marks `SupportsAutoCall = true`. Everything else is "—" because EV26R reporting-method tables only accept modes 0/1 (SMS+GPRS) for those alarms — auto-call is not a firmware option regardless of what Jimi replies.

## Rules this matrix enforces

Three guardrails hold whatever Jimi says:

1. **Device-SIM SMS is capability-based, never mandatory.** A `?` or `N` in the EV26R / VG03 columns means `GpsSimAlertService` will not save a rule that relies on that channel for that model. Operator sees a greyed-out toggle with a tooltip pointing to this doc.
2. **Server Voice fallback is mandatory for every `Critical` row** regardless of what Device Auto-Call confirms. Collision, SOS, power cut, device tamper always escalate to Twilio if the queue has no delivered channel within 2 min (Phase 2, `SweepCriticalEscalationsAsync`).
3. **"Gateway accepted" ≠ "Delivered".** Server SMS rows stay `Sent` until the provider DLR webhook (`/api/gps-sim-alerts/webhooks/sms-dlr/{providerKey}`) confirms. Dashboard counters read `Delivered` only.

## Phase gating

- **Phase 1 (SMS gateway)** — ships regardless of this matrix; Server SMS is always Y.
- **Phase 2 (critical escalation)** — ships regardless of this matrix; Server Voice fallback is always Y for Critical.
- **Phase 3 (device-SIM provisioning)** — blocked. No `?` → `Y` row can be enabled in the ERP until the matrix flips. Any `?` at ship time means that row is hidden in the UI for that model and the rule falls back to Server SMS + (if Critical) Server Voice.
- **Phase 5 (TrackerCommandQueue + ACK)** — depends on Phase 3; needs confirmed `SET OK!` / error response strings per command, captured in Appendix B.

## How to update this doc

1. A Jimi reply (email or PDF) comes in. Paste the verbatim text under Appendix A below.
2. A real-device rehearsal (BWY-217) produces logs. Paste the relevant SMS / ACC lines under Appendix B.
3. For each matrix cell the new evidence covers, flip `?` → `Y` / `Y*` / `N` **in the same commit** that adds the appendix snippet. Never flip a cell without an evidence snippet.
4. If a flip changes which rows the ERP enables, open a follow-up PR on `GpsSimAlertService.cs` to loosen the save guard. Never silently promote a cell.

## Appendix A — Jimi IoT written replies

*(empty — paste reply here with date, sender, subject, and the paragraph that covers each confirmed row.)*

## Appendix B — Real-device test logs (BWY-217 rehearsal)

### B.1 — 2026-12-21, first GPRS sync (configuration commands only)

Tracker: the BWY-217 unit. Its Traccar `model` field reads `VG03`; that field is
typed in by whoever registers the device, the device does not report it.
SheikhGo resolved it to catalog key `jimi_vg03` (capability `PendingConfirmation`).
Sent from a local API build over GPRS (Traccar custom command), 12 commands;
replies are Traccar `commandResult` events, UTC, in arrival order. Phone numbers
redacted.

| UTC | Command sent | Device reply |
|---|---|---|
| 11:19:47.6 | `SOS,A,<owner>,,#` | `OK! SOS1:<owner> SOS2:<other number> SOS3:<other number>` |
| 11:19:48.7 | `CENTER,A,<owner>#` | `OK Center Number:<owner>` |
| 11:19:49.1 | `TIMER,10,1800#` | `OK!` |
| 11:19:49.7 | `SENDS,5#` | `OK!` |
| 11:19:50.0 | `ACCALM,ON,1#` | `OK!` |
| 11:19:50.6 | `SENALM,ON,1#` | `OK!` |
| 11:19:51.3 | `SPEED,ON,10,100,1#` | `OK!` |
| 11:19:51.9 | `POWERALM,ON,1#` | `OK!` |
| 11:19:52.1 | `DISALM,ON,1#` | `invalid command!` |
| 11:19:52.7 | `BATALM,ON,1#` | `OK!` |
| 11:19:53.3 | `MOVING,ON,200,1#` | `OK! Moving Switch:ON; Radius:200m; Alarm type:1` |
| 11:19:53.6 | `HARSHALM,ON,1#` | `invalid command!` |

Commands and replies are paired by order. The three replies that name their
command (SOS, CENTER, MOVING) sit exactly at their send positions, which
supports the pairing.

What this shows:
- The firmware knows the EV26R-manual commands it was sent with mode 1
  (SMS + GPRS): ACCALM, SENALM, SPEED, POWERALM, BATALM, MOVING, plus SOS,
  CENTER, TIMER, SENDS.
- `DISALM` and `HARSHALM` are unknown to it. Neither is in the EV26R manual;
  the manual's commands for those events are `PULLALM` (§6.10) and
  `SPEEDCHECK` / `SWERVE` (§6.6, §6.7). Those were not sent in this run.
- `SOS,A` with empty slots kept two older numbers in SOS2 / SOS3 (manual §3
  rule 6: for `SOS#` an empty parameter leaves the setting unchanged).
- No alarm had fired yet (the vehicle stayed parked, ignition off since
  07:33 UTC), so no SMS or call has been observed.

**No matrix cell flips on this evidence.** Accepting a configuration command
is not proof the tracker SIM delivers the SMS, and a rejected `DISALM` /
`HARSHALM` says nothing about the events themselves. The SMS columns move to
**Y*** only with an observed SMS for that event (B.3 onward).

### B.2 — 2026-12-21, read-only queries (same tracker, parked, ACC OFF)

| UTC | Query | Device reply |
|---|---|---|
| 12:13:22.9 | `VERSION#` | `[VERSION]EV26R_EV26R_WAAM_V13.5_260330.1712` |
| 12:14:20.5 | `SOSPERMIT#` | `SOSPERMIT:0,1` |
| 12:14:20.9 | `ACCALM#` | `ACCALM: ON,1,10,0` |
| 12:14:22.6 | `SOS#` | `SOS1:<owner> SOS2:<other number> SOS3:<other number>` |

- The firmware is **EV26R** (V13.5). The "VG03" in Traccar is only a label, so
  this unit belongs in the EV26R columns.
- Alarm SMS go to all three SOS numbers (`SOSPERMIT` P2 = 1, the default), and
  the ignition alarm fires on any ACC change with SMS + GPRS after 10 s
  (`ACCALM` mode 1, trigger 0). The short `ACCALM,ON,1#` from B.1 kept
  P3 = 10 and P4 = 0.
- Two earlier queries sent at about 12:10 got no reply while the parked unit was
  asleep between heartbeats; the same queries answered at once at 12:14.
  Commands sent to a parked, sleeping unit can be lost: the Device Reply
  column shows which ones.

## Appendix C — Command reference (as currently assumed in code)

`SimAlertEventCatalog.cs:25-30` encodes this assumption, which the Jimi reply must confirm or correct:

| Catalog event | EV26R command | Reporting-method range assumed |
|---|---|---|
| `ignition_on` / `ignition_off` | `ACCALM` | 0 / 1 (SMS+GPRS only) |
| `geofence_enter` / `geofence_exit` | `FENCE` | 0 / 1 |
| `collision` | `COLLIDE` (§6.8; `SENALM` §6.1 is the *parked vibration* alarm) | 0 / 1 |
| `harsh_cornering` | `SWERVE` | 0 / 1 |
| `harsh_braking` / `harsh_acceleration` | `SPEEDCHECK` | 0 / 1 |
| `speed_exceeded` | `SPEED` | 0 / 1 |
| `power_cut` | `POWERALM` | 0 / 1 / 2 / 3 |
| `device_tamper` | `PULLALM` | 0 / 1 / 2 / 3 |
| `low_battery` | `BATALM` | 0 / 1 |
| `vehicle_movement` | `MOVING` | 0 / 1 / 2 / 3 |
| `sos` | `SOS` | 0 / 1 / 2 / 3 |

Source: EV26R Operational Commands Manual V1.0 (2025-05-21), as cited in `SimAlertEventCatalog.BuildJimiTechnicalInquiryEmail`. Confirm against current firmware before Phase 3 ships.

Correction (2026-12-21, from the manual text): `COLLIDE` accepts reporting modes 0 / 1 only, so collision cannot place a device Auto-Call on EV26R. The compiler now sends `COLLIDE` for collision on `jimi_vg03` / `jimi_ev26r`, clamps it to SMS, and keeps `SENALM` on GPRS-only while the towing alarm (`MOVING`) is wanted. Other GT06-family keys keep the old mapping until a device of that model is tested.
