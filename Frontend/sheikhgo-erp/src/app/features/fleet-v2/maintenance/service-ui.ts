import { ChangeDetectionStrategy, Component, Injectable, computed, inject, input, output, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ISSUE_CATEGORIES, RequestPriority } from '../../../core/models/maintenance.model';
import { fromLocalInput } from '../core/format';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';
import { MaintenanceApi } from './maintenance-api.service';
import * as M from './maintenance-models';

/** What a "+ Work order" button knows when it is pressed (from an issue, a prediction, a vehicle…). */
export interface WorkOrderPrefill {
  vehicleId?: number;
  serviceTypeName?: string;
  maintenanceType?: 'Preventive' | 'Corrective' | 'Emergency';
  priority?: RequestPriority;
  notes?: string;
}

/**
 * Shared state of the Service section, provided by ServiceLayoutComponent so every tab can open the
 * same two dialogs and ask the others to re-fetch after a change.
 */
@Injectable()
export class ServiceUi {
  readonly newWorkOrder = signal<WorkOrderPrefill | null>(null);
  readonly reportIssue = signal<{ vehicleId?: number } | null>(null);
  /** Bumped after any write so every open tab reloads. */
  readonly version = signal(0);
  changed(): void { this.version.update((v) => v + 1); }
}

const PRIORITIES: RequestPriority[] = ['Low', 'Medium', 'High', 'Critical'];

/* ---------------- New work order ---------------- */
@Component({
  selector: 'sg-new-work-order-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DialogComponent],
  template: `
    <sg-dialog title="New work order" (closed)="closed.emit()" width="min(640px, calc(100vw - 32px))">
      <p class="muted" style="margin:0;font-size:13px">It starts as <b>Requested</b>. A manager approves it, then you book the workshop. Nothing skips a stage.</p>
      <label class="field">Vehicle
        <select [(ngModel)]="vehicleId" name="v">
          <option [ngValue]="null">Choose a vehicle…</option>
          @for (v of vehicles(); track v.vehicleId) { <option [ngValue]="v.vehicleId">{{ v.registrationNumber || v.name }} · {{ v.name }}</option> }
        </select>
      </label>
      <div class="two">
        <label class="field">Service
          <input [(ngModel)]="serviceTypeName" name="st" list="sg-st" maxlength="150" placeholder="e.g. Engine oil &amp; filter" />
          <datalist id="sg-st">@for (s of serviceTypes(); track s.id) { <option [value]="s.name"></option> }</datalist>
        </label>
        <label class="field">Type
          <select [(ngModel)]="maintenanceType" name="mt"><option>Preventive</option><option>Corrective</option><option>Emergency</option></select>
        </label>
      </div>
      <div class="two">
        <label class="field">Priority
          <select [(ngModel)]="priority" name="p">@for (p of priorities; track p) { <option [value]="p">{{ p }}</option> }</select>
        </label>
        <label class="field">Workshop (optional)
          <select [(ngModel)]="workshopId" name="w"><option [ngValue]="null">Decide later</option>@for (w of workshops(); track w.id) { <option [ngValue]="w.id">{{ w.name }}</option> }</select>
        </label>
      </div>
      <div class="two">
        <label class="field">Start (optional)<input type="datetime-local" [(ngModel)]="start" name="sd" /></label>
        <label class="field">Estimate (optional)<input type="number" min="0" step="1" [(ngModel)]="estimate" name="e" /><span class="hint">Labour estimate; lines are added later</span></label>
      </div>
      <label class="field">Notes<textarea rows="3" [(ngModel)]="notes" name="n" maxlength="2000"></textarea></label>
      <ng-container foot>
        <button type="button" class="btn" (click)="closed.emit()">Cancel</button>
        <button type="button" class="btn primary" [disabled]="!vehicleId || !serviceTypeName.trim() || busy()" (click)="save()">{{ busy() ? 'Creating…' : 'Create work order' }}</button>
      </ng-container>
    </sg-dialog>`,
  styles: ['.two{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px}'],
})
export class NewWorkOrderDialogComponent {
  private api = inject(MaintenanceApi);
  private toast = inject(ToastService);
  prefill = input<WorkOrderPrefill>({});
  closed = output<void>();
  created = output<number>();

  vehicles = toSignal(this.api.vehicles(), { initialValue: [] });
  serviceTypes = toSignal(this.api.serviceTypes(), { initialValue: [] });
  workshops = toSignal(this.api.workshops(), { initialValue: [] });
  priorities = PRIORITIES;
  busy = signal(false);

  vehicleId: number | null = null;
  serviceTypeName = '';
  maintenanceType: 'Preventive' | 'Corrective' | 'Emergency' = 'Corrective';
  priority: RequestPriority = 'Medium';
  workshopId: number | null = null;
  start = '';
  estimate: number | null = null;
  notes = '';

  ngOnInit(): void {
    const p = this.prefill();
    this.vehicleId = p.vehicleId ?? null;
    this.serviceTypeName = p.serviceTypeName ?? '';
    this.maintenanceType = p.maintenanceType ?? 'Corrective';
    this.priority = p.priority ?? 'Medium';
    this.notes = p.notes ?? '';
  }

