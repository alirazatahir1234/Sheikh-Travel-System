import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { Subscription } from 'rxjs';
import {
  DeviceHealthSnapshot,
  DeviceTamperEvent,
  EmergencyContact,
  GuardianAiService,
  GuardianKpis,
  GuardianOverview,
  GuardianPackageTier,
  GuardianVehicleSummary,
  ImmobilizationCommand,
  NotificationDelivery,
  SecurityAlert,
  SecurityOperator,
  SecurityRule,
  TheftIncident,
} from './guardian-ai.service';
import { GuardianRealtimeService } from './guardian-realtime.service';

@Component({
  selector: 'app-guardian-ai-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="guardian-page">
      <header class="guardian-header">
        <div>
          <p class="eyebrow">
            SHEIKHGO GUARDIAN AI ·
            <span [class.live-ok]="hubConnected()" [class.live-poll]="!hubConnected()">
              {{ hubConnected() ? 'SIGNALR LIVE' : 'POLLING (30S)' }}
            </span>
          </p>
          <h1>Vehicle Security &amp; Anti-Theft Center</h1>
          <p class="subtitle">Detect Before Theft. Alert Instantly. Recover Intelligently.</p>
        </div>
        <button class="btn-refresh" (click)="loadAll()" [disabled]="loading()">
          {{ loading() ? 'Refreshing...' : 'Refresh Telemetry' }}
        </button>
      </header>

      @if (error()) {
        <div class="error-banner">{{ error() }}</div>
      }
      @if (notice()) {
        <div class="notice-banner">{{ notice() }}</div>
      }

      @if (overview(); as ov) {
        <section class="kpi-grid">
          <div class="kpi-card">
            <span class="kpi-label">Protected Vehicles</span>
            <strong class="kpi-value">{{ ov.totalProtectedVehicles }}</strong>
            <span class="kpi-meta">{{ ov.armedVehicles }} armed</span>
          </div>
          <div class="kpi-card">
            <span class="kpi-label">Online Devices</span>
            <strong class="kpi-value ok">{{ ov.onlineDevices }}</strong>
            <span class="kpi-meta">
              {{ ov.offlineDevices }} offline
              @if (kpis(); as k) { · {{ k.deviceAvailabilityPercent }}% uptime }
            </span>
          </div>
          <div class="kpi-card">
            <span class="kpi-label">Active Security Alerts</span>
            <strong class="kpi-value warn">{{ ov.activeSecurityAlerts }}</strong>
            <span class="kpi-meta">
              {{ ov.criticalAlerts }} critical
              @if (kpis(); as k) { · Avg ack {{ k.averageAcknowledgeMinutes }}m }
            </span>
          </div>
          <div class="kpi-card">
            <span class="kpi-label">Open Theft Incidents</span>
            <strong class="kpi-value danger">{{ incidents().length }}</strong>
            <span class="kpi-meta">
              {{ ov.tamperEvents24h }} tamper (24h)
              @if (kpis(); as k) { · {{ k.notificationSuccessRatePercent }}% alert delivery }
            </span>
          </div>
        </section>

        <nav class="tab-bar">
          <button [class.active]="tab() === 'vehicles'" (click)="selectTab('vehicles')">
            Fleet Security ({{ ov.vehicles.length }})
          </button>
          <button [class.active]="tab() === 'map'" (click)="selectTab('map')">
            Live Security Map ({{ mappedVehicles().length }})
          </button>
          <button [class.active]="tab() === 'alerts'" (click)="selectTab('alerts')">
            Security Alerts ({{ alerts().length }})
          </button>
          <button [class.active]="tab() === 'incidents'" (click)="selectTab('incidents')">
            Theft Incidents ({{ incidents().length }})
          </button>
          <button [class.active]="tab() === 'deliveries'" (click)="selectTab('deliveries')">
            Escalation Log ({{ deliveries().length }})
          </button>
          <button [class.active]="tab() === 'immobilization'" (click)="selectTab('immobilization')">
            Immobilization &amp; Health ({{ immobilizationCommands().length }})
          </button>
          <button [class.active]="tab() === 'tamper'" (click)="selectTab('tamper')">
            Tamper &amp; Power ({{ tamperEvents().length }})
          </button>
          <button [class.active]="tab() === 'rules'" (click)="selectTab('rules')">
            Security Rules ({{ rules().length }})
          </button>
          <button [class.active]="tab() === 'soc'" (click)="selectTab('soc')">
            SOC &amp; Plans ({{ operators().length }})
          </button>
        </nav>

        @if (tab() === 'vehicles') {
          <div class="card">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Vehicle</th>
                  <th>Tracker / IMEI</th>
                  <th>Connectivity</th>
                  <th>Security Status</th>
                  <th>Risk Score</th>
                  <th>Armed</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                @for (v of ov.vehicles; track v.vehicleId) {
                  <tr>
                    <td>
                      <div class="primary-cell">{{ v.vehicleName }}</div>
                      <div class="muted">{{ v.plateNumber }}</div>
                    </td>
                    <td>
                      <div>{{ v.trackerImei || 'No tracker' }}</div>
                      <div class="muted">{{ v.trackerModel || '—' }}</div>
                    </td>
                    <td>
                      <span class="pill" [class.pill-ok]="v.isOnline" [class.pill-muted]="!v.isOnline">
                        {{ v.isOnline ? 'Online' : 'Offline' }}
                      </span>
                    </td>
                    <td>
                      <span
                        class="pill"
                        [class.pill-ok]="v.securityStatus === 'Protected'"
                        [class.pill-warn]="v.securityStatus === 'Warning'"
                        [class.pill-danger]="v.securityStatus === 'Critical'">
                        {{ v.securityStatus }}
                      </span>
                    </td>
                    <td><span class="score">{{ v.lastRiskScore }}/100</span></td>
                    <td>
                      <button class="btn-arm" [class.armed]="v.isArmed" (click)="toggleArm(v)">
                        {{ v.isArmed ? 'Armed' : 'Disarmed' }}
                      </button>
                    </td>
                    <td class="actions-cell">
                      <button class="btn-sm" (click)="openContacts(v)">Contacts</button>
                      <button class="btn-stolen" (click)="reportStolen(v)">Report Stolen</button>
                      <button class="btn-sm" (click)="requestStop(v)">Safe Immobilize</button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>

          @if (selectedVehicle(); as sv) {
            <div class="card contacts-panel">
              <div class="panel-header">
                <div>
                  <h3>Emergency Contacts · {{ sv.vehicleName }} ({{ sv.plateNumber }})</h3>
                  <p class="muted">Notified automatically at Escalation Level 4 during Critical security events.</p>
                </div>
                <button class="btn-sm" (click)="selectedVehicle.set(null)">Close</button>
              </div>
              <div class="contact-form">
                <input type="text" placeholder="Contact name" [(ngModel)]="newContactName" />
                <input type="text" placeholder="Relationship (e.g. Owner)" [(ngModel)]="newContactRelation" />
                <input type="text" placeholder="Phone (+92...)" [(ngModel)]="newContactPhone" />
                <button class="btn-sm primary" (click)="saveContact()">Add Contact</button>
              </div>
              <table class="data-table">
                <thead>
                  <tr>
                    <th>Name</th>
                    <th>Relationship</th>
                    <th>Phone</th>
                    <th>Action</th>
                  </tr>
                </thead>
                <tbody>
                  @for (c of contacts(); track c.id) {
                    <tr>
                      <td class="primary-cell">{{ c.name }}</td>
                      <td>{{ c.relationship || '—' }}</td>
                      <td>{{ c.phoneNumber }}</td>
                      <td><button class="btn-sm" (click)="removeContact(c.id)">Remove</button></td>
                    </tr>
                  } @empty {
                    <tr><td colspan="4" class="empty">No emergency contacts added for this vehicle.</td></tr>
                  }
                </tbody>
              </table>
            </div>
          }
        }

        @if (tab() === 'map') {
          <div class="map-layout">
            <div class="card map-list">
              @for (v of mappedVehicles(); track v.vehicleId) {
                <button
                  class="map-item"
                  [class.active]="focusedMapVehicle()?.vehicleId === v.vehicleId"
                  (click)="focusOnVehicle(v)">
                  <div class="map-item-top">
                    <span class="primary-cell">{{ v.vehicleName }} ({{ v.plateNumber }})</span>
                    <span
                      class="pill"
                      [class.pill-ok]="v.securityStatus === 'Protected'"
                      [class.pill-warn]="v.securityStatus === 'Warning'"
                      [class.pill-danger]="v.securityStatus === 'Critical'">
                      {{ v.securityStatus }}
                    </span>
                  </div>
                  <div class="muted">
                    {{ v.latitude?.toFixed(5) }}, {{ v.longitude?.toFixed(5) }} ·
                    {{ v.speed ?? 0 }} km/h · Risk {{ v.lastRiskScore }}/100
                  </div>
                </button>
              } @empty {
                <p class="empty">No vehicles have GPS coordinates yet.</p>
              }
            </div>
            <div class="card map-frame-wrap">
              @if (mapEmbedUrl(); as url) {
                <iframe
                  class="map-frame"
                  [src]="url"
                  loading="lazy"
                  referrerpolicy="no-referrer-when-downgrade">
                </iframe>
              } @else {
                <div class="empty">Select a vehicle with GPS coordinates to inspect its live security position.</div>
              }
            </div>
          </div>
        }

        @if (tab() === 'alerts') {
          <div class="card">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Vehicle</th>
                  <th>Alert</th>
                  <th>Risk</th>
                  <th>Status</th>
                  <th>Created</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                @for (a of alerts(); track a.id) {
                  <tr>
                    <td>
                      <div class="primary-cell">{{ a.vehicleName }}</div>
                      <div class="muted">{{ a.plateNumber }}</div>
                    </td>
                    <td>
                      <div class="primary-cell">{{ a.title }}</div>
                      <div class="muted">{{ a.message }}</div>
                    </td>
                    <td>
                      <span
                        class="pill"
                        [class.pill-danger]="a.riskLevel === 'Critical'"
                        [class.pill-warn]="a.riskLevel === 'High' || a.riskLevel === 'Medium'">
                        {{ a.riskLevel }} ({{ a.riskScore }})
                      </span>
                    </td>
                    <td>{{ a.status }}</td>
                    <td class="muted">{{ a.createdAt | date:'short' }}</td>
                    <td class="actions-cell">
                      @if (a.status === 'Active') {
                        <button class="btn-sm" (click)="acknowledge(a.id)">Acknowledge</button>
                        <button class="btn-sm warn" (click)="escalate(a.id)">Escalate</button>
                      }
                      @if (a.status !== 'Resolved') {
                        <button class="btn-sm primary" (click)="resolve(a.id)">Resolve</button>
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr><td colspan="6" class="empty">No security alerts recorded yet.</td></tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (tab() === 'incidents') {
          <div class="card">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Incident #</th>
                  <th>Vehicle</th>
                  <th>Status</th>
                  <th>Assigned Operator</th>
                  <th>Last Known Location</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                @for (inc of incidents(); track inc.id) {
                  <tr>
                    <td>
                      <div class="primary-cell">{{ inc.incidentNumber }}</div>
                      <div class="muted">IMEI: {{ inc.deviceImei || '—' }}</div>
                    </td>
                    <td>
                      <div class="primary-cell">{{ inc.vehicleName }}</div>
                      <div class="muted">{{ inc.plateNumber }}</div>
                    </td>
                    <td>
                      <span
                        class="pill"
                        [class.pill-danger]="inc.status === 'Open'"
                        [class.pill-warn]="inc.status === 'Investigating' || inc.status === 'RecoveryInProgress'"
                        [class.pill-ok]="inc.status === 'Recovered' || inc.status === 'Closed'">
                        {{ inc.status }}
                      </span>
                    </td>
                    <td>{{ inc.assignedOperatorName || 'Unassigned' }}</td>
                    <td class="muted">
                      {{ inc.lastKnownAddress || (inc.lastKnownLatitude ? (inc.lastKnownLatitude + ', ' + inc.lastKnownLongitude) : 'Unavailable') }}
                    </td>
                    <td class="actions-cell">
                      @if (inc.liveShareToken) {
                        <a class="btn-sm" [href]="'/guardian-ai/share/' + inc.liveShareToken" target="_blank">Share Link</a>
                      }
                      @if (inc.status === 'Open') {
                        <button class="btn-sm" (click)="markIncident(inc.id, 'RecoveryInProgress')">Dispatch Recovery</button>
                      }
                      @if (inc.status !== 'Recovered' && inc.status !== 'Closed') {
                        <button class="btn-sm primary" (click)="markIncident(inc.id, 'Recovered')">Mark Recovered</button>
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr><td colspan="6" class="empty">No theft incidents reported.</td></tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (tab() === 'deliveries') {
          <div class="card">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Level</th>
                  <th>Channel</th>
                  <th>Recipient</th>
                  <th>Status</th>
                  <th>Attempts</th>
                  <th>Created</th>
                </tr>
              </thead>
              <tbody>
                @for (d of deliveries(); track d.id) {
                  <tr>
                    <td><span class="pill">Level {{ d.escalationLevel }}</span></td>
                    <td class="primary-cell">{{ d.channel }}</td>
                    <td>{{ d.recipient }}</td>
                    <td>{{ d.status }}</td>
                    <td>{{ d.attemptCount }}</td>
                    <td class="muted">{{ d.createdAt | date:'short' }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="6" class="empty">No escalation deliveries queued yet.</td></tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (tab() === 'immobilization') {
          <div class="card" style="margin-bottom: 16px;">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Vehicle</th>
                  <th>Command</th>
                  <th>Status</th>
                  <th>Stationary Check</th>
                  <th>Requested By</th>
                  <th>Requested At</th>
                </tr>
              </thead>
              <tbody>
                @for (c of immobilizationCommands(); track c.id) {
                  <tr>
                    <td>
                      <div class="primary-cell">{{ c.vehicleName }}</div>
                      <div class="muted">{{ c.plateNumber }}</div>
                    </td>
                    <td class="primary-cell">{{ c.commandType }}</td>
                    <td>
                      <span
                        class="pill"
                        [class.pill-danger]="c.status === 'BlockedMoving'"
                        [class.pill-ok]="c.status === 'Acknowledged' || c.status === 'Queued' || c.status === 'Sent'">
                        {{ c.status }}
                      </span>
                    </td>
                    <td class="muted">
                      {{ c.verifiedStationary ? 'Stationary' : 'Moving' }}
                      ({{ c.speedAtRequest ?? 0 }} km/h)
                    </td>
                    <td>{{ c.requestedBy }}</td>
                    <td class="muted">{{ c.requestedAt | date:'short' }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="6" class="empty">No immobilization commands recorded yet.</td></tr>
                }
              </tbody>
            </table>
          </div>

          <div class="card">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Vehicle</th>
                  <th>Online / GPS</th>
                  <th>Satellites / GSM</th>
                  <th>Power / Battery</th>
                  <th>Recorded</th>
                </tr>
              </thead>
              <tbody>
                @for (h of deviceHealth(); track h.id) {
                  <tr>
                    <td>
                      <div class="primary-cell">{{ h.vehicleName }}</div>
                      <div class="muted">{{ h.plateNumber }}</div>
                    </td>
                    <td>{{ h.isOnline ? 'Online' : 'Offline' }} · GPS {{ h.gpsSignalValid ? 'Valid' : 'Lost' }}</td>
                    <td class="muted">Sat: {{ h.satelliteCount ?? '—' }} · GSM: {{ h.gsmSignal ?? '—' }}</td>
                    <td class="muted">
                      Ext: {{ h.externalPowerConnected === false ? 'Disconnected' : 'OK' }} ·
                      Bat: {{ h.backupBatteryPercent ?? '—' }}%
                    </td>
                    <td class="muted">{{ h.recordedAt | date:'short' }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="5" class="empty">No device health snapshots recorded yet.</td></tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (tab() === 'tamper') {
          <div class="card">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Vehicle</th>
                  <th>Event Type</th>
                  <th>Severity</th>
                  <th>Details</th>
                  <th>Occurred</th>
                </tr>
              </thead>
              <tbody>
                @for (t of tamperEvents(); track t.id) {
                  <tr>
                    <td>
                      <div class="primary-cell">{{ t.vehicleName }}</div>
                      <div class="muted">{{ t.plateNumber }}</div>
                    </td>
                    <td>{{ t.tamperType }}</td>
                    <td><span class="pill pill-danger">{{ t.severity }}</span></td>
                    <td class="muted">{{ t.details || '—' }}</td>
                    <td class="muted">{{ t.occurredAt | date:'short' }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="5" class="empty">No tamper or power events recorded.</td></tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (tab() === 'rules') {
          <div class="card">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Rule</th>
                  <th>Event Type</th>
                  <th>Severity</th>
                  <th>Risk Points</th>
                  <th>Cooldown</th>
                  <th>Status</th>
                </tr>
              </thead>
              <tbody>
                @for (r of rules(); track r.id) {
                  <tr>
                    <td class="primary-cell">{{ r.name }}</td>
                    <td class="muted">{{ r.eventType }}</td>
                    <td><span class="pill">{{ r.severity }}</span></td>
                    <td>{{ r.riskPoints }}</td>
                    <td>{{ r.cooldownMinutes }} min</td>
                    <td>
                      <button class="btn-arm" [class.armed]="r.isEnabled" (click)="toggleRule(r)">
                        {{ r.isEnabled ? 'Enabled' : 'Disabled' }}
                      </button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (tab() === 'soc') {
          <div class="card contacts-panel" style="margin-top: 0; margin-bottom: 16px;">
            <div class="panel-header">
              <div>
                <h3>Security Operations Center (SOC) Operators</h3>
                <p class="muted">Manage on-duty security operators for theft response and recovery coordination.</p>
              </div>
            </div>
            <div class="contact-form">
              <input type="text" placeholder="Operator full name" [(ngModel)]="newOperatorName" />
              <input type="text" placeholder="Email" [(ngModel)]="newOperatorEmail" />
              <input type="text" placeholder="Phone (+92...)" [(ngModel)]="newOperatorPhone" />
              <button class="btn-sm primary" (click)="saveOperator()">Add Operator</button>
            </div>
            <table class="data-table">
              <thead>
                <tr>
                  <th>Operator</th>
                  <th>Contact</th>
                  <th>Active Incidents</th>
                  <th>Duty Status</th>
                </tr>
              </thead>
              <tbody>
                @for (op of operators(); track op.id) {
                  <tr>
                    <td class="primary-cell">{{ op.fullName }}</td>
                    <td class="muted">{{ op.phone || '—' }} · {{ op.email || '—' }}</td>
                    <td>{{ op.activeIncidentCount }}</td>
                    <td>
                      <button class="btn-arm" [class.armed]="op.isOnDuty" (click)="toggleOperatorDuty(op)">
                        {{ op.isOnDuty ? 'On Duty' : 'Off Duty' }}
                      </button>
                    </td>
                  </tr>
                } @empty {
                  <tr><td colspan="4" class="empty">No SOC operators registered yet.</td></tr>
                }
              </tbody>
            </table>
          </div>

          <section class="pkg-grid">
            @for (pkg of packages(); track pkg.key) {
              <div class="kpi-card">
                <span class="eyebrow">{{ pkg.name }}</span>
                <p class="muted" style="margin: 4px 0 8px;">{{ pkg.tagline }}</p>
                <div class="muted">
                  AI Risk: {{ pkg.includesAiRiskScoring ? 'Yes' : 'No' }} ·
                  WhatsApp/Voice: {{ pkg.includesWhatsAppAndVoiceEscalation ? 'Yes' : 'No' }} ·
                  SOC: {{ pkg.includesSecurityOperationsCenter ? 'Yes' : 'No' }} ·
                  Safe Immobilize: {{ pkg.includesSafeRemoteImmobilization ? 'Yes' : 'No' }}
                </div>
              </div>
            }
          </section>
        }
      }
    </div>
  `,
  styles: [`
    .guardian-page { padding: 24px; max-width: 1360px; margin: 0 auto; }
    .guardian-header { display: flex; justify-content: space-between; align-items: flex-end; gap: 16px; margin-bottom: 20px; flex-wrap: wrap; }
    .eyebrow { font-size: 11px; font-weight: 700; letter-spacing: 0.08em; color: #0f766e; margin: 0 0 4px; }
    .live-ok { color: #059669; }
    .live-poll { color: #d97706; }
    h1 { font-size: 24px; font-weight: 700; margin: 0; color: #0f172a; }
    .subtitle { margin: 4px 0 0; color: #64748b; font-size: 13px; }
    .btn-refresh { background: #0f172a; color: #fff; border: 0; border-radius: 8px; padding: 9px 16px; font-weight: 600; cursor: pointer; }
    .btn-refresh:disabled { opacity: 0.6; cursor: default; }
    .error-banner { background: #fef2f2; color: #b91c1c; border: 1px solid #fecaca; padding: 10px 14px; border-radius: 8px; margin-bottom: 16px; }
    .notice-banner { background: #ecfdf5; color: #065f46; border: 1px solid #a7f3d0; padding: 10px 14px; border-radius: 8px; margin-bottom: 16px; }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 14px; margin-bottom: 20px; }
    .pkg-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap: 14px; }
    .kpi-card { background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; padding: 16px; display: flex; flex-direction: column; gap: 4px; }
    .kpi-label { font-size: 12px; color: #64748b; font-weight: 600; }
    .kpi-value { font-size: 28px; font-weight: 700; color: #0f172a; }
    .kpi-value.ok { color: #059669; }
    .kpi-value.warn { color: #d97706; }
    .kpi-value.danger { color: #dc2626; }
    .kpi-meta { font-size: 12px; color: #94a3b8; }
    .tab-bar { display: flex; gap: 8px; margin-bottom: 14px; flex-wrap: wrap; }
    .tab-bar button { background: #f1f5f9; border: 0; border-radius: 8px; padding: 8px 14px; font-weight: 600; color: #475569; cursor: pointer; }
    .tab-bar button.active { background: #0f766e; color: #fff; }
    .card { background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; overflow-x: auto; }
    .map-layout { display: grid; grid-template-columns: 340px 1fr; gap: 14px; min-height: 460px; }
    @media (max-width: 900px) { .map-layout { grid-template-columns: 1fr; } }
    .map-list { padding: 10px; display: flex; flex-direction: column; gap: 8px; max-height: 520px; overflow-y: auto; }
    .map-item { text-align: left; border: 1px solid #e2e8f0; background: #fff; border-radius: 8px; padding: 10px; cursor: pointer; }
    .map-item.active { border-color: #0f766e; background: #f0fdfa; }
    .map-item-top { display: flex; justify-content: space-between; align-items: center; gap: 8px; margin-bottom: 4px; }
    .map-frame-wrap { overflow: hidden; display: flex; align-items: center; justify-content: center; }
    .map-frame { width: 100%; height: 100%; min-height: 460px; border: 0; }
    .contacts-panel { margin-top: 16px; padding: 16px; }
    .panel-header { display: flex; justify-content: space-between; align-items: center; margin-bottom: 12px; }
    .panel-header h3 { margin: 0; font-size: 16px; color: #0f172a; }
    .contact-form { display: flex; gap: 8px; margin-bottom: 12px; flex-wrap: wrap; }
    .contact-form input { border: 1px solid #cbd5e1; border-radius: 6px; padding: 6px 10px; font-size: 13px; }
    .data-table { width: 100%; border-collapse: collapse; font-size: 13px; }
    .data-table th { text-align: left; padding: 12px 14px; background: #f8fafc; color: #475569; font-weight: 600; border-bottom: 1px solid #e2e8f0; }
    .data-table td { padding: 12px 14px; border-bottom: 1px solid #f1f5f9; vertical-align: middle; }
    .primary-cell { font-weight: 600; color: #0f172a; }
    .muted { color: #64748b; font-size: 12px; }
    .pill { display: inline-block; padding: 3px 9px; border-radius: 999px; font-size: 11px; font-weight: 700; background: #f1f5f9; color: #475569; }
    .pill-ok { background: #dcfce7; color: #166534; }
    .pill-warn { background: #fef3c7; color: #92400e; }
    .pill-danger { background: #fee2e2; color: #991b1b; }
    .pill-muted { background: #e2e8f0; color: #475569; }
    .score { font-weight: 700; color: #0f172a; }
    .btn-arm { border: 1px solid #cbd5e1; background: #fff; color: #334155; border-radius: 6px; padding: 5px 10px; font-size: 12px; font-weight: 600; cursor: pointer; }
    .btn-arm.armed { background: #0f766e; border-color: #0f766e; color: #fff; }
    .btn-stolen { border: 1px solid #fca5a5; background: #fef2f2; color: #b91c1c; border-radius: 6px; padding: 5px 10px; font-size: 12px; font-weight: 700; cursor: pointer; }
    .actions-cell { display: flex; gap: 6px; flex-wrap: wrap; }
    .btn-sm { border: 1px solid #cbd5e1; background: #fff; border-radius: 6px; padding: 5px 10px; font-size: 12px; font-weight: 600; cursor: pointer; text-decoration: none; color: #0f172a; }
    .btn-sm.primary { background: #0f766e; border-color: #0f766e; color: #fff; }
    .btn-sm.warn { background: #fef3c7; border-color: #fcd34d; color: #92400e; }
    .empty { text-align: center; padding: 28px; color: #94a3b8; }
  `]
})
export class GuardianAiDashboardComponent implements OnInit, OnDestroy {
  private readonly guardian = inject(GuardianAiService);
  private readonly realtime = inject(GuardianRealtimeService);
  private readonly sanitizer = inject(DomSanitizer);

  private refreshTimer?: ReturnType<typeof setInterval>;
  private readonly subs = new Subscription();

  readonly loading = signal(false);
  readonly hubConnected = signal(false);
  readonly error = signal<string | null>(null);
  readonly notice = signal<string | null>(null);
  readonly tab = signal<'vehicles' | 'map' | 'alerts' | 'incidents' | 'deliveries' | 'immobilization' | 'tamper' | 'rules' | 'soc'>('vehicles');
  readonly overview = signal<GuardianOverview | null>(null);
  readonly kpis = signal<GuardianKpis | null>(null);
  readonly alerts = signal<SecurityAlert[]>([]);
  readonly incidents = signal<TheftIncident[]>([]);
  readonly deliveries = signal<NotificationDelivery[]>([]);
  readonly immobilizationCommands = signal<ImmobilizationCommand[]>([]);
  readonly deviceHealth = signal<DeviceHealthSnapshot[]>([]);
  readonly tamperEvents = signal<DeviceTamperEvent[]>([]);
  readonly rules = signal<SecurityRule[]>([]);
  readonly operators = signal<SecurityOperator[]>([]);
  readonly packages = signal<GuardianPackageTier[]>([]);
  readonly selectedVehicle = signal<GuardianVehicleSummary | null>(null);
  readonly focusedMapVehicle = signal<GuardianVehicleSummary | null>(null);
  readonly contacts = signal<EmergencyContact[]>([]);

  readonly mappedVehicles = computed(() =>
    (this.overview()?.vehicles ?? []).filter(v => v.latitude != null && v.longitude != null)
  );

  readonly mapEmbedUrl = computed<SafeResourceUrl | null>(() => {
    const v = this.focusedMapVehicle() ?? this.mappedVehicles()[0] ?? null;
    if (!v || v.latitude == null || v.longitude == null) return null;
    const url = `https://maps.google.com/maps?q=${v.latitude},${v.longitude}&z=15&output=embed`;
    return this.sanitizer.bypassSecurityTrustResourceUrl(url);
  });

  newContactName = '';
  newContactRelation = '';
  newContactPhone = '';
  newOperatorName = '';
  newOperatorEmail = '';
  newOperatorPhone = '';

  ngOnInit(): void {
    this.loadAll();
    this.refreshTimer = setInterval(() => this.loadAll(), 30000);

    this.subs.add(
      this.realtime.connectionState.subscribe((ok) => this.hubConnected.set(ok))
    );
    this.subs.add(
      this.realtime.events.subscribe((ev) => {
        if (ev.eventName === 'SocEscalationReceived') {
          this.notice.set(`Live SOC Escalation: ${String(ev.payload['message'] ?? 'Critical security event')}`);
        }
        this.loadAll();
      })
    );
    void this.realtime.connect();
  }

  ngOnDestroy(): void {
    if (this.refreshTimer) clearInterval(this.refreshTimer);
    this.subs.unsubscribe();
    void this.realtime.disconnect();
  }

  focusOnVehicle(v: GuardianVehicleSummary): void {
    this.focusedMapVehicle.set(v);
  }

  selectTab(next: 'vehicles' | 'map' | 'alerts' | 'incidents' | 'deliveries' | 'immobilization' | 'tamper' | 'rules' | 'soc'): void {
    this.tab.set(next);
    this.loadActiveTab(next);
  }

  loadAll(): void {
    this.loading.set(true);
    this.error.set(null);

    this.guardian.getOverview().subscribe({
      next: (ov) => {
        this.overview.set(ov);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(err?.error?.message || 'Failed to load Guardian AI security overview.');
        this.loading.set(false);
      }
    });

    this.guardian.getKpis().subscribe({
      next: (k) => this.kpis.set(k),
      error: () => this.error.set('Could not load Guardian AI KPIs.')
    });
    this.guardian.getIncidents().subscribe({
      next: (rows) => this.incidents.set(rows),
      error: () => this.error.set('Could not load theft incidents.')
    });

    this.loadActiveTab(this.tab());
  }

  private loadActiveTab(active: string): void {
    if (active === 'alerts') {
      this.guardian.getAlerts().subscribe({
        next: (rows) => this.alerts.set(rows),
        error: () => this.error.set('Could not load security alerts.')
      });
    } else if (active === 'deliveries') {
      this.guardian.getDeliveries().subscribe({
        next: (rows) => this.deliveries.set(rows),
        error: () => this.error.set('Could not load escalation deliveries.')
      });
    } else if (active === 'immobilization') {
      this.guardian.getImmobilizationCommands().subscribe({
        next: (rows) => this.immobilizationCommands.set(rows),
        error: () => this.error.set('Could not load immobilization commands.')
      });
      this.guardian.getDeviceHealth().subscribe({
        next: (rows) => this.deviceHealth.set(rows),
        error: () => this.error.set('Could not load device health history.')
      });
    } else if (active === 'tamper') {
      this.guardian.getTamperEvents().subscribe({
        next: (rows) => this.tamperEvents.set(rows),
        error: () => this.error.set('Could not load tamper events.')
      });
    } else if (active === 'rules') {
      this.guardian.getRules().subscribe({
        next: (rows) => this.rules.set(rows),
        error: () => this.error.set('Could not load security rules.')
      });
    } else if (active === 'soc') {
      this.guardian.getOperators().subscribe({
        next: (rows) => this.operators.set(rows),
        error: () => this.error.set('Could not load SOC operators.')
      });
      this.guardian.getPackages().subscribe({
        next: (rows) => this.packages.set(rows),
        error: () => this.error.set('Could not load Guardian packages.')
      });
    }
  }

  saveOperator(): void {
    if (!this.newOperatorName.trim()) return;
    this.guardian.addOperator({
      fullName: this.newOperatorName.trim(),
      email: this.newOperatorEmail.trim() || undefined,
      phone: this.newOperatorPhone.trim() || undefined,
      isOnDuty: true
    }).subscribe({
      next: () => {
        this.newOperatorName = '';
        this.newOperatorEmail = '';
        this.newOperatorPhone = '';
        this.loadAll();
      },
      error: () => this.error.set('Could not add SOC operator.')
    });
  }

  toggleOperatorDuty(op: SecurityOperator): void {
    this.guardian.setOperatorDuty(op.id, !op.isOnDuty).subscribe({
      next: () => this.loadAll(),
      error: () => this.error.set('Could not update operator duty status.')
    });
  }

  openContacts(v: GuardianVehicleSummary): void {
    this.selectedVehicle.set(v);
    this.guardian.getEmergencyContacts(v.vehicleId).subscribe({
      next: (rows) => this.contacts.set(rows),
      error: () => this.error.set('Could not load emergency contacts.')
    });
  }

  saveContact(): void {
    const v = this.selectedVehicle();
    if (!v || !this.newContactName.trim() || !this.newContactPhone.trim()) return;

    this.guardian.addEmergencyContact(v.vehicleId, {
      name: this.newContactName.trim(),
      relationship: this.newContactRelation.trim() || undefined,
      phoneNumber: this.newContactPhone.trim(),
      priorityOrder: this.contacts().length + 1
    }).subscribe({
      next: () => {
        this.newContactName = '';
        this.newContactRelation = '';
        this.newContactPhone = '';
        this.openContacts(v);
      },
      error: () => this.error.set('Could not add emergency contact.')
    });
  }

  removeContact(id: number): void {
    const v = this.selectedVehicle();
    this.guardian.deleteEmergencyContact(id).subscribe({
      next: () => { if (v) this.openContacts(v); },
      error: () => this.error.set('Could not delete emergency contact.')
    });
  }

  toggleRule(r: SecurityRule): void {
    this.guardian.updateRule(r.id, {
      riskPoints: r.riskPoints,
      cooldownMinutes: r.cooldownMinutes,
      isEnabled: !r.isEnabled
    }).subscribe({
      next: () => this.loadAll(),
      error: () => this.error.set('Could not update security rule.')
    });
  }

  toggleArm(v: GuardianVehicleSummary): void {
    this.guardian.getVehicleProfile(v.vehicleId).subscribe({
      next: (profile) => {
        this.guardian.updateVehicleProfile(v.vehicleId, {
          isArmed: !profile.isArmed,
          armMode: profile.armMode || 'Manual',
          authorizedStartHour: profile.authorizedStartHour ?? null,
          authorizedEndHour: profile.authorizedEndHour ?? null,
          alertOnUnauthorizedIgnition: profile.alertOnUnauthorizedIgnition,
          alertOnUnauthorizedMovement: profile.alertOnUnauthorizedMovement,
          alertOnPowerCut: profile.alertOnPowerCut,
          alertOnGeofenceExit: profile.alertOnGeofenceExit,
          alertOnOffline: profile.alertOnOffline,
          alertOnTamper: profile.alertOnTamper,
        }).subscribe({
          next: () => this.loadAll(),
          error: () => this.error.set('Could not update vehicle arming state.')
        });
      },
      error: () => this.error.set('Could not load vehicle security profile.')
    });
  }

  reportStolen(v: GuardianVehicleSummary): void {
    const ok = window.confirm(
      `Open an emergency theft incident for ${v.vehicleName} (${v.plateNumber})?\n` +
      `SOC and emergency contacts will be notified. Coordinate with law enforcement rather than pursuing personally.`
    );
    if (!ok) return;

    this.guardian.reportVehicleStolen({ vehicleId: v.vehicleId }).subscribe({
      next: (inc) => {
        this.notice.set(`Theft incident ${inc.incidentNumber} opened for ${v.plateNumber}.`);
        this.selectTab('incidents');
        this.loadAll();
      },
      error: () => this.error.set('Could not report vehicle stolen.')
    });
  }

  requestStop(v: GuardianVehicleSummary): void {
    const ok = window.confirm(
      `Request safe remote engine immobilization for ${v.vehicleName} (${v.plateNumber})?\n` +
      `The command will be blocked automatically if the vehicle is moving or lacks a fresh stationary GPS fix.`
    );
    if (!ok) return;

    this.guardian.requestImmobilization({
      vehicleId: v.vehicleId,
      commandType: 'engineStop',
      reason: 'Guardian AI safe immobilization request'
    }).subscribe({
      next: (cmd) => {
        if (cmd.status === 'BlockedMoving' || cmd.status === 'BlockedUnverified') {
          this.error.set(cmd.rejectionReason || 'Safety block: stationary status could not be verified.');
        } else {
          this.notice.set(`Immobilization command #${cmd.id} queued for ${v.plateNumber}.`);
        }
        this.selectTab('immobilization');
        this.loadAll();
      },
      error: () => this.error.set('Immobilization requires Super Admin authorization (Guardian.Immobilize).')
    });
  }

  markIncident(id: number, status: string): void {
    this.guardian.updateIncident(id, { status }).subscribe({
      next: () => this.loadAll(),
      error: () => this.error.set('Could not update theft incident status.')
    });
  }

  acknowledge(id: number): void {
    this.guardian.acknowledgeAlert(id).subscribe({
      next: () => this.loadAll(),
      error: () => this.error.set('Could not acknowledge alert.')
    });
  }

  escalate(id: number): void {
    this.guardian.escalateAlert(id, 5).subscribe({
      next: (steps) => {
        this.notice.set(`Escalated alert #${id} across ${steps.length} delivery step(s).`);
        this.loadAll();
      },
      error: () => this.error.set('Could not escalate alert.')
    });
  }

  resolve(id: number): void {
    this.guardian.resolveAlert(id).subscribe({
      next: () => this.loadAll(),
      error: () => this.error.set('Could not resolve alert.')
    });
  }
}
