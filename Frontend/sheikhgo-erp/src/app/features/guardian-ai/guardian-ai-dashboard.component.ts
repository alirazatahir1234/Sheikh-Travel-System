import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, OnDestroy, OnInit, WritableSignal, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable, Subscription, TimeoutError, asyncScheduler, finalize, throttleTime, throwIfEmpty, timeout } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { TenantContextService } from '../../core/services/tenant-context.service';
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

/** The lists behind the tabs. Each is fetched only when its tab is opened. */
type GuardianList =
  | 'alerts'
  | 'incidents'
  | 'deliveries'
  | 'immobilization'
  | 'deviceHealth'
  | 'tamper'
  | 'unknownAlarms'
  | 'rules'
  | 'operators'
  | 'packages';

type GuardianListState = 'loading' | 'ready' | 'error';

/** Why the security overview could not be loaded, in words the page can show. */
export interface GuardianLoadFailure {
  message: string;
  /** True when asking again cannot change the answer (signed out, plan, permission): auto-refresh stops. */
  needsUserAction: boolean;
}

/** Fallback refresh while the live feed is not connected. */
export const GUARDIAN_POLL_INTERVAL_MS = 30_000;
/** A load that has not answered by now is reported as failed, so the page never waits forever. */
export const GUARDIAN_LOAD_TIMEOUT_MS = 30_000;
/** Live events arrive in bursts; they trigger at most one refresh per this many milliseconds. */
export const GUARDIAN_LIVE_REFRESH_GAP_MS = 5_000;
/** Page size the API applies to the tab lists; a list this long may have more rows than shown. */
const GUARDIAN_LIST_PAGE_SIZE = 100;

export function describeGuardianLoadFailure(err: unknown): GuardianLoadFailure {
  if (err instanceof TimeoutError) {
    return {
      message: 'The security overview is taking too long to load. Check your connection and try again.',
      needsUserAction: false,
    };
  }
  if (!(err instanceof HttpErrorResponse)) {
    return { message: 'The security overview did not finish loading. Try again.', needsUserAction: false };
  }

  const body: unknown = err.error;
  const serverMessage = body && typeof body === 'object'
    ? String((body as Record<string, unknown>)['message'] ?? '').trim()
    : '';

  switch (err.status) {
    case 0:
      return { message: 'Cannot reach the server. Check your internet connection and try again.', needsUserAction: false };
    case 401:
      return { message: 'Your session has ended. Sign in again to see Guardian AI.', needsUserAction: true };
    case 402:
      return {
        message: serverMessage || "Guardian AI is not available on this company's current plan.",
        needsUserAction: true,
      };
    case 403:
      return {
        message: serverMessage && serverMessage !== 'Forbidden'
          ? serverMessage
          : 'You do not have permission to view Guardian AI for this company.',
        needsUserAction: true,
      };
    default:
      return {
        message: serverMessage || 'Could not load the Guardian AI security overview. Try again.',
        needsUserAction: false,
      };
  }
}

