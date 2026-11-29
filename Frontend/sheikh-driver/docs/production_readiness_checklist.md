# SheikhGo Tracking Production Readiness Checklist

## Sprint 1 Stabilization

- [ ] Accept / Arrived / Onboard / Complete / Reject verified on iOS
- [ ] Accept / Arrived / Onboard / Complete / Reject verified on Android
- [ ] Continue Trip opens destination in Google / Apple / Waze
- [ ] Booking-only trip converts to operational trip on first action
- [ ] Offline trip actions replay after reconnect
- [ ] GPS background queue drains to `/driver-app/location/batch`

## Sprint 2 Payments

- [ ] `GET /driver-app/trips/{id}/payment-summary` returns due/pending state
- [ ] `POST /driver-app/trips/{id}/collect-payment` creates payment in ERP
- [ ] Collect screen validates non-cash reference number
- [ ] Skip leaves pending balance for finance follow-up
- [ ] Offline payment queue sync works after reconnect

## Sprint 3 Operations

- [ ] Timeline shows payment collected events
- [ ] Timeline shows trip lifecycle milestones
- [ ] Driver can set status: Online/Busy/Break/Unavailable
- [ ] Dashboard reflects status immediately after update

## Sprint 5/6 Hardening & Release

- [ ] Device integrity checks pass in Security screen
- [ ] Maps keys restricted by package/bundle id
- [ ] Background GPS battery test passed (2-hour run)
- [ ] Push notifications verified foreground/background
- [ ] Android internal + closed tracks passed
- [ ] iOS TestFlight + App Review artifacts ready

## Mobile audit follow-ups (Nov 2026)

### TLS certificate pinning (CERT_PIN_*)
- Pinning is applied to the main API client and the Workmanager isolate client
  (`applyTransportSecurity` in `lib/core/api/dio_client.dart`). SignalR
  WebSockets are not pinned (the `signalr_netcore` transport has no hook).
- Pins are SHA-256 of the **leaf** certificate. The API uses Let's Encrypt
  (~60-day renewals), so a single leaf pin locks every installed app out at
  renewal. Before enabling:
  1. Move the API to `api.sheikhgo.com` with a certificate whose key you reuse
     across renewals (`certbot --reuse-key`), or a longer-lived certificate.
  2. Ship at least two pins: current + next (`CERT_PIN_1`, `CERT_PIN_2`).
  3. Get a fingerprint: `openssl s_client -connect api.sheikhgo.com:443 </dev/null | openssl x509 -outform der | openssl dgst -sha256`
- Until then leave `CERT_PIN_*` unset (pinning stays off).

### Release builds
- `scripts/build_prod.sh` now builds with `--obfuscate --split-debug-info`.
  Upload `build/symbols/<version>` to Crashlytics for each release.
- Set `SUPPORT_PHONE` so the SOS screen can offer "Call dispatch" when the
  SOS request cannot reach the server.

### Local data on shared phones
- Sign-out deletes the offline outbox, trip cache and GPS backlog (with a
  warning when items are unsynced). A different account signing in on the
  same phone also triggers the wipe. Outbox items carry the owner's user and
  tenant id and are never sent under another account.

### Arabic
- Hidden behind `--dart-define=ENABLE_ARABIC=true` until all screens use
  `AppLocalizations` (about 400 hard-coded English strings remain).
