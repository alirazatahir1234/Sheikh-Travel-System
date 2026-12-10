import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import {
  DeviceHealthSnapshot,
  DeviceTamperEvent,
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
  UnknownAlarmLog,
} from './guardian-ai.service';
import { GuardianIncidentDetailComponent } from './guardian-incident-detail.component';
import { GuardianLiveMapComponent } from './guardian-live-map.component';
import { GuardianRealtimeService } from './guardian-realtime.service';
import { GuardianRuleEditorComponent } from './guardian-rule-editor.component';
import { GuardianVehicleProfileDrawerComponent } from './guardian-vehicle-profile-drawer.component';

type GuardianTab =
  | 'vehicles'
  | 'map'
  | 'alerts'
  | 'incidents'
  | 'deliveries'
  | 'immobilization'
  | 'tamper'
  | 'rules'
  | 'soc';

@Component({
  selector: 'app-guardian-ai-dashboard',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    GuardianLiveMapComponent,
    GuardianVehicleProfileDrawerComponent,
    GuardianIncidentDetailComponent,
    GuardianRuleEditorComponent,
  ],
  template: `
    <div class="guardian-page">
      <header class="guardian-header">
        <div>
          <p class="eyebrow">
            SHEIKHGO GUARDIAN AI ·
            <span [class.live-ok]="hubConnected()" [class.live-poll]="!hubConnected()">
              {{ hubConnected() ? 'SIGNALR LIVE (POLLING PAUSED)' : 'POLLING (30S)' }}
            </span>
            @if (activeTier(); as tier) {
              · <span class="tier-badge">{{ tier.name }}</span>
            }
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
            <strong class="kpi-value danger">{{ ov.openTheftIncidents }}</strong>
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
            Theft Incidents ({{ ov.openTheftIncidents }})
          </button>
          <button [class.active]="tab() === 'deliveries'" (click)="selectTab('deliveries')">
            Escalation Log ({{ deliveries().length }})
          </button>
          <button [class.active]="tab() === 'immobilization'" (click)="selectTab('immobilization')">
            Immobilization &amp; Health ({{ immobilizationCommands().length }})
          </button>
          <button [class.active]="tab() === 'tamper'" (click)="selectTab('tamper')">
            Tamper &amp; Hardware ({{ tamperEvents().length }})
          </button>
          <button [class.active]="tab() === 'rules'" (click)="selectTab('rules')">
            Security Rules ({{ rules().length }})
          </button>
          <button [class.active]="tab() === 'soc'" (click)="selectTab('soc')">
            SOC &amp; Plans ({{ operators().length }})
          </button>
        </nav>

        @if (tab() === 'vehicles') {
          <div class="card auto-arm-bar">
            <label class="switch">
              <input type="checkbox"
                     [checked]="autoArmEnabled()"
                     (change)="toggleAutoArmEnabled($any($event.target).checked)" />
              <span>Automatic arming for this company</span>
            </label>
            <label class="delay-label">
              Default delay
              <input type="number" min="1" max="240" class="delay-input"
                     [value]="autoArmDefaultDelay()"
                     (change)="setDefaultDelay($any($event.target).valueAsNumber)" /> min
            </label>
            <span class="auto-arm-hint">
              When on, each Auto-mode vehicle arms after ignition off and disarms when the assigned driver starts it.
            </span>
          </div>

          <div class="card">
            <table class="data-table">
              <thead>
                <tr>
                  @if (showCompanyColumn()) { <th>Company</th> }
                  <th>Vehicle</th>
                  <th>Tracker / Freshness</th>
                  <th>Security Status</th>
                  <th>Risk Score</th>
                  <th>Arming</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                @for (v of ov.vehicles; track v.vehicleId) {
                  <tr>
                    @if (showCompanyColumn()) {
                      <td class="muted">{{ v.companyName || ('Tenant #' + v.tenantId) }}</td>
                    }
                    <td>
                      <div class="primary-cell">{{ v.vehicleName }}</div>
                      <div class="muted">{{ v.plateNumber }}</div>
                    </td>
                    <td>
                      <div>{{ v.trackerImei || 'No tracker' }}</div>
                      <div class="muted">
                        <span class="pill" [class.pill-ok]="v.isOnline" [class.pill-muted]="!v.isOnline">
                          {{ v.isOnline ? 'Online' : 'Offline' }}
                        </span>
                        · {{ freshnessBadge(v.lastSeenAt) }}
                      </div>
                    </td>
                    <td>
                      <span
                        class="pill"
                        [class.pill-ok]="v.isOnline && v.securityStatus === 'Protected'"
                        [class.pill-warn]="v.securityStatus === 'Warning'"
                        [class.pill-danger]="v.securityStatus === 'Critical'"
                        [class.pill-muted]="!v.isOnline">
                        {{ v.isOnline ? v.securityStatus : 'Unmonitored (Offline)' }}
                      </span>
                    </td>
                    <td><span class="score">{{ v.lastRiskScore }}/100</span></td>
                    <td>
                      <div class="arming-cell">
                        <div class="seg" role="group" aria-label="Arming mode">
                          <button type="button" class="seg-btn"
                                  [class.active]="v.armingMode === 'Automatic'"
                                  [disabled]="!autoArmEnabled() && v.armingMode !== 'Automatic'"
                                  (click)="setArmingMode(v, 'Automatic')">Auto</button>
                          <button type="button" class="seg-btn"
                                  [class.active]="v.armingMode === 'ManualArmed'"
                                  (click)="setArmingMode(v, 'ManualArmed')">Armed</button>
                          <button type="button" class="seg-btn"
                                  [class.active]="v.armingMode === 'ManualDisarmed'"
                                  (click)="setArmingMode(v, 'ManualDisarmed')">Disarmed</button>
                        </div>
                        @if (v.armingMode === 'Automatic' && v.autoArmAt) {
                          <span class="auto-arm-countdown">arming at {{ v.autoArmAt | date:'HH:mm' }}</span>
                        }
                      </div>
                    </td>
                    <td class="actions-cell">
                      <button class="btn-sm" (click)="selectedVehicle.set(v)">Profile &amp; Contacts</button>
                      <button class="btn-stolen" (click)="reportStolen(v)">Report Stolen</button>
                      <button class="btn-sm" (click)="requestStop(v)">Safe Immobilize</button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>

          <app-guardian-vehicle-profile-drawer
            [vehicle]="selectedVehicle()"
            (closed)="selectedVehicle.set(null)"
            (saved)="loadAll()">
          </app-guardian-vehicle-profile-drawer>
        }

        @if (tab() === 'map') {
          <app-guardian-live-map [vehicles]="mappedVehicles()"></app-guardian-live-map>
        }

        @if (tab() === 'alerts') {
          <div class="card">
            <table class="data-table">
              <thead>
                <tr>
                  @if (showCompanyColumn()) { <th>Company</th> }
                  <th>Vehicle</th>
                  <th>Alert Case</th>
                  <th>Risk</th>
                  <th>Status</th>
                  <th>Updated</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                @for (a of alerts(); track a.id) {
                  <tr>
                    @if (showCompanyColumn()) {
                      <td class="muted">{{ a.companyName || ('Tenant #' + a.tenantId) }}</td>
                    }
                    <td>
                      <div class="primary-cell">{{ a.vehicleName }}</div>
                      <div class="muted">{{ a.plateNumber }}</div>
                    </td>
                    <td>
                      <div class="primary-cell">
                        {{ a.title }}
                        @if ((a.eventCount ?? 1) > 1) {
                          <span class="pill">{{ a.eventCount }} events</span>
                        }
                      </div>
                      <div class="muted">{{ a.message }}</div>
                    </td>
                    <td>
                      <span class="pill"
                            [class.pill-danger]="a.riskLevel === 'Critical'"
                            [class.pill-warn]="a.riskLevel === 'High' || a.riskLevel === 'Medium'">
                        {{ a.riskLevel }} ({{ a.riskScore }})
                      </span>
                    </td>
                    <td>{{ a.status }}</td>
                    <td class="muted">{{ (a.lastEventAt || a.createdAt) | date:'short' }}</td>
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
                  <tr><td colspan="7" class="empty">No security alerts recorded yet.</td></tr>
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
                  @if (showCompanyColumn()) { <th>Company</th> }
                  <th>Incident #</th>
                  <th>Vehicle</th>
                  <th>Status</th>
                  <th>Assigned Operator</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                @for (inc of incidents(); track inc.id) {
                  <tr>
                    @if (showCompanyColumn()) {
                      <td class="muted">{{ inc.companyName || ('Tenant #' + inc.tenantId) }}</td>
                    }
                    <td class="primary-cell">{{ inc.incidentNumber }}</td>
                    <td>
                      <div class="primary-cell">{{ inc.vehicleName }}</div>
                      <div class="muted">{{ inc.plateNumber }}</div>
                    </td>
                    <td>
                      <span class="pill"
                            [class.pill-danger]="inc.status === 'Open'"
                            [class.pill-warn]="inc.status === 'Investigating' || inc.status === 'RecoveryInProgress'"
                            [class.pill-ok]="inc.status === 'Recovered' || inc.status === 'Closed'">
                        {{ inc.status }}
                      </span>
                    </td>
                    <td>{{ inc.assignedOperatorName || 'Unassigned' }}</td>
                    <td class="actions-cell">
                      <button class="btn-sm primary" (click)="selectedIncident.set(inc)">Workspace &amp; Report</button>
                      @if (inc.liveShareToken) {
                        <a class="btn-sm" [href]="'/guardian-ai/share/' + inc.liveShareToken" target="_blank">Share Link</a>
                      }
                      @if (inc.status === 'Open') {
                        <button class="btn-sm" (click)="markIncident(inc.id, 'RecoveryInProgress')">Dispatch Recovery</button>
                      }
                      @if (inc.status !== 'Recovered' && inc.status !== 'Closed') {
                        <button class="btn-sm" (click)="markIncident(inc.id, 'Recovered')">Mark Recovered</button>
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr><td colspan="6" class="empty">No theft incidents reported.</td></tr>
                }
              </tbody>
            </table>
          </div>

          <app-guardian-incident-detail
            [incident]="selectedIncident()"
            [operators]="operators()"
            (closed)="selectedIncident.set(null)"
            (updated)="loadAll()">
          </app-guardian-incident-detail>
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
                    <td>
                      <span class="pill"
                            [class.pill-ok]="d.status === 'Sent' || d.status === 'Acknowledged'"
                            [class.pill-warn]="d.status === 'Unconfigured' || d.status === 'RetryPending'"
                            [class.pill-danger]="d.status === 'Failed' || d.status === 'NoAnswer'">
                        {{ d.status }}
                      </span>
                    </td>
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
                  <th>Requester / Approver</th>
                  <th>Actions</th>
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
                      <span class="pill"
                            [class.pill-danger]="isImmobilizationFailure(c.status)"
                            [class.pill-warn]="c.status === 'PendingApproval' || c.status === 'Queued' || c.status === 'Sent' || c.status === 'QueuedOffline'"
                            [class.pill-ok]="c.status === 'Executed' || c.status === 'Confirmed' || c.status === 'Acknowledged'">
                        {{ immobilizationStatusLabel(c.status) }}
                      </span>
                      @if (c.rejectionReason && isImmobilizationFailure(c.status)) {
                        <div class="muted">{{ c.rejectionReason }}</div>
                      }
                    </td>
                    <td class="muted">
                      {{ c.verifiedStationary ? 'Stationary' : 'Unverified/Moving' }}
                      ({{ c.speedAtRequest ?? 0 }} km/h)
                    </td>
                    <td class="muted">{{ c.requestedBy }} / {{ c.authorizedBy || 'Pending 2nd approver' }}</td>
                    <td>
                      @if (c.status === 'PendingApproval') {
                        <button class="btn-sm primary" (click)="approveCommand(c.id)">Approve (2nd Person)</button>
                      } @else if (canRetryImmobilization(c.status)) {
                        <button class="btn-sm" (click)="retryCommand(c)">Retry</button>
                      }
                      @if (c.deviceResultText) {
                        <div class="muted">Device reply: {{ c.deviceResultText }}</div>
                      }
                    </td>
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
                  <th>GSM Signal</th>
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
                    <td class="muted">GSM: {{ h.gsmSignal ?? '—' }}</td>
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
          <div class="card" style="margin-bottom: 16px;">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Vehicle</th>
                  <th>Event Type</th>
                  <th>Severity</th>
                  <th>Details</th>
                  <th>Occurred / Resolved</th>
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
                    <td class="muted">
                      {{ t.occurredAt | date:'short' }}
                      @if (t.resolvedAt) { · Resolved {{ t.resolvedAt | date:'shortTime' }} }
                    </td>
                  </tr>
                } @empty {
                  <tr><td colspan="5" class="empty">No tamper or power events recorded.</td></tr>
                }
              </tbody>
            </table>
          </div>

          <div class="card">
            <div style="padding: 12px 14px; border-bottom: 1px solid #e2e8f0;">
              <strong>Unrecognized Hardware Alarms (Field Verification Log)</strong>
            </div>
            <table class="data-table">
              <thead>
                <tr>
                  <th>Vehicle / IMEI</th>
                  <th>Model</th>
                  <th>Raw Alarm String</th>
                  <th>Occurrences</th>
                  <th>Last Seen</th>
                </tr>
              </thead>
              <tbody>
                @for (u of unknownAlarms(); track u.id) {
                  <tr>
                    <td>
                      <div class="primary-cell">{{ u.vehicleName }} ({{ u.plateNumber }})</div>
                      <div class="muted">{{ u.deviceImei || '—' }}</div>
                    </td>
                    <td class="muted">{{ u.deviceModel || '—' }}</td>
                    <td><code>{{ u.rawAlarm }}</code></td>
                    <td>{{ u.occurrenceCount }}</td>
                    <td class="muted">{{ u.lastSeenAt | date:'short' }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="5" class="empty">No unrecognized hardware alarms logged.</td></tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (tab() === 'rules') {
          <app-guardian-rule-editor [rules]="rules()" (saveRule)="saveRule($event)"></app-guardian-rule-editor>
        }

        @if (tab() === 'soc') {
          <div class="card contacts-panel" style="margin-top: 0; margin-bottom: 16px;">
            <div class="panel-header">
              <div>
                <h3>Security Operations Center (SOC) Operators</h3>
                <p class="muted">On-duty operators receive Level 5 SignalR, SMS, and Voice paging for critical incidents.</p>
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
              <div class="kpi-card" [class.active-pkg]="activeTier()?.key === pkg.key">
                <span class="eyebrow">
                  {{ pkg.name }}
                  @if (activeTier()?.key === pkg.key) { · ACTIVE }
                </span>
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
    .tier-badge { background: #f0fdfa; color: #0f766e; border: 1px solid #99f6e4; padding: 1px 6px; border-radius: 6px; }
    h1 { font-size: 24px; font-weight: 700; margin: 0; color: #0f172a; }
    .subtitle { margin: 4px 0 0; color: #64748b; font-size: 13px; }
    .btn-refresh { background: #0f172a; color: #fff; border: 0; border-radius: 8px; padding: 9px 16px; font-weight: 600; cursor: pointer; }
    .btn-refresh:disabled { opacity: 0.6; cursor: default; }
    .error-banner { background: #fef2f2; color: #b91c1c; border: 1px solid #fecaca; padding: 10px 14px; border-radius: 8px; margin-bottom: 16px; }
    .notice-banner { background: #ecfdf5; color: #065f46; border: 1px solid #a7f3d0; padding: 10px 14px; border-radius: 8px; margin-bottom: 16px; }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 14px; margin-bottom: 20px; }
    .pkg-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap: 14px; }
    .kpi-card { background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; padding: 16px; display: flex; flex-direction: column; gap: 4px; }
    .kpi-card.active-pkg { border-color: #0f766e; background: #f0fdfa; }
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
    .arming-cell { display: flex; flex-direction: column; gap: 4px; min-width: 175px; }
    .seg { display: inline-flex; border: 1px solid #cbd5e1; border-radius: 6px; overflow: hidden; }
    .seg-btn { border: 0; background: #fff; color: #475569; padding: 4px 10px; font-size: 12px; font-weight: 600; cursor: pointer; border-right: 1px solid #e2e8f0; }
    .seg-btn:last-child { border-right: 0; }
    .seg-btn.active { background: #0f766e; color: #fff; }
    .seg-btn[disabled] { opacity: 0.55; cursor: not-allowed; }
    .delay-label { font-size: 11px; color: #64748b; display: inline-flex; align-items: center; gap: 4px; }
    .delay-input { width: 52px; font-size: 11px; padding: 2px 4px; border: 1px solid #cbd5e1; border-radius: 4px; }
    .auto-arm-countdown { font-size: 11px; color: #0f766e; }
    .auto-arm-bar { display: flex; align-items: center; gap: 24px; padding: 10px 14px; margin-bottom: 8px; flex-wrap: wrap; }
    .auto-arm-bar .switch { display: inline-flex; align-items: center; gap: 8px; font-weight: 600; color: #0f172a; }
    .auto-arm-hint { color: #64748b; font-size: 12px; max-width: 420px; }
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

  private refreshTimer?: ReturnType<typeof setInterval>;
  private readonly subs = new Subscription();

  readonly loading = signal(false);
  readonly hubConnected = signal(false);
  readonly error = signal<string | null>(null);
  readonly notice = signal<string | null>(null);
  readonly tab = signal<GuardianTab>('vehicles');

  readonly overview = signal<GuardianOverview | null>(null);
  readonly kpis = signal<GuardianKpis | null>(null);
  readonly activeTier = signal<GuardianPackageTier | null>(null);
  readonly alerts = signal<SecurityAlert[]>([]);
  readonly incidents = signal<TheftIncident[]>([]);
  readonly deliveries = signal<NotificationDelivery[]>([]);
  readonly immobilizationCommands = signal<ImmobilizationCommand[]>([]);
  readonly deviceHealth = signal<DeviceHealthSnapshot[]>([]);
  readonly tamperEvents = signal<DeviceTamperEvent[]>([]);
  readonly unknownAlarms = signal<UnknownAlarmLog[]>([]);
  readonly rules = signal<SecurityRule[]>([]);
  readonly operators = signal<SecurityOperator[]>([]);
  readonly packages = signal<GuardianPackageTier[]>([]);

  readonly selectedVehicle = signal<GuardianVehicleSummary | null>(null);
  readonly selectedIncident = signal<TheftIncident | null>(null);

  readonly autoArmEnabled = signal(false);
  readonly autoArmDefaultDelay = signal(10);

  newOperatorName = '';
  newOperatorEmail = '';
  newOperatorPhone = '';

  readonly mappedVehicles = computed(() =>
    (this.overview()?.vehicles ?? []).filter((v) => v.latitude != null && v.longitude != null)
  );

  readonly showCompanyColumn = computed(() => {
    const ids = new Set((this.overview()?.vehicles ?? []).map((v) => v.tenantId));
    return ids.size > 1;
  });

  ngOnInit(): void {
    this.loadSettings();
    this.loadAll();

    // Pause HTTP polling while SignalR is connected; resume automatically if hub disconnects.
    this.subs.add(
      this.realtime.connectionState.subscribe((ok) => {
        this.hubConnected.set(ok);
        if (ok && this.refreshTimer) {
          clearInterval(this.refreshTimer);
          this.refreshTimer = undefined;
        } else if (!ok && !this.refreshTimer) {
          this.refreshTimer = setInterval(() => this.loadAll(), 30000);
        }
      })
    );

    this.subs.add(
      this.realtime.events.subscribe((ev) => {
        if (ev.eventName === 'SocEscalationReceived') {
          this.notice.set(`Live SOC Escalation: ${String(ev.payload['message'] ?? 'Critical security event')}`);
        }
        this.loadAll();
      })
    );

    this.refreshTimer = setInterval(() => this.loadAll(), 30000);
    void this.realtime.connect();
  }

  ngOnDestroy(): void {
    if (this.refreshTimer) clearInterval(this.refreshTimer);
    this.subs.unsubscribe();
    void this.realtime.disconnect();
  }

  selectTab(next: GuardianTab): void {
    this.tab.set(next);
    this.loadActiveTab(next);
  }

  freshnessBadge(lastSeenAt?: string | null): string {
    if (!lastSeenAt) return 'Never seen';
    const ts = new Date(lastSeenAt.endsWith('Z') ? lastSeenAt : `${lastSeenAt}Z`).getTime();
    if (Number.isNaN(ts)) return 'Unknown';
    const diffMin = Math.max(0, Math.round((Date.now() - ts) / 60000));
    if (diffMin < 1) return 'Just now';
    if (diffMin < 60) return `${diffMin}m ago`;
    const hours = Math.floor(diffMin / 60);
    return hours < 24 ? `${hours}h ago` : `${Math.floor(hours / 24)}d ago`;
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

    this.guardian.getKpis().subscribe({ next: (k) => this.kpis.set(k), error: () => {} });
    this.guardian.getEntitlement().subscribe({ next: (t) => this.activeTier.set(t), error: () => {} });
    this.loadActiveTab(this.tab());
  }

  private loadActiveTab(active: GuardianTab): void {
    if (active === 'alerts') {
      this.guardian.getAlerts().subscribe({ next: (rows) => this.alerts.set(rows), error: () => this.error.set('Could not load security alerts.') });
    } else if (active === 'incidents') {
      this.guardian.getIncidents().subscribe({ next: (rows) => this.incidents.set(rows), error: () => this.error.set('Could not load theft incidents.') });
      this.guardian.getOperators().subscribe({ next: (rows) => this.operators.set(rows), error: () => {} });
    } else if (active === 'deliveries') {
      this.guardian.getDeliveries().subscribe({ next: (rows) => this.deliveries.set(rows), error: () => this.error.set('Could not load escalation deliveries.') });
    } else if (active === 'immobilization') {
      this.guardian.getImmobilizationCommands().subscribe({ next: (rows) => this.immobilizationCommands.set(rows), error: () => this.error.set('Could not load immobilization commands.') });
      this.guardian.getDeviceHealth().subscribe({ next: (rows) => this.deviceHealth.set(rows), error: () => this.error.set('Could not load device health history.') });
    } else if (active === 'tamper') {
      this.guardian.getTamperEvents().subscribe({ next: (rows) => this.tamperEvents.set(rows), error: () => this.error.set('Could not load tamper events.') });
      this.guardian.getUnknownAlarms().subscribe({ next: (rows) => this.unknownAlarms.set(rows), error: () => {} });
    } else if (active === 'rules') {
      this.guardian.getRules().subscribe({ next: (rows) => this.rules.set(rows), error: () => this.error.set('Could not load security rules.') });
    } else if (active === 'soc') {
      this.guardian.getOperators().subscribe({ next: (rows) => this.operators.set(rows), error: () => this.error.set('Could not load SOC operators.') });
      this.guardian.getPackages().subscribe({ next: (rows) => this.packages.set(rows), error: () => this.error.set('Could not load Guardian packages.') });
    }
  }

  saveRule(r: SecurityRule): void {
    this.guardian.updateRule(r.id, {
      riskPoints: r.riskPoints,
      cooldownMinutes: r.cooldownMinutes,
      isEnabled: r.isEnabled,
      configJson: r.configJson ?? null
    }).subscribe({
      next: () => {
        this.notice.set(`Saved rule "${r.name}".`);
        this.loadActiveTab('rules');
      },
      error: () => this.error.set('Could not update security rule.')
    });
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
        this.loadActiveTab('soc');
      },
      error: () => this.error.set('Could not add SOC operator.')
    });
  }

  toggleOperatorDuty(op: SecurityOperator): void {
    this.guardian.setOperatorDuty(op.id, !op.isOnDuty).subscribe({
      next: () => this.loadActiveTab('soc'),
      error: () => this.error.set('Could not update operator duty status.')
    });
  }

  setArmingMode(v: GuardianVehicleSummary, mode: 'Automatic' | 'ManualArmed' | 'ManualDisarmed'): void {
    if (v.armingMode === mode) return;
    this.guardian.getVehicleProfile(v.vehicleId).subscribe({
      next: (profile) => {
        const nextIsArmed = mode === 'ManualArmed' ? true : mode === 'ManualDisarmed' ? false : profile.isArmed;
        this.guardian.updateVehicleProfile(v.vehicleId, {
          isArmed: nextIsArmed,
          armMode: profile.armMode || 'Manual',
          authorizedStartHour: profile.authorizedStartHour ?? null,
          authorizedEndHour: profile.authorizedEndHour ?? null,
          alertOnUnauthorizedIgnition: profile.alertOnUnauthorizedIgnition,
          alertOnUnauthorizedMovement: profile.alertOnUnauthorizedMovement,
          alertOnPowerCut: profile.alertOnPowerCut,
          alertOnGeofenceExit: profile.alertOnGeofenceExit,
          alertOnOffline: profile.alertOnOffline,
          alertOnTamper: profile.alertOnTamper,
          parkingGeofenceEnabled: profile.parkingGeofenceEnabled,
          parkingRadiusMeters: profile.parkingRadiusMeters,
          armingMode: mode,
          autoArmDelayMinutes: profile.autoArmDelayMinutes,
        }).subscribe({
          next: () => this.loadAll(),
          error: () => this.error.set('Could not change arming mode.')
        });
      },
      error: () => this.error.set('Could not load vehicle security profile.')
    });
  }

  loadSettings(): void {
    this.guardian.getSettings().subscribe({
      next: (s) => {
        this.autoArmEnabled.set(s.autoArmEnabled);
        this.autoArmDefaultDelay.set(s.defaultAutoArmDelayMinutes);
      },
      error: () => {}
    });
  }

  toggleAutoArmEnabled(next: boolean): void {
    this.guardian.updateSettings({
      autoArmEnabled: next,
      defaultAutoArmDelayMinutes: this.autoArmDefaultDelay(),
    }).subscribe({
      next: (s) => {
        this.autoArmEnabled.set(s.autoArmEnabled);
        this.autoArmDefaultDelay.set(s.defaultAutoArmDelayMinutes);
        this.notice.set(next ? 'Automatic arming enabled for this company.' : 'Automatic arming disabled.');
      },
      error: () => this.error.set('Could not update Guardian AI settings.')
    });
  }

  setDefaultDelay(minutes: number): void {
    if (!Number.isFinite(minutes) || minutes < 1 || minutes > 240) return;
    this.guardian.updateSettings({
      autoArmEnabled: this.autoArmEnabled(),
      defaultAutoArmDelayMinutes: Math.round(minutes),
    }).subscribe({
      next: (s) => this.autoArmDefaultDelay.set(s.defaultAutoArmDelayMinutes),
      error: () => this.error.set('Could not update default delay.')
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
      `Requires two-person approval and verified stationary GPS telemetry.`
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
          this.notice.set(`Immobilization command #${cmd.id} is ${cmd.status}.`);
        }
        this.selectTab('immobilization');
        this.loadAll();
      },
      error: (err) => this.error.set(err?.error?.message || 'Immobilization requires Enterprise tier & Guardian.Immobilize permission.')
    });
  }

  isImmobilizationFailure(status: ImmobilizationCommand['status']): boolean {
    return status === 'NoAck' || status === 'DeviceRejected' || status === 'Failed' || status === 'Expired'
      || status === 'BlockedAtDispatch' || status === 'BlockedMoving' || status === 'BlockedUnverified';
  }

  canRetryImmobilization(status: ImmobilizationCommand['status']): boolean {
    return status === 'NoAck' || status === 'DeviceRejected' || status === 'Failed';
  }

  immobilizationStatusLabel(status: ImmobilizationCommand['status']): string {
    switch (status) {
      case 'PendingApproval': return 'Awaiting 2nd approval';
      case 'QueuedOffline': return 'Queued (tracker offline)';
      case 'Sent': return 'Sent, awaiting device';
      case 'Executed': return 'Executed by device';
      case 'Confirmed': return 'Confirmed (relay state)';
      case 'DeviceRejected': return 'Rejected by device';
      case 'NoAck': return 'No acknowledgement';
      case 'BlockedAtDispatch': return 'Blocked at dispatch';
      case 'BlockedMoving': return 'Blocked: moving';
      case 'BlockedUnverified': return 'Blocked: no fresh GPS';
      default: return status;
    }
  }

  retryCommand(c: ImmobilizationCommand): void {
    const ok = window.confirm(
      `Retry ${c.commandType} for ${c.vehicleName} (${c.plateNumber})?\n` +
      'A new command is created. It must pass the stationary check and a second person must approve it again.'
    );
    if (!ok) {
      return;
    }
    this.guardian.retryImmobilization(c.id).subscribe({
      next: (cmd) => {
        this.notice.set(`Retry created command #${cmd.id} (${cmd.status}).`);
        this.loadActiveTab('immobilization');
      },
      error: (err) => this.error.set(err?.error?.message || 'Could not retry the immobilization command.')
    });
  }

  approveCommand(id: number): void {
    this.guardian.approveImmobilization(id).subscribe({
      next: (cmd) => {
        this.notice.set(`Command #${cmd.id} approved and is now ${cmd.status}.`);
        this.loadActiveTab('immobilization');
      },
      error: (err) => this.error.set(err?.error?.message || 'Could not approve command (approver must differ from requester).')
    });
  }

  markIncident(id: number, status: string): void {
    this.guardian.updateIncident(id, { status }).subscribe({
      next: () => this.loadAll(),
      error: () => this.error.set('Could not update theft incident status.')
    });
  }

  acknowledge(id: number): void {
    this.guardian.acknowledgeAlert(id).subscribe({ next: () => this.loadAll(), error: () => this.error.set('Could not acknowledge alert.') });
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
    this.guardian.resolveAlert(id).subscribe({ next: () => this.loadAll(), error: () => this.error.set('Could not resolve alert.') });
  }
}
