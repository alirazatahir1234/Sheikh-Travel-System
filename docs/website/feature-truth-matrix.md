# SheikhGo website — feature truth matrix

Source of truth for every product claim on the public website (redesign branch
`feat/website-two-division-redesign`). Copy may only describe a feature at the status listed here.

Method (2026-11-23): code presence in Backend / ERP (`sheikhgo-erp`, excluding the website module) /
Driver app (`sheikh-driver`), plus a scan of service registrations for stub / mock / simulator
implementations. This proves the code exists and is wired; it does **not** prove the feature is
switched on or configured in production. Column "Prod check" lists what Ali must confirm.

Status legend:
- **Implemented** — backend + UI path exist, no stub registered.
- **Implemented — needs provider** — works only when an external provider/key is configured.
- **Not production-ready** — a stub or simulator is registered; must not be advertised as live.
- **Unverifiable claim** — a business promise code cannot prove; needs Ali's written confirmation.

## Fleet Intelligence (SheikhGo Nexus)

| Feature (as advertised today) | Status | Evidence | Prod check |
|---|---|---|---|
| Live GPS tracking, live map | Implemented | Traccar sync + GPS ingest, ERP GPS module, driver app | — |
| Geofencing | Implemented | `Geofence*` across backend, ERP, driver app | — |
| Trip history / playback | Implemented | `Playback`/`Replay` across backend, ERP, driver app | — |
| GPS alerts | Implemented | GPS alert writer, ERP alerts | — |
| Fuel management | Implemented | `FuelLog*` backend + ERP | — |
| Maintenance management | Implemented | `MaintenanceOrder*` backend + ERP | — |
| Predictive maintenance | Implemented — AI forecast | `GetMaintenanceRiskForecastTool`, `IAiPredictionService` | Describe as "AI-assisted maintenance forecast", not guaranteed prediction |
| Insurance & document expiry tracker | Implemented | `ComplianceDocuments`, expiry checks, ERP | — |
| Driver performance scoring | Implemented | `DriverPerformance*` backend, ERP, driver app | — |
| Driver ratings / trip feedback | Implemented | `DriverRating`/`TripFeedback`, public `/rate/:token` | — |
| Accident risk scores | Implemented | `AccidentRiskRepository`, ERP | — |
| Driving / fuel anomaly detection | Implemented | `FleetAnomalyEvaluator`, `FleetEvAnomalyRepository` | — |
| Electric vehicle fleet | Implemented | EV fields, charging/battery, anomaly repo | — |
| Shareable client tracking links | Implemented | share-token tracking backend + ERP | — |
| Smart trip assignment with explanation | Implemented | `TripAssignmentScorer` (weighted factors) | — |
| Real-time traffic on routes | Implemented — needs provider | Google Routes traffic-aware ETA in `TripAssignmentScorer` | Google Routes key active in prod? |
| Driver verification (live provider checks) | Implemented — needs provider | `DriverVerificationOrchestrator` → NADRA (Verisys / e-Sahulat), UAE KYC | NADRA / UAE KYC contracts + keys active? |
| Fatigue detection with acknowledgment | Implemented | backend, ERP, driver app | — |
| Multilingual voice commands (driver app) | Implemented | `DriverVoiceIntentParser`, `speech_to_text`, voice screen | Languages actually supported? |
| Offline mode with idempotent sync | Implemented | driver app offline queue + backend idempotency | — |
| Fleet AI assistant ("answers from your data") | Implemented — needs provider | AI tools registered in Infrastructure; ERP + driver chat | LLM key active in prod? |
| WhatsApp notifications | Implemented — needs provider | `WhatsApp*` backend + ERP | WhatsApp Business provider active? |
| Trip invoices emailed to clients | Implemented — needs provider | invoice email backend + ERP | SMTP / email provider active? |
| Auto-renewing subscriptions | Implemented | `AutoRenew` backend + ERP | — |
| Vehicle rental management | Implemented | `RentalBooking`/`RentalRate` backend + ERP | — |
| Road speed limits add-on | Implemented | `SpeedLimit`/`RoadSpeed` backend | — |
| **Driver wallet cash-out / payouts** | **Not production-ready** | `StubDriverCashOutDisbursementService` registered | Do not advertise payouts until a real disbursement provider exists |

## GPS hardware & protocols

| Claim | Status | Evidence |
|---|---|---|
| Traccar GPS server integration | Implemented | Traccar sync jobs, device provisioning |
| Teltonika, Queclink, Jimi IoT, Concox devices | Implemented via Traccar | device/command handling references in backend |
| Direct TCP / MQTT / HTTP / Bluetooth / Serial device transport | **Not production-ready** | `StubGpsTransportProvider("Tcp"/"Mqtt"/"Http"/"Bluetooth"/"Serial")` |
| SignalR real-time updates | Implemented | SignalR in backend stack |

Website wording: "device integration through Traccar (Teltonika, Queclink, Jimi IoT, Concox)".
Do not advertise MQTT or direct TCP ingest.

## Unverifiable business claims currently on the site

| Claim | Where | Action |
|---|---|---|
| "Dedicated account manager & 99.9% SLA" | Pricing → Enterprise | Remove unless Ali confirms in writing |
| Competitor names "GoTrack", "Sky Track" and their prices | Pricing notes | Remove (comparative claims about named competitors) |
| Fixed prices PKR 8,000–10,000 / USD 20 per vehicle / 15% annual discount | Pricing | Keep only if Ali confirms current price list |
| 2% driver payout fee | Home → driver payments | Remove with payouts (stub) |

## Software Consulting & Development division

No product claims — services only. Portfolio items need Ali's confirmation of what may be named.
Shopify: no integration in this codebase; list as a delivery service only if Ali delivers it to clients.
