import { CommonModule } from '@angular/common';
import { Component, Input, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  GuardianAiService,
  GuardianEventBusStatus,
  GuardianVehicleSummary,
  TrackerFailoverLog,
  VehicleBackupTracker,
  VehicleBehaviorBaseline,
} from './guardian-ai.service';

@Component({
  selector: 'app-guardian-infrastructure-panel',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="infra-stack">
      <!-- 1. Event Bus Health (RabbitMQ / In-Process Channel) -->
      <section class="card panel">
        <div class="panel-head">
          <div>
            <h3>Event Bus &amp; Decoupled Alerting Pipeline</h3>
            <p class="muted">High-throughput GPS-to-Guardian queue with RabbitMQ durable publishing and automatic in-process fallback.</p>
          </div>
          <button class="btn-sm" (click)="loadAll()" [disabled]="loading()">
            {{ loading() ? 'Refreshing...' : 'Refresh' }}
          </button>
        </div>

        @if (busStatus(); as bus) {
          <div class="bus-grid">
            <div class="stat">
              <span class="label">Active Transport</span>
              <strong>{{ bus.activeProvider }}</strong>
              <span class="muted">Configured: {{ bus.configuredProvider }}</span>
            </div>
            <div class="stat">
              <span class="label">RabbitMQ Broker</span>
              <span class="pill" [class.pill-ok]="bus.rabbitMqHealthy" [class.pill-muted]="!bus.rabbitMqConfigured" [class.pill-warn]="bus.rabbitMqConfigured && !bus.rabbitMqHealthy">
                {{ !bus.rabbitMqConfigured ? 'Not Configured (Channel Mode)' : (bus.rabbitMqHealthy ? 'Connected' : 'Fallback Active') }}
              </span>
              <span class="muted">{{ bus.exchangeName }} → {{ bus.queueName }}</span>
            </div>
            <div class="stat">
              <span class="label">Throughput</span>
              <strong>{{ bus.processedCount }} / {{ bus.publishedCount }}</strong>
              <span class="muted">Pending: {{ bus.pendingChannelCount }} · Retries: {{ bus.retriedCount }} · DLQ: {{ bus.deadLetterCount }}</span>
            </div>
          </div>
          @if (bus.lastError) {
            <div class="warn-note">Last bus warning: {{ bus.lastError }}</div>
          }
        }
      </section>

      <!-- 2. Statistical Driving & Parking Behavior Baselines -->
      <section class="card panel">
        <div class="panel-head">
          <div>
            <h3>Driving &amp; Parking Behavior Baselines</h3>
            <p class="muted">30-day rolling statistical envelopes for unusual driving hours, speed spikes (z-score), and overnight parking deviation.</p>
          </div>
        </div>

        <table class="data-table">
          <thead>
            <tr>
              <th>Vehicle</th>
              <th>Maturity</th>
              <th>Speed Profile (Avg ± σ / Max)</th>
              <th>Daily Distance</th>
              <th>Usual Parking Cluster</th>
              <th>Last Trained</th>
              <th>Action</th>
            </tr>
          </thead>
          <tbody>
            @for (b of baselines(); track b.vehicleId) {
              <tr>
                <td>
                  <div class="primary-cell">{{ b.vehicleName }}</div>
                  <div class="muted">{{ b.plateNumber }}</div>
                </td>
                <td>
                  <span class="pill" [class.pill-ok]="b.isMature" [class.pill-warn]="!b.isMature">
                    {{ b.isMature ? 'Active' : 'Learning' }} ({{ b.sampleCount }} pts)
                  </span>
                </td>
                <td>{{ b.avgSpeedKmh }} ± {{ b.stdDevSpeedKmh }} km/h <span class="muted">(max {{ b.maxObservedSpeedKmh }})</span></td>
                <td>{{ b.avgDailyDistanceKm }} ± {{ b.stdDevDailyDistanceKm }} km/day</td>
                <td class="muted">
                  @if (b.usualParkLatitude != null && b.usualParkLongitude != null) {
                    {{ b.usualParkLatitude | number:'1.4-4' }}, {{ b.usualParkLongitude | number:'1.4-4' }} ({{ b.usualParkRadiusMeters }}m)
                  } @else {
                    Insufficient stops
                  }
                </td>
                <td class="muted">{{ b.lastTrainedAt | date:'short' }}</td>
                <td>
                  <button class="btn-sm" (click)="retrain(b.vehicleId)">Retrain 30d</button>
                </td>
              </tr>
            } @empty {
              <tr><td colspan="7" class="empty">No baselines trained yet. Click Retrain on any vehicle below or wait for the 6-hour sweep.</td></tr>
            }
          </tbody>
        </table>
      </section>

      <!-- 3. Dual / Backup Anti-Jamming Trackers -->
      <section class="card panel">
        <div class="panel-head">
          <div>
            <h3>Dual / Backup Anti-Jamming Trackers</h3>
            <p class="muted">Bind a concealed secondary tracker IMEI to detect GPS/GSM jamming and maintain tracking if the primary unit is cut.</p>
          </div>
        </div>

        <div class="bind-form">
          <select [(ngModel)]="bindVehicleId">
            <option [ngValue]="0">Select vehicle...</option>
            @for (v of vehicles; track v.vehicleId) {
              <option [ngValue]="v.vehicleId">{{ v.vehicleName }} ({{ v.plateNumber }})</option>
            }
          </select>
          <input type="text" placeholder="Backup Tracker IMEI" [(ngModel)]="bindImei" />
          <input type="text" placeholder="Model (e.g. Teltonika FMB920)" [(ngModel)]="bindModel" />
          <input type="number" min="1" max="60" placeholder="Failover min" [(ngModel)]="bindThreshold" style="width: 110px;" />
          <button class="btn-sm primary" (click)="saveBackupTracker()">Save Backup Tracker</button>
        </div>

        @if (statusMsg()) {
          <div class="ok-note">{{ statusMsg() }}</div>
        }

        <table class="data-table">
          <thead>
            <tr>
              <th>Vehicle</th>
              <th>Primary vs Backup IMEI</th>
              <th>Failover State</th>
              <th>Backup Battery / GSM</th>
              <th>Last Backup Heartbeat</th>
            </tr>
          </thead>
          <tbody>
            @for (t of backupTrackers(); track t.id) {
              <tr>
                <td>
                  <div class="primary-cell">{{ t.vehicleName }}</div>
                  <div class="muted">{{ t.plateNumber }}</div>
                </td>
                <td>
                  <div class="muted">Primary: {{ t.primaryImei || '—' }}</div>
                  <div class="primary-cell">Backup: {{ t.backupImei }} <span class="muted">({{ t.backupDeviceModel || 'Secondary' }})</span></div>
                </td>
                <td>
                  <span class="pill"
                        [class.pill-ok]="t.failoverState === 'Standby'"
                        [class.pill-warn]="t.failoverState === 'FailoverActive' || t.failoverState === 'BackupOffline'"
                        [class.pill-danger]="t.failoverState === 'JammingSuspected'">
                    {{ t.failoverState }}
                  </span>
                </td>
                <td class="muted">Bat: {{ t.lastBatteryPercent ?? '—' }}% · GSM: {{ t.lastGsmSignal ?? '—' }}</td>
                <td class="muted">{{ t.lastHeartbeatAt ? (t.lastHeartbeatAt | date:'short') : 'Never' }}</td>
              </tr>
            } @empty {
              <tr><td colspan="5" class="empty">No backup anti-jamming trackers configured yet.</td></tr>
            }
          </tbody>
        </table>

        @if (failoverLogs().length > 0) {
          <h4 class="sub-head">Recent Failover &amp; Jamming Correlation Logs</h4>
          <table class="data-table">
            <thead>
              <tr>
                <th>Vehicle</th>
                <th>Event</th>
                <th>Details</th>
                <th>Occurred</th>
              </tr>
            </thead>
            <tbody>
              @for (log of failoverLogs(); track log.id) {
                <tr>
                  <td class="primary-cell">{{ log.vehicleName }} ({{ log.plateNumber }})</td>
                  <td><span class="pill" [class.pill-danger]="log.eventType === 'JammingSuspected'">{{ log.eventType }}</span></td>
                  <td class="muted">{{ log.details }}</td>
                  <td class="muted">{{ log.occurredAt | date:'short' }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      </section>
    </div>
  `,
  styles: [`
    .infra-stack { display: flex; flex-direction: column; gap: 16px; }
    .card { background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; overflow-x: auto; }
    .panel { padding: 16px; }
    .panel-head { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; margin-bottom: 12px; }
    .panel-head h3 { margin: 0 0 2px; font-size: 16px; color: #0f172a; }
    .sub-head { margin: 16px 0 8px; font-size: 13px; color: #334155; }
    .bus-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 12px; }
    .stat { background: #f8fafc; border: 1px solid #e2e8f0; border-radius: 8px; padding: 12px; display: flex; flex-direction: column; gap: 4px; }
    .label { font-size: 11px; font-weight: 700; color: #64748b; text-transform: uppercase; }
    .bind-form { display: flex; gap: 8px; flex-wrap: wrap; margin-bottom: 12px; }
    .bind-form select, .bind-form input { border: 1px solid #cbd5e1; border-radius: 6px; padding: 6px 10px; font-size: 13px; }
    .warn-note { margin-top: 10px; padding: 8px 12px; background: #fef3c7; color: #92400e; border-radius: 6px; font-size: 12px; }
    .ok-note { margin-bottom: 10px; padding: 8px 12px; background: #ecfdf5; color: #065f46; border-radius: 6px; font-size: 12px; }
    .data-table { width: 100%; border-collapse: collapse; font-size: 13px; }
    .data-table th { text-align: left; padding: 10px 12px; background: #f8fafc; color: #475569; font-weight: 600; border-bottom: 1px solid #e2e8f0; }
    .data-table td { padding: 10px 12px; border-bottom: 1px solid #f1f5f9; vertical-align: middle; }
    .primary-cell { font-weight: 600; color: #0f172a; }
    .muted { color: #64748b; font-size: 12px; }
    .pill { display: inline-block; padding: 3px 9px; border-radius: 999px; font-size: 11px; font-weight: 700; background: #f1f5f9; color: #475569; width: fit-content; }
    .pill-ok { background: #dcfce7; color: #166534; }
    .pill-warn { background: #fef3c7; color: #92400e; }
    .pill-danger { background: #fee2e2; color: #991b1b; }
    .pill-muted { background: #e2e8f0; color: #475569; }
    .btn-sm { border: 1px solid #cbd5e1; background: #fff; border-radius: 6px; padding: 5px 10px; font-size: 12px; font-weight: 600; cursor: pointer; }
    .btn-sm.primary { background: #0f766e; border-color: #0f766e; color: #fff; }
    .empty { text-align: center; padding: 20px; color: #94a3b8; }
  `]
})
export class GuardianInfrastructurePanelComponent implements OnInit {
  private readonly guardian = inject(GuardianAiService);

  @Input() vehicles: GuardianVehicleSummary[] = [];

  readonly loading = signal(false);
  readonly statusMsg = signal<string | null>(null);
  readonly busStatus = signal<GuardianEventBusStatus | null>(null);
  readonly baselines = signal<VehicleBehaviorBaseline[]>([]);
  readonly backupTrackers = signal<VehicleBackupTracker[]>([]);
  readonly failoverLogs = signal<TrackerFailoverLog[]>([]);

  bindVehicleId = 0;
  bindImei = '';
  bindModel = '';
  bindThreshold = 5;

  ngOnInit(): void {
    this.loadAll();
  }

  loadAll(): void {
    this.loading.set(true);
    this.guardian.getEventBusStatus().subscribe({ next: (s) => this.busStatus.set(s), error: () => {} });
    this.guardian.getBehaviorBaselines().subscribe({ next: (b) => this.baselines.set(b), error: () => {} });
    this.guardian.getBackupTrackers().subscribe({
      next: (t) => {
        this.backupTrackers.set(t);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
    this.guardian.getTrackerFailoverLogs().subscribe({ next: (l) => this.failoverLogs.set(l), error: () => {} });
  }

  retrain(vehicleId: number): void {
    this.guardian.retrainBehaviorBaseline(vehicleId).subscribe({
      next: () => {
        this.statusMsg.set(`Rebuilt 30-day behavioral baseline for vehicle #${vehicleId}.`);
        this.loadAll();
      },
      error: () => this.statusMsg.set('Could not retrain baseline.')
    });
  }

  saveBackupTracker(): void {
    if (!this.bindVehicleId || !this.bindImei.trim()) return;
    this.guardian.upsertBackupTracker(this.bindVehicleId, {
      backupImei: this.bindImei.trim(),
      backupDeviceModel: this.bindModel.trim() || undefined,
      failoverThresholdMinutes: this.bindThreshold || 5,
      isActive: true
    }).subscribe({
      next: () => {
        this.statusMsg.set(`Saved backup anti-jamming tracker ${this.bindImei.trim()}.`);
        this.bindImei = '';
        this.bindModel = '';
        this.loadAll();
      },
      error: () => this.statusMsg.set('Could not save backup tracker.')
    });
  }
}
