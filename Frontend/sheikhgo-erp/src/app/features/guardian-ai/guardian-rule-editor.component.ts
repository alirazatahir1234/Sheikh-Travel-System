import { CommonModule } from '@angular/common';
import { Component, EventEmitter, Input, Output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SecurityRule } from './guardian-ai.service';

@Component({
  selector: 'app-guardian-rule-editor',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="card">
      <table class="data-table">
        <thead>
          <tr>
            <th>Rule</th>
            <th>Event Type</th>
            <th>Severity</th>
            <th>Risk Points</th>
            <th>Cooldown (min)</th>
            <th>Config JSON</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          @for (r of rules; track r.id) {
            <tr>
              <td>
                <div class="primary-cell">{{ r.name }}</div>
                <div class="muted">{{ r.vehicleId ? ('Vehicle #' + r.vehicleId) : (r.tenantId ? 'Company Override' : 'Global Default') }}</div>
              </td>
              <td class="muted">{{ r.eventType }}</td>
              <td><span class="pill">{{ r.severity }}</span></td>
              <td><input type="number" min="0" max="100" class="num-input" [(ngModel)]="r.riskPoints" /></td>
              <td><input type="number" min="1" max="1440" class="num-input" [(ngModel)]="r.cooldownMinutes" /></td>
              <td><input type="text" class="json-input" placeholder='{"riskPointsOverride":60}' [(ngModel)]="r.configJson" /></td>
              <td class="actions-cell">
                <button class="btn-sm primary" (click)="saveRule.emit(r)">Save</button>
                <button class="btn-arm" [class.armed]="r.isEnabled" (click)="toggleEnabled(r)">
                  {{ r.isEnabled ? 'Enabled' : 'Disabled' }}
                </button>
              </td>
            </tr>
          }
        </tbody>
      </table>
    </div>
  `,
  styles: [`
    .card { background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; overflow-x: auto; }
    .data-table { width: 100%; border-collapse: collapse; font-size: 13px; }
    .data-table th { text-align: left; padding: 12px 14px; background: #f8fafc; color: #475569; font-weight: 600; border-bottom: 1px solid #e2e8f0; }
    .data-table td { padding: 10px 14px; border-bottom: 1px solid #f1f5f9; vertical-align: middle; }
    .primary-cell { font-weight: 600; color: #0f172a; }
    .muted { color: #64748b; font-size: 12px; }
    .pill { display: inline-block; padding: 2px 8px; border-radius: 999px; font-size: 11px; font-weight: 700; background: #f1f5f9; color: #475569; }
    .num-input { width: 70px; border: 1px solid #cbd5e1; border-radius: 6px; padding: 4px 6px; font-size: 12px; }
    .json-input { width: 180px; border: 1px solid #cbd5e1; border-radius: 6px; padding: 4px 6px; font-size: 12px; font-family: monospace; }
    .actions-cell { display: flex; gap: 6px; }
    .btn-sm.primary { background: #0f766e; border: 1px solid #0f766e; color: #fff; border-radius: 6px; padding: 5px 10px; font-size: 12px; font-weight: 600; cursor: pointer; }
    .btn-arm { border: 1px solid #cbd5e1; background: #fff; color: #334155; border-radius: 6px; padding: 5px 10px; font-size: 12px; font-weight: 600; cursor: pointer; }
    .btn-arm.armed { background: #0f766e; border-color: #0f766e; color: #fff; }
  `]
})
export class GuardianRuleEditorComponent {
  @Input() rules: SecurityRule[] = [];
  @Output() saveRule = new EventEmitter<SecurityRule>();

  toggleEnabled(r: SecurityRule): void {
    r.isEnabled = !r.isEnabled;
    this.saveRule.emit(r);
  }
}
