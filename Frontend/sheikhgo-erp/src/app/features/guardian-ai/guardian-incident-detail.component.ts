import { CommonModule } from '@angular/common';
import { Component, EventEmitter, Input, OnChanges, Output, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  GuardianAiService,
  SecurityOperator,
  TheftIncident,
  TheftIncidentReport,
} from './guardian-ai.service';

@Component({
  selector: 'app-guardian-incident-detail',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    @if (incident) {
      <div class="detail-card">
        <div class="panel-header">
          <div>
            <h3>{{ incident.incidentNumber }} · {{ incident.vehicleName }} ({{ incident.plateNumber }})</h3>
            <p class="muted">
              Status: <strong>{{ incident.status }}</strong> ·
              Assigned: {{ incident.assignedOperatorName || 'Unassigned' }} ·
              Reported: {{ incident.reportedAt | date:'medium' }}
            </p>
          </div>
          <div class="header-actions">
            <button class="btn-sm primary" (click)="exportCsv()">Export Police CSV</button>
            <button class="btn-sm warn" (click)="triggerHighFreq()">High-Freq GPS (10s)</button>
            @if (incident.liveShareToken) {
              <button class="btn-sm danger" (click)="revokeShare()">Revoke Share Link</button>
            }
            <button class="btn-sm" (click)="closed.emit()">Close</button>
          </div>
        </div>

        @if (feedback()) {
          <div class="notice">{{ feedback() }}</div>
        }

        <div class="assign-row">
          <label>Assign SOC Operator:</label>
          <select [(ngModel)]="selectedOperatorId">
            <option [ngValue]="null">Select operator...</option>
            @for (op of operators; track op.id) {
              <option [ngValue]="op.id">{{ op.fullName }} ({{ op.isOnDuty ? 'On Duty' : 'Off Duty' }})</option>
            }
          </select>
          <button class="btn-sm primary" (click)="assignOperator()" [disabled]="!selectedOperatorId">Assign</button>
        </div>

        @if (report(); as r) {
          <div class="grid-2">
            <section class="sub-box">
              <h4>Incident Timeline ({{ r.timeline.length }})</h4>
              <ul class="timeline">
                @for (item of r.timeline; track item.id) {
                  <li>
                    <div class="tl-head">
                      <strong>{{ item.action }}</strong>
                      <span class="muted">{{ item.createdAt | date:'short' }}</span>
                    </div>
                    <div class="muted">{{ item.actor }} · {{ item.details || '' }}</div>
                  </li>
                } @empty {
                  <li class="muted">No timeline entries recorded yet.</li>
                }
              </ul>
            </section>

            <section class="sub-box">
              <h4>Recorded GPS Trail ({{ r.locations.length }} points)</h4>
              <table class="mini-table">
                <thead>
                  <tr>
                    <th>Time</th>
                    <th>Coordinates</th>
                    <th>Speed</th>
                  </tr>
                </thead>
                <tbody>
                  @for (loc of r.locations.slice(0, 25); track loc.id) {
                    <tr>
                      <td class="muted">{{ loc.recordedAt | date:'shortTime' }}</td>
                      <td>{{ loc.latitude.toFixed(5) }}, {{ loc.longitude.toFixed(5) }}</td>
                      <td>{{ loc.speed ?? 0 }} km/h</td>
                    </tr>
                  } @empty {
                    <tr><td colspan="3" class="muted">No trail points recorded yet.</td></tr>
                  }
                </tbody>
              </table>
            </section>
          </div>
        }
      </div>
    }
  `,
  styles: [`
    .detail-card { background: #fff; border: 1px solid #cbd5e1; border-radius: 12px; padding: 16px; margin-top: 16px; }
    .panel-header { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; flex-wrap: wrap; margin-bottom: 12px; }
    .panel-header h3 { margin: 0; font-size: 16px; color: #0f172a; }
    .header-actions { display: flex; gap: 6px; flex-wrap: wrap; }
    .muted { color: #64748b; font-size: 12px; margin: 2px 0 0; }
    .notice { background: #ecfdf5; color: #065f46; border: 1px solid #a7f3d0; padding: 8px 12px; border-radius: 8px; margin-bottom: 12px; font-size: 13px; }
    .assign-row { display: flex; align-items: center; gap: 8px; margin-bottom: 14px; font-size: 13px; }
    .assign-row select { border: 1px solid #cbd5e1; border-radius: 6px; padding: 5px 8px; }
    .grid-2 { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
    @media (max-width: 900px) { .grid-2 { grid-template-columns: 1fr; } }
    .sub-box { border: 1px solid #e2e8f0; border-radius: 10px; padding: 12px; max-height: 360px; overflow-y: auto; }
    .sub-box h4 { margin: 0 0 10px; font-size: 14px; color: #0f172a; }
    .timeline { list-style: none; padding: 0; margin: 0; display: flex; flex-direction: column; gap: 8px; }
    .timeline li { border-left: 2px solid #0f766e; padding-left: 10px; font-size: 12px; }
    .tl-head { display: flex; justify-content: space-between; gap: 8px; }
    .mini-table { width: 100%; border-collapse: collapse; font-size: 12px; }
    .mini-table th, .mini-table td { text-align: left; padding: 5px 4px; border-bottom: 1px solid #f1f5f9; }
    .btn-sm { border: 1px solid #cbd5e1; background: #fff; border-radius: 6px; padding: 5px 10px; font-size: 12px; font-weight: 600; cursor: pointer; }
    .btn-sm.primary { background: #0f766e; border-color: #0f766e; color: #fff; }
    .btn-sm.warn { background: #fef3c7; border-color: #fcd34d; color: #92400e; }
    .btn-sm.danger { background: #fee2e2; border-color: #fca5a5; color: #991b1b; }
  `]
})
export class GuardianIncidentDetailComponent implements OnChanges {
  private readonly guardian = inject(GuardianAiService);

  @Input() incident: TheftIncident | null = null;
  @Input() operators: SecurityOperator[] = [];
  @Output() closed = new EventEmitter<void>();
  @Output() updated = new EventEmitter<void>();

  readonly report = signal<TheftIncidentReport | null>(null);
  readonly feedback = signal<string | null>(null);
  selectedOperatorId: number | null = null;

  ngOnChanges(): void {
    if (!this.incident) return;
    this.feedback.set(null);
    this.guardian.getIncidentReport(this.incident.id).subscribe((r) => this.report.set(r));
  }

  assignOperator(): void {
    if (!this.incident || !this.selectedOperatorId) return;
    this.guardian.assignOperatorToIncident(this.incident.id, this.selectedOperatorId).subscribe(() => {
      this.feedback.set('SOC operator assigned.');
      this.updated.emit();
      this.guardian.getIncidentReport(this.incident!.id).subscribe((r) => this.report.set(r));
    });
  }

  revokeShare(): void {
    if (!this.incident) return;
    this.guardian.revokeLiveShare(this.incident.id).subscribe(() => {
      this.feedback.set('Live share link revoked immediately.');
      this.updated.emit();
    });
  }

  triggerHighFreq(): void {
    if (!this.incident) return;
    this.guardian.enableHighFrequencyTracking(this.incident.id, 10).subscribe((res) => {
      this.feedback.set(res.dispatched
        ? `High-frequency tracking (${res.intervalSeconds}s) dispatched to tracker.`
        : 'High-frequency command logged (tracker offline or Traccar unavailable).');
    });
  }

  exportCsv(): void {
    if (!this.incident) return;
    const filename = `${this.incident.incidentNumber}-report.csv`;
    this.guardian.downloadIncidentReportCsv(this.incident.id).subscribe((blob) => {
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = filename;
      a.click();
      URL.revokeObjectURL(url);
    });
  }
}
