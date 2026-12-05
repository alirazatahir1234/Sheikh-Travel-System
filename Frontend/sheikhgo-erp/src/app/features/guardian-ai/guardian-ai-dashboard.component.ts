import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import {
  DeviceTamperEvent,
  GuardianAiService,
  GuardianOverview,
  GuardianVehicleSummary,
  SecurityAlert,
} from './guardian-ai.service';

@Component({
  selector: 'app-guardian-ai-dashboard',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="guardian-page">
      <header class="guardian-header">
        <div>
          <p class="eyebrow">SHEIKHGO GUARDIAN AI</p>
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
            <span class="kpi-meta">{{ ov.offlineDevices }} offline</span>
          </div>
          <div class="kpi-card">
            <span class="kpi-label">Active Security Alerts</span>
            <strong class="kpi-value warn">{{ ov.activeSecurityAlerts }}</strong>
            <span class="kpi-meta">{{ ov.criticalAlerts }} critical</span>
          </div>
          <div class="kpi-card">
            <span class="kpi-label">Tamper / Power Events (24h)</span>
            <strong class="kpi-value danger">{{ ov.tamperEvents24h }}</strong>
            <span class="kpi-meta">Power, tamper &amp; signal loss</span>
          </div>
        </section>

        <nav class="tab-bar">
          <button [class.active]="tab() === 'vehicles'" (click)="tab.set('vehicles')">
            Fleet Security ({{ ov.vehicles.length }})
          </button>
          <button [class.active]="tab() === 'alerts'" (click)="tab.set('alerts')">
            Security Alerts ({{ alerts().length }})
          </button>
          <button [class.active]="tab() === 'tamper'" (click)="tab.set('tamper')">
            Tamper &amp; Power Events ({{ tamperEvents().length }})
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
                    <td>
                      <span class="score">{{ v.lastRiskScore }}/100</span>
                    </td>
                    <td>
                      <button
                        class="btn-arm"
                        [class.armed]="v.isArmed"
                        (click)="toggleArm(v)">
                        {{ v.isArmed ? 'Armed' : 'Disarmed' }}
                      </button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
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
      }
    </div>
  `,
  styles: [`
    .guardian-page { padding: 24px; max-width: 1360px; margin: 0 auto; }
    .guardian-header { display: flex; justify-content: space-between; align-items: flex-end; gap: 16px; margin-bottom: 20px; flex-wrap: wrap; }
    .eyebrow { font-size: 11px; font-weight: 700; letter-spacing: 0.08em; color: #0f766e; margin: 0 0 4px; }
    h1 { font-size: 24px; font-weight: 700; margin: 0; color: #0f172a; }
    .subtitle { margin: 4px 0 0; color: #64748b; font-size: 13px; }
    .btn-refresh { background: #0f172a; color: #fff; border: 0; border-radius: 8px; padding: 9px 16px; font-weight: 600; cursor: pointer; }
    .btn-refresh:disabled { opacity: 0.6; cursor: default; }
    .error-banner { background: #fef2f2; color: #b91c1c; border: 1px solid #fecaca; padding: 10px 14px; border-radius: 8px; margin-bottom: 16px; }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 14px; margin-bottom: 20px; }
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
    .actions-cell { display: flex; gap: 6px; }
    .btn-sm { border: 1px solid #cbd5e1; background: #fff; border-radius: 6px; padding: 5px 10px; font-size: 12px; font-weight: 600; cursor: pointer; }
    .btn-sm.primary { background: #0f766e; border-color: #0f766e; color: #fff; }
    .empty { text-align: center; padding: 28px; color: #94a3b8; }
  `]
})
export class GuardianAiDashboardComponent implements OnInit {
  private readonly guardian = inject(GuardianAiService);

  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly tab = signal<'vehicles' | 'alerts' | 'tamper'>('vehicles');
  readonly overview = signal<GuardianOverview | null>(null);
  readonly alerts = signal<SecurityAlert[]>([]);
  readonly tamperEvents = signal<DeviceTamperEvent[]>([]);

  ngOnInit(): void {
    this.loadAll();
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

    this.guardian.getAlerts().subscribe({
      next: (rows) => this.alerts.set(rows),
      error: () => {}
    });

    this.guardian.getTamperEvents().subscribe({
      next: (rows) => this.tamperEvents.set(rows),
      error: () => {}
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

  acknowledge(id: number): void {
    this.guardian.acknowledgeAlert(id).subscribe({
      next: () => this.loadAll(),
      error: () => this.error.set('Could not acknowledge alert.')
    });
  }

  resolve(id: number): void {
    this.guardian.resolveAlert(id).subscribe({
      next: () => this.loadAll(),
      error: () => this.error.set('Could not resolve alert.')
    });
  }
}
