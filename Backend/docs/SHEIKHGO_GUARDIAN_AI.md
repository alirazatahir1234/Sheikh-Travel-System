# SHEIKHGO GUARDIAN AI
## Intelligent Vehicle Security, Anti-Theft & Recovery Platform

**Product:** SheikhGo Fleet  
**Module:** SheikhGo Guardian AI  
**Category:** AI-Powered Vehicle Security & Theft Prevention  
**Target Stack (Aligned with Sheikh-Travel-System):** .NET 10, Angular, Traccar, SQL Server, SignalR, AI & IoT (with optional RabbitMQ/Service Bus event distribution in Phase 2+)

---

## 1. Executive Summary

SheikhGo Guardian AI is an intelligent vehicle security and anti-theft platform designed to prevent vehicle theft, detect suspicious activities, notify vehicle owners in real time, and assist in vehicle recovery.

Unlike traditional GPS tracking applications that primarily provide vehicle location and movement information, SheikhGo Guardian AI focuses on proactive vehicle protection.

The platform continuously monitors vehicle behavior, GPS signals, ignition status, power supply, movement patterns, device tampering, and other security events. Using an intelligent event detection engine, the system identifies suspicious activities and calculates vehicle security risk levels.

When suspicious activity is detected, the system automatically notifies the vehicle owner through multiple communication channels:
- Mobile Push Notifications (Firebase FCM)
- SMS Alerts
- WhatsApp Notifications (WhatsApp Cloud API)
- Automated Voice Calls
- Emergency Contact Notifications
- SheikhGo Security Operations Dashboard (SignalR)

---

## 2. Product Vision

**"Detect Before Theft. Alert Instantly. Recover Intelligently."**

Core pillars:
1. Proactive Theft Detection
2. AI-Powered Security Risk Assessment
3. Real-Time Vehicle Monitoring
4. Intelligent Alerting and Automated Calling
5. GPS Signal and Device Tampering Detection
6. Emergency Theft Reporting
7. Vehicle Recovery Assistance
8. Centralized Security Operations Management

---

## 3. Core Features & Functional Requirements

### 3.1 Intelligent Theft Detection Engine

| Event | System Action |
|---|---|
| Unauthorized Ignition ON | Generate an immediate security alert |
| Unauthorized Vehicle Movement | Trigger suspicious movement notification |
| Vehicle Leaving Geofence | Generate geofence violation alert |
| Unexpected Night Movement | Trigger an after-hours security warning |
| Main Power Disconnection | Generate power interruption alert |
| GPS Signal Loss | Generate GPS signal-loss notification |
| Cellular Connection Loss | Detect communication interruption |
| Device Tampering | Trigger a tampering alert |
| Unexpected Vehicle Towing | Detect suspicious towing activity |
| Backup Battery Low | Notify the vehicle owner |
| Unusual Location Changes | Flag potentially suspicious GPS activity |

Detection capabilities depend on the GPS tracker's hardware, supported protocol, available sensors, and connectivity.

### 3.2 AI-Powered Theft Risk Assessment

| Risk Score | Classification | Action |
|---|---|---|
| 0–30 | Low Risk | Normal monitoring |
| 31–60 | Medium Risk | Notify vehicle owner |
| 61–80 | High Risk | Push notification, SMS, and verification |
| 81–100 | Critical Risk | Emergency escalation and automated calling |

Risk scores are configurable indicators of suspicious activity, starting with configurable rules and event correlation before introducing ML models trained on verified incident data.

### 3.3 Multi-Channel Alerting & Escalation Workflow

- **Level 1:** Instant mobile push notification (FCM)
- **Level 2:** SMS and WhatsApp notifications
- **Level 3:** Automated voice call (interactive DTMF: `1` = authorized, `2` = report emergency)
- **Level 4:** Notify registered emergency contacts if the owner does not respond
- **Level 5:** Create an emergency incident in the SheikhGo Security Operations Center

All automated calls and notifications must respect customer consent, communication regulations, and configurable contact preferences.

---

## 4. Advanced Anti-Theft Protection

- **GPS Signal Loss Detection:** Identify prolonged GPS loss, record last known location, compare with other suspicious events, and maintain communication history.
- **Cellular Network Disconnection Detection:** Track unexpected Traccar disconnections, last communication timestamp, and distinguish network outages vs. power loss vs. suspected interference.
- **Power Disconnection Detection:** Monitor external power supply, internal backup battery, low battery, and power restoration events.
- **Device Tampering Detection:** Hardware-supported enclosure opening, antenna interference, unexpected removal, and sensor-triggered tamper events.
- **GPS Spoofing & Jamming Anomaly Detection:** Unexpected location jumps, impossible travel speeds, GPS vs. network inconsistencies, and telemetry gaps.