  save(): void {
    if (!this.vehicleId || !this.serviceTypeName.trim()) return;
    const st = this.serviceTypes().find((s) => s.name.toLowerCase() === this.serviceTypeName.trim().toLowerCase());
    this.busy.set(true);
    this.api.createWorkOrder({
      vehicleId: this.vehicleId,
      serviceTypeId: st?.id ?? null,
      serviceTypeName: this.serviceTypeName.trim(),
      maintenanceType: this.maintenanceType,
      priority: this.priority,
      workshopId: this.workshopId,
      // the API requires a start time for emergency jobs: "now" when none was picked
      startDate: this.start ? fromLocalInput(this.start) : this.maintenanceType === 'Emergency' ? new Date().toISOString() : null,
      laborCost: this.estimate && this.estimate > 0 ? this.estimate : 0,
      partsCost: 0,
      notes: this.notes.trim() || null,
    }).subscribe({
      next: (id) => { this.busy.set(false); this.toast.show('Work order created'); this.created.emit(id); },
      error: () => this.busy.set(false),
    });
  }
}

/* ---------------- Report an issue (maintenance request) ---------------- */
@Component({
  selector: 'sg-report-issue-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, DialogComponent],
  template: `
    <sg-dialog title="Report an issue" (closed)="closed.emit()">
      <p class="muted" style="margin:0;font-size:13px">Goes to the approval queue. Drivers report the same way from the driver app.</p>
      <label class="field">Vehicle
        <select [(ngModel)]="vehicleId" name="v">
          <option [ngValue]="null">Choose a vehicle…</option>
          @for (v of vehicles(); track v.vehicleId) { <option [ngValue]="v.vehicleId">{{ v.registrationNumber || v.name }} · {{ v.name }}</option> }
        </select>
      </label>
      <div class="two">
        <label class="field">Category<select [(ngModel)]="category" name="c">@for (c of categories; track c) { <option [value]="c">{{ c }}</option> }</select></label>
        <label class="field">Priority<select [(ngModel)]="priority" name="p">@for (p of priorities; track p) { <option [value]="p">{{ p }}</option> }</select></label>
      </div>
      <label class="check"><input type="checkbox" [(ngModel)]="breakdown" name="b" /> Vehicle has broken down (emergency)</label>
      @if (breakdown) { <label class="field">Where is it?<input [(ngModel)]="location" name="l" maxlength="300" /></label> }
      <label class="field">What is wrong?<textarea rows="4" [(ngModel)]="description" name="d" maxlength="2000"></textarea></label>
      <ng-container foot>
        <button type="button" class="btn" (click)="closed.emit()">Cancel</button>
        <button type="button" class="btn primary" [disabled]="!vehicleId || description.trim().length < 5 || busy()" (click)="save()">{{ busy() ? 'Sending…' : 'Report issue' }}</button>
      </ng-container>
    </sg-dialog>`,
  styles: ['.two{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px}'],
})
export class ReportIssueDialogComponent {
  private api = inject(MaintenanceApi);
  private toast = inject(ToastService);
  vehicle = input<number | undefined>(undefined);
  closed = output<void>();
  created = output<number>();

  vehicles = toSignal(this.api.vehicles(), { initialValue: [] });
  categories = ISSUE_CATEGORIES;
  priorities = PRIORITIES;
  busy = signal(false);
  vehicleId: number | null = null;
  category: string = 'Other';
  priority: RequestPriority = 'Medium';
  breakdown = false;
  location = '';
  description = '';

  ngOnInit(): void { this.vehicleId = this.vehicle() ?? null; }

  save(): void {
    if (!this.vehicleId) return;
    this.busy.set(true);
    this.api.createRequest({
      vehicleId: this.vehicleId,
      requestType: this.breakdown ? 'Breakdown' : 'Corrective',
      priority: this.breakdown && this.priority !== 'Critical' ? 'High' : this.priority,
      issueCategory: this.breakdown ? 'Breakdown' : this.category,
      description: this.description.trim(),
      breakdownLocation: this.breakdown ? this.location.trim() || null : null,
    }).subscribe({
      next: (id) => { this.busy.set(false); this.toast.show('Issue reported — it is in the approval queue'); this.created.emit(id); },
      error: () => this.busy.set(false),
    });
  }
}

/* ---------------- small presentational bits ---------------- */
@Component({
  selector: 'sg-source-chip',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="pill" [style.background]="m().bg" [style.color]="m().fg">{{ m().label }}</span>`,
})
export class SourceChipComponent {
  source = input.required<M.IssueSource>();
  m = computed(() => M.SOURCE_META[this.source()]);
}

@Component({
  selector: 'sg-sev-chip',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="pill sq" [style.background]="m().bg" [style.color]="m().fg">{{ severity() }}</span>`,
})
export class SeverityChipComponent {
  severity = input.required<M.IssueSeverity>();
  m = computed(() => M.SEVERITY_META[this.severity()] ?? M.SEVERITY_META.Low);
}

@Component({
  selector: 'sg-wo-status',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="pill" [style.background]="m().bg" [style.color]="m().fg">{{ m().label }}</span>`,
})
export class WorkOrderStatusComponent {
  status = input.required<string>();
  m = computed(() => M.WO_STATUS_META[this.status() as keyof typeof M.WO_STATUS_META] ?? { label: this.status(), bg: '#EEF1F0', fg: '#3D4A46' });
}