@Component({
  selector: 'app-guardian-ai-dashboard',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    RouterLink,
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
            <span class="feed-badge"
                  [class.live-ok]="feedStatus().tone === 'live'"
                  [class.live-poll]="feedStatus().tone === 'timer'"
                  [class.live-off]="feedStatus().tone === 'off'"
                  [attr.title]="feedStatus().hint">
              {{ feedStatus().label }}
            </span>
            @if (activeTier(); as tier) {
              · <span class="tier-badge">{{ tier.name }}</span>
            }
          </p>
          <h1>Vehicle Security &amp; Anti-Theft Center</h1>
          <p class="subtitle">Detect Before Theft. Alert Instantly. Recover Intelligently.</p>
          @if (allCompaniesView) {
            <p class="scope-note" role="note">
              <strong>Platform view — all companies.</strong>
              These vehicles and alerts belong to every company. Pick a company in the header to work on one.
            </p>
          }
        </div>
        <button type="button" class="btn-refresh" (click)="loadAll()" [disabled]="loading()"
                [attr.aria-busy]="loading()">
          {{ loading() ? 'Refreshing...' : 'Refresh Telemetry' }}
        </button>
      </header>

      @if (error()) {
        <div class="error-banner">{{ error() }}</div>
      }
      @if (notice()) {
        <div class="notice-banner">{{ notice() }}</div>
      }

      @if (loadFailure(); as failure) {
        @if (overview()) {
          <!-- A refresh failed: keep the last figures on screen and say how old they are. -->
          <div class="error-banner stale-banner" role="alert">
            <span>
              {{ failure.message }}
              @if (lastLoadedAt(); as at) { Showing the figures from {{ at | date:'shortTime' }}. }
            </span>
            <button type="button" class="btn-sm" (click)="loadAll()" [disabled]="loading()">Try again</button>
          </div>
        } @else {
          <section class="state-panel state-panel-error" role="alert">
            <h2>Guardian AI could not be loaded</h2>
            <p>{{ failure.message }}</p>
            <button type="button" class="btn-sm primary" (click)="loadAll()" [disabled]="loading()">
              {{ loading() ? 'Trying again...' : 'Try again' }}
            </button>
          </section>
        }
      } @else if (!overview()) {
        <section class="state-panel" role="status" aria-live="polite">
          <span class="spinner" aria-hidden="true"></span>
          <p>Loading the security overview…</p>
        </section>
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
            Security Alerts ({{ ov.activeSecurityAlerts }} active)
          </button>
          <button [class.active]="tab() === 'incidents'" (click)="selectTab('incidents')">
            Theft Incidents ({{ ov.openTheftIncidents }})
          </button>
          <button [class.active]="tab() === 'deliveries'" (click)="selectTab('deliveries')">
            Escalation Log{{ listCount('deliveries', deliveries().length, true) }}
          </button>
          <button [class.active]="tab() === 'immobilization'" (click)="selectTab('immobilization')">
            Immobilization &amp; Health{{ listCount('immobilization', immobilizationCommands().length, true) }}
          </button>
          <button [class.active]="tab() === 'tamper'" (click)="selectTab('tamper')">
            Tamper &amp; Hardware{{ listCount('tamper', tamperEvents().length, true) }}
          </button>
          <button [class.active]="tab() === 'rules'" (click)="selectTab('rules')">
            Security Rules{{ listCount('rules', rules().length) }}
          </button>
          <button [class.active]="tab() === 'soc'" (click)="selectTab('soc')">
            SOC &amp; Plans{{ listCount('operators', operators().length) }}
          </button>
        </nav>

        @if (tab() === 'vehicles') {
          @if (!allCompaniesView) {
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
          }

          @if (ov.vehicles.length === 0) {
            <section class="card state-panel">
              <h2>No vehicles protected yet</h2>
              <p>
                Guardian AI watches the vehicles in the fleet. Add a vehicle and link its GPS tracker;
                it then appears here, ready to arm.
              </p>
              @if (canOpenVehicles) {
                <a class="btn-sm primary" routerLink="/vehicles">Go to Vehicles</a>
              }
            </section>
          } @else {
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
          }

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
                  <tr><td colspan="7" class="empty">{{ emptyText('alerts', 'No security alerts recorded yet.') }}</td></tr>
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
                  <tr><td colspan="6" class="empty">{{ emptyText('incidents', 'No theft incidents reported.') }}</td></tr>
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
                  <tr><td colspan="6" class="empty">{{ emptyText('deliveries', 'No escalation deliveries queued yet.') }}</td></tr>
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
                            [class.pill-danger]="c.status === 'BlockedMoving' || c.status === 'BlockedUnverified'"
                            [class.pill-warn]="c.status === 'PendingApproval'"
                            [class.pill-ok]="c.status === 'Executed' || c.status === 'Acknowledged' || c.status === 'Sent'">
                        {{ c.status }}
                      </span>
                    </td>
                    <td class="muted">
                      {{ c.verifiedStationary ? 'Stationary' : 'Unverified/Moving' }}
                      ({{ c.speedAtRequest ?? 0 }} km/h)
                    </td>
                    <td class="muted">{{ c.requestedBy }} / {{ c.authorizedBy || 'Pending 2nd approver' }}</td>
                    <td>
                      @if (c.status === 'PendingApproval') {
                        <button class="btn-sm primary" (click)="approveCommand(c.id)">Approve (2nd Person)</button>
                      } @else if (c.deviceResultText) {
                        <span class="muted">ACK: {{ c.deviceResultText }}</span>
                      }
                    </td>
                  </tr>
                } @empty {
                  <tr><td colspan="6" class="empty">{{ emptyText('immobilization', 'No immobilization commands recorded yet.') }}</td></tr>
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
                  <tr><td colspan="5" class="empty">{{ emptyText('deviceHealth', 'No device health snapshots recorded yet.') }}</td></tr>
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
                  <tr><td colspan="5" class="empty">{{ emptyText('tamper', 'No tamper or power events recorded.') }}</td></tr>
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
                  <tr><td colspan="5" class="empty">{{ emptyText('unknownAlarms', 'No unrecognized hardware alarms logged.') }}</td></tr>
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
                  <tr><td colspan="4" class="empty">{{ emptyText('operators', 'No SOC operators registered yet.') }}</td></tr>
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
    .live-off { color: #b91c1c; }
    .scope-note { margin: 10px 0 0; padding: 8px 12px; border-radius: 8px; background: #eff6ff; border: 1px solid #bfdbfe; color: #1e3a8a; font-size: 13px; max-width: 640px; }
    .stale-banner { display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
    .state-panel { display: flex; flex-direction: column; align-items: center; gap: 10px; padding: 48px 24px; text-align: center; color: #475569; background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; }
    .state-panel h2 { margin: 0; font-size: 18px; font-weight: 700; color: #0f172a; }
    .state-panel p { margin: 0; max-width: 520px; font-size: 14px; }
    .state-panel-error { border-color: #fecaca; background: #fef2f2; }
    .state-panel-error h2 { color: #991b1b; }
    .spinner { width: 28px; height: 28px; border-radius: 50%; border: 3px solid #e2e8f0; border-top-color: #0f766e; animation: guardian-spin 0.8s linear infinite; }
    @keyframes guardian-spin { to { transform: rotate(360deg); } }
    @media (prefers-reduced-motion: reduce) { .spinner { animation: none; } }
    /* Phone: 24px page padding ate too much of a 375 viewport; tap targets up to 42px; data tables
       keep their horizontal scroll (the .card already has overflow-x:auto). */
    @media (max-width: 640px) {
      .guardian-page { padding: 12px; }
      h1 { font-size: 20px; }
      .subtitle { font-size: 12.5px; }
      .btn-refresh { padding: 11px 14px; min-height: 42px; }
      .kpi-grid, .pkg-grid { grid-template-columns: 1fr; gap: 10px; }
      .kpi-card { padding: 12px; }
      .kpi-value { font-size: 24px; }
      .tab-bar { gap: 6px; }
      .tab-bar button { padding: 10px 12px; min-height: 42px; }
      .scope-note, .error-banner, .notice-banner { padding: 10px 12px; font-size: 13px; }
      .contacts-panel { padding: 12px; }
      .contact-form input { min-height: 40px; }
      .data-table th, .data-table td { padding: 10px 12px; }
    }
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
  private readonly tenantContext = inject(TenantContextService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);

  private refreshTimer?: ReturnType<typeof setInterval>;
  private readonly subs = new Subscription();
  /** One overview load at a time; a request made meanwhile is remembered and run once after it. */
  private loadInFlight = false;
  private reloadQueued = false;
  private destroyed = false;

  /**
   * True only when the API answers with every company. It does that for a platform operator
   * (Platform.Tenants.Manage, the API's IsPlatformSuperAdmin) whose requests carry no picked company
   * (no X-Tenant-Id: "All companies" or none chosen). Other platform staff, such as an auditor with
   * Tenants.View / DataRead only, get their own company's data then, so the page must not say "all companies".
   * The shell rebuilds the page on a company switch, so this is fixed for the life of the page.
   */
  readonly allCompaniesView =
    this.auth.hasPermission('Platform.Tenants.Manage') && this.tenantContext.overrideTenantId == null;
  /** The empty state links to the vehicle list only for users who can open it. */
  readonly canOpenVehicles = this.auth.hasPermission('Vehicle.View');

  readonly loading = signal(false);
  readonly hubConnected = signal(false);
  /** Set when the last overview load failed; cleared by the next one that succeeds. */
  readonly loadFailure = signal<GuardianLoadFailure | null>(null);
  readonly lastLoadedAt = signal<Date | null>(null);
  /** Timer and live refreshes stop after an answer that only the user can change (see loadFailure). */
  readonly autoRefreshPaused = signal(false);
  private readonly listState = signal<Partial<Record<GuardianList, GuardianListState>>>({});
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

  /** What the header says about how this page stays up to date, matching what is really happening. */
  readonly feedStatus = computed<{ label: string; hint: string; tone: 'live' | 'timer' | 'off' }>(() => {
    if (this.autoRefreshPaused()) {
      return {
        label: 'AUTO-REFRESH OFF',
        hint: 'Automatic refresh stopped because the last load was refused. Use Try again or Refresh Telemetry.',
        tone: 'off',
      };
    }
    if (this.hubConnected()) {
      return {
        label: 'LIVE UPDATES ON',
        hint: 'Connected to the live security feed. This page updates as events happen.',
        tone: 'live',
      };
    }
    const seconds = GUARDIAN_POLL_INTERVAL_MS / 1000;
    return {
      label: `AUTO-REFRESH EVERY ${seconds}S`,
      hint: `The live security feed is not connected. This page reloads every ${seconds} seconds instead.`,
      tone: 'timer',
    };
  });

  constructor() {
    // Registered before any request, so it runs before their teardown: a load ending because the
    // page was left must not start the queued one.
    this.destroyRef.onDestroy(() => {
      this.destroyed = true;
    });
  }

  ngOnInit(): void {
    // Arming settings belong to one company; the all-companies view has none to show.
    if (!this.allCompaniesView) this.loadSettings();
    this.loadAll();

    // The timer is only the fallback: it stops while the live feed is connected and resumes if it drops.
    this.subs.add(
      this.realtime.connectionState.subscribe((ok) => {
        this.hubConnected.set(ok);
        if (ok) this.stopPolling();
        else this.startPolling();
      })
    );

    this.subs.add(
      this.realtime.events.subscribe((ev) => {
        if (ev.eventName === 'SocEscalationReceived') {
          this.notice.set(`Live SOC Escalation: ${String(ev.payload['message'] ?? 'Critical security event')}`);
        }
      })
    );

    // Events come in bursts (one per vehicle, per rule). Reload for the first at once, then at most
    // once per gap, so a busy fleet cannot keep the page permanently "Refreshing".
    this.subs.add(
      this.realtime.events
        .pipe(throttleTime(GUARDIAN_LIVE_REFRESH_GAP_MS, asyncScheduler, { leading: true, trailing: true }))
        .subscribe(() => this.autoRefresh())
    );

    this.startPolling();
    void this.realtime.connect();
  }

  ngOnDestroy(): void {
    this.destroyed = true;
    this.stopPolling();
    this.subs.unsubscribe();
    void this.realtime.disconnect();
  }

  private startPolling(): void {
    if (this.refreshTimer || this.destroyed) return;
    this.refreshTimer = setInterval(() => this.autoRefresh(), GUARDIAN_POLL_INTERVAL_MS);
  }

  private stopPolling(): void {
    if (!this.refreshTimer) return;
    clearInterval(this.refreshTimer);
    this.refreshTimer = undefined;
  }

  /** Refresh asked for by the timer or a live event, never by the user. */
  private autoRefresh(): void {
    // After "not allowed" the same request gets the same answer (and a warning toast) every time.
    if (this.autoRefreshPaused()) return;
    this.loadAll();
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

  /**
   * Reloads the overview, KPIs and the open tab. Called by the user (Refresh, Try again, after an action)
   * and by {@link autoRefresh}. Whatever happens to the request, the loading flag is cleared.
   */
  loadAll(): void {
    if (this.destroyed) return;
    if (this.loadInFlight) {
      // Never stack loads: answers could land out of order and the flag would flicker for ever.
      this.reloadQueued = true;
      return;
    }
    this.loadInFlight = true;
    this.loading.set(true);
    this.error.set(null);

    this.guardian.getOverview()
      .pipe(
        timeout(GUARDIAN_LOAD_TIMEOUT_MS),
        // A request cancelled underneath us completes without a value: treat that as a failure, not as "still loading".
        throwIfEmpty(),
        takeUntilDestroyed(this.destroyRef),
        // Runs on success, error, timeout, cancellation and when the page is left.
        finalize(() => this.finishLoad())
      )
      .subscribe({
        next: (ov) => {
          this.overview.set(ov);
          this.lastLoadedAt.set(new Date());
          this.loadFailure.set(null);
          this.autoRefreshPaused.set(false);
        },
        error: (err: unknown) => {
          const failure = describeGuardianLoadFailure(err);
          this.loadFailure.set(failure);
          this.autoRefreshPaused.set(failure.needsUserAction);
        }
      });

    this.guardian.getKpis().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (k) => this.kpis.set(k),
      // Without fresh KPIs the cards show the overview figures only, never last time's extras.
      error: () => this.kpis.set(null)
    });
    // The plan badge is one company's; the all-companies view has no single plan to show.
    if (!this.allCompaniesView) {
      this.guardian.getEntitlement().pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe({ next: (t) => this.activeTier.set(t), error: () => {} });
    }
    this.loadActiveTab(this.tab());
  }

  private finishLoad(): void {
    this.loadInFlight = false;
    this.loading.set(false);
    if (this.reloadQueued && !this.destroyed) {
      this.reloadQueued = false;
      this.loadAll();
    }
  }

  private loadActiveTab(active: GuardianTab): void {
    if (active === 'alerts') {
      this.loadList('alerts', this.guardian.getAlerts(), this.alerts, 'Could not load security alerts.');
    } else if (active === 'incidents') {
      this.loadList('incidents', this.guardian.getIncidents(), this.incidents, 'Could not load theft incidents.');
      this.loadList('operators', this.guardian.getOperators(), this.operators);
    } else if (active === 'deliveries') {
      this.loadList('deliveries', this.guardian.getDeliveries(), this.deliveries, 'Could not load escalation deliveries.');
    } else if (active === 'immobilization') {
      this.loadList('immobilization', this.guardian.getImmobilizationCommands(), this.immobilizationCommands, 'Could not load immobilization commands.');
      this.loadList('deviceHealth', this.guardian.getDeviceHealth(), this.deviceHealth, 'Could not load device health history.');
    } else if (active === 'tamper') {
      this.loadList('tamper', this.guardian.getTamperEvents(), this.tamperEvents, 'Could not load tamper events.');
      this.loadList('unknownAlarms', this.guardian.getUnknownAlarms(), this.unknownAlarms);
    } else if (active === 'rules') {
      this.loadList('rules', this.guardian.getRules(), this.rules, 'Could not load security rules.');
    } else if (active === 'soc') {
      this.loadList('operators', this.guardian.getOperators(), this.operators, 'Could not load SOC operators.');
      this.loadList('packages', this.guardian.getPackages(), this.packages, 'Could not load Guardian packages.');
    }
  }

  /** Fetches one tab list and records whether it is loading, ready or failed. */
  private loadList<T>(key: GuardianList, source: Observable<T[]>, target: WritableSignal<T[]>, failureMessage?: string): void {
    // Rows already on screen stay there during a refresh; only a first load shows "Loading…".
    if (this.listState()[key] !== 'ready') this.setListState(key, 'loading');
    source.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (rows) => {
        target.set(rows);
        this.setListState(key, 'ready');
      },
      error: () => {
        this.setListState(key, 'error');
        if (failureMessage) this.error.set(failureMessage);
      }
    });
  }

  private setListState(key: GuardianList, state: GuardianListState): void {
    this.listState.update((all) => ({ ...all, [key]: state }));
  }

  /**
   * Count for a tab label. Empty until that list has been fetched, so a tab never shows "(0)" just
   * because nobody opened it yet. A capped list that came back full may have more rows than shown.
   */
  listCount(key: GuardianList, length: number, capped = false): string {
    if (this.listState()[key] !== 'ready') return '';
    return capped && length >= GUARDIAN_LIST_PAGE_SIZE ? ` (${GUARDIAN_LIST_PAGE_SIZE}+)` : ` (${length})`;
  }

  /** Text for a table with no rows: still loading, failed, or really empty. */
  emptyText(key: GuardianList, whenEmpty: string): string {
    const state = this.listState()[key];
    if (state === 'ready') return whenEmpty;
    return state === 'error' ? 'Could not load this list. Use Refresh Telemetry to try again.' : 'Loading…';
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