---

## 5. Vehicle Theft Emergency & Recovery Mode

Prominent **REPORT VEHICLE STOLEN** action in the mobile app:
1. Create an emergency theft incident (`TheftIncidents`)
2. Record reporting customer identity and last known GPS location
3. Enable high-frequency location monitoring where supported
4. Maintain detailed location history (`IncidentLocations`)
5. Notify SheikhGo Security Operations Center and authorized emergency contacts
6. Generate a secure live-location sharing link
7. Maintain an immutable incident timeline and audit trail for police coordination

---

## 6. Safe Remote Vehicle Immobilization

- Never shut down an engine while the vehicle is moving (require verified stationary status).
- Require explicit owner authorization, compatible hardware, and qualified installation.
- Maintain full command audit history (`ImmobilizationCommands`) and device acknowledgment tracking.

---

## 7. Database Design

| Table | Purpose |
|---|---|
| `VehicleSecurityProfiles` | Vehicle security configurations & armed schedules |
| `SecurityRules` | Configurable per-tenant / per-vehicle security rules |
| `SecurityEvents` | Raw normalized security events from Traccar |
| `SecurityRiskAssessments` | Risk scoring history (0–100) & correlated factors |
| `SecurityAlerts` | Generated security alerts & acknowledgment state |
| `NotificationDeliveries` | Multi-channel delivery, retry & escalation records |
| `EmergencyContacts` | Registered emergency contacts per vehicle/customer |
| `TheftIncidents` | Theft incident records & police coordination details |
| `IncidentLocations` | High-frequency incident GPS history |
| `SecurityOperators` | Security Operations Center team members |
| `DeviceHealthHistory` | GPS device health, battery, signal & power history |
| `DeviceTamperEvents` | Tampering & power-cut records |
| `ImmobilizationCommands` | Authorized remote cutoff command audit history |
| `SecurityAuditLogs` | Immutable security & operator audit trail |

---

## 8. Existing Codebase Mapping (`Sheikh-Travel-System`)

### Already Implemented (Reuse & Extend)
- **Traccar Ingestion & Telemetry:** `GpsTrackingController`, `GpsTelemetryNormalizer`, `TraccarAlertEventMapper`, `GpsOfflineDetectionHostedService`, `GpsFleetHealthController`
- **Alerts & Geofences:** `SmartAlert`, `AlertModuleCatalog`, `PlatformGpsAlertsController`, `GpsTrackingController.Geofences.cs`, ignition/SMS/harsh-braking dispatchers
- **Remote Immobilization Safety:** `GpsTrackingController.CommandCenter.cs`, `GpsCommandSafetyRules`, `GpsCommandPolicy`, `GpsCommandRetryHostedService`, `GpsGt06CommandMapTests`
- **Messaging & Real-Time:** `WhatsAppCloudApiService`, SMS gateway services, SignalR hubs

### Phase 1 Implementation Plan (Core Security Foundation)
1. **Database & Domain Layer:** Add SQL migration and Domain entities for `VehicleSecurityProfiles`, `SecurityRules`, `SecurityEvents`, `SecurityAlerts`, and `DeviceTamperEvents` with tenant isolation (`TenantId`) and indexes.
2. **Event Normalization & Correlation:** Extend `TraccarAlertEventMapper` + `GpsOfflineDetectionHostedService` to emit `SecurityEvents` for unauthorized ignition ON, unexpected night/geofence movement, main power disconnection, offline/signal loss, and basic tamper events.
3. **Rule Evaluator & Risk Scoring (v1):** Implement a deterministic rule evaluator (`0–100` risk score) in `SheikhTravelSystem.Application` backed by `VehicleSecurityProfiles` and `SecurityRules`.
4. **Notification Dispatch:** Route Phase 1 alerts through existing FCM push and SMS dispatchers with delivery tracking.
5. **Security Dashboard (Angular + SignalR):** Add a Guardian AI Security Overview & Active Security Alerts view showing Protected / Warning / Critical status, online/offline health, and alert acknowledgment.
6. **Hardware Validation:** Verify exact Traccar attributes emitted by deployed JIMI models (`jimi_vg03`, `jimi_gt06`, etc.) for `powerCut`, `tampering`, `lowBattery`, and `ignition` before enabling alerts in production.
