import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Observable } from 'rxjs';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { MaintenanceScheduleListItem } from '../../../core/models/maintenance.model';
import { queryParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';
import { MaintenanceApi, dueText } from './maintenance-api.service';
import * as M from './maintenance-models';
import { ServiceUi } from './service-ui';

interface TaskDraft { serviceTypeName: string; intervalKm: number | null; intervalDays: number | null; intervalEngineHours: number | null; priority: string; }

const blankTask = (): TaskDraft => ({ serviceTypeName: '', intervalKm: null, intervalDays: null, intervalEngineHours: null, priority: 'Medium' });

/** Service programs (design: PmPrograms artboard) + every PM schedule in the fleet. */
@Component({
  selector: 'sg-service-programs',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, DialogComponent],
  template: `
    <main class="page-body">
      <div class="intro">
        <div><h2 class="h2">Service programs</h2>
          <span class="muted s">A program is a reusable checklist of PM tasks. Attach it to vehicles once; each task is due on whichever interval comes first.</span></div>
        @if (api.can('manage')) { <button type="button" class="btn primary" (click)="openEditor(null)" [disabled]="tenant.readOnly()">+ New program</button> }
      </div>

      <div class="split">
        <aside class="progs">
          @for (p of programs(); track p.id) {
            <button type="button" class="prog" [class.sel]="p.id === selId()" (click)="select(p.id)">
              <b>{{ p.name }}</b>
              <span class="sub">{{ p.tasks.length }} task{{ p.tasks.length === 1 ? '' : 's' }} · {{ p.vehicleCount }} vehicle{{ p.vehicleCount === 1 ? '' : 's' }}</span>
              <span class="s" [class.warn-t]="(p.compliancePctNow ?? 100) < 90" [class.ok-t]="(p.compliancePctNow ?? 100) >= 90"><b>Compliance {{ p.compliancePctNow == null ? '—' : p.compliancePctNow + '%' }}</b>{{ p.overdueNow ? ' · ' + p.overdueNow + ' overdue' : '' }}</span>
            </button>
          } @empty {
            <div class="card card-pad muted s">No programs yet. Create one — e.g. “Sedan city duty”: oil every 5,000 km or 6 months, tyres every 10,000 km.</div>
          }
        </aside>

        @if (detail(); as d) {
          <div class="right">
            <section class="card clip">
              <div class="sec-head">
                <div><h2>{{ d.program.name }} · tasks</h2><span class="sub">{{ d.program.description || 'Whichever comes first. “Due soon” warns early so the job can be planned, not rushed.' }}</span></div>
                @if (api.can('manage')) { <button type="button" class="btn sm" (click)="openEditor(d.program)" [disabled]="tenant.readOnly()">Edit program</button> }
              </div>
              <div class="tbl-wrap"><table class="tbl" style="min-width:600px">
                <thead><tr><th>Task</th><th>Every km</th><th>Every days</th><th>Every engine h</th><th>Priority</th></tr></thead>
                <tbody>
                  @for (t of d.program.tasks; track t.id) {
                    <tr><td><b>{{ t.serviceTypeName }}</b></td><td class="num">{{ n(t.intervalKm) }}</td><td class="num">{{ n(t.intervalDays) }}</td><td class="num">{{ n(t.intervalEngineHours) }}</td><td>{{ t.priority }}</td></tr>
                  }
                </tbody>
              </table></div>
            </section>

            <section class="card clip">
              <div class="sec-head"><h2>Vehicles on this program</h2>
                @if (api.can('manage')) { <button type="button" class="btn sm" (click)="openAttach()" [disabled]="tenant.readOnly()">Attach vehicles</button> }</div>
              <div class="tbl-wrap"><table class="tbl" style="min-width:640px">
                <thead><tr><th>Vehicle</th><th>Next task</th><th style="width:30%">Progress to due</th><th>Due</th><th class="r">Action</th></tr></thead>
                <tbody>
                  @for (v of d.vehicles; track v.vehicleId) {
                    <tr>
                      <td><a class="strong" [routerLink]="['/fleet-v2/service/vehicles', v.vehicleId]">{{ v.vehicleRegistration || v.vehicleName }}</a></td>
                      <td>{{ v.nextTask || '—' }}</td>
                      <td><div class="bar"><div [style.width.%]="progress(v)" [style.background]="color(v.status)"></div></div></td>
                      <td><b [style.color]="color(v.status)">{{ due(v) }}</b></td>
                      <td class="r">@if (v.scheduleId && v.status !== 'Upcoming' && api.can('workOrder')) {
                        <button type="button" class="btn sm" [disabled]="busy() === v.scheduleId || tenant.readOnly()" (click)="woFromSchedule(v.scheduleId)">Create WO</button>
                      } @else { <a class="btn sm" [routerLink]="['/fleet-v2/service/vehicles', v.vehicleId]">View</a> }</td>
                    </tr>
                  } @empty { <tr><td colspan="5" class="empty">No vehicles yet. Attach vehicles to create their PM schedules.</td></tr> }
                </tbody>
              </table></div>
            </section>

            <section class="card card-pad auto">
              <div class="spacer"><b>Auto-draft work orders</b>
                <div class="muted s">When a task becomes “due soon”, a draft work order is prepared for approval. Nothing is booked without a manager.</div></div>
              <span class="pill" [class.ok]="d.program.autoDraftWorkOrders" [class.neutral]="!d.program.autoDraftWorkOrders">{{ d.program.autoDraftWorkOrders ? 'On · needs approval' : 'Off' }}</span>
            </section>
          </div>
        }
      </div>

      <section class="card clip">
        <div class="sec-head">
          <div><h2>All PM schedules</h2><span class="sub">Every vehicle task, with or without a program</span></div>
          <div class="chips">
            @for (f of schedFilters; track f.key) { <button type="button" class="chip" [attr.aria-pressed]="schedFilter() === f.key" (click)="schedFilter.set(f.key)">{{ f.label }}</button> }
          </div>
        </div>
        <div class="tbl-wrap"><table class="tbl" style="min-width:760px">
          <thead><tr><th>Vehicle</th><th>Task</th><th>Every</th><th>Next due</th><th>Status</th><th class="r">Action</th></tr></thead>
          <tbody>
            @for (s of schedules(); track s.id) {
              <tr>
                <td><a class="strong" [routerLink]="['/fleet-v2/service/vehicles', s.vehicleId]">{{ s.vehicleRegistration || s.vehicleName }}</a></td>
                <td>{{ s.serviceTypeName }}</td><td>{{ s.intervalValue }} {{ unit(s.intervalType) }}</td>
                <td>{{ schedDue(s) }}</td>
                <td><span class="pill sq" [class.bad]="s.status === 'Overdue'" [class.warn]="s.status === 'DueSoon'" [class.ok]="s.status === 'Upcoming'">{{ s.status === 'DueSoon' ? 'Due soon' : s.status }}</span></td>
                <td class="r">@if (s.status !== 'Upcoming' && api.can('workOrder')) {
                  <button type="button" class="btn sm" [disabled]="busy() === s.id || tenant.readOnly()" (click)="woFromSchedule(s.id)">Create WO</button> }</td>
              </tr>
            } @empty { <tr><td colspan="6" class="empty">No schedules{{ schedFilter() === 'all' ? '' : ' in this state' }}.</td></tr> }
          </tbody>
        </table></div>
      </section>
    </main>

    @if (editorOpen()) {
      <sg-dialog [title]="editId ? 'Edit program' : 'New service program'" (closed)="editorOpen.set(false)" width="min(880px, calc(100vw - 32px))">
        <div class="two">
          <label class="field">Name<input [(ngModel)]="pName" name="pn" maxlength="150" placeholder="e.g. Sedan city duty" /></label>
          <label class="field">Description<input [(ngModel)]="pDesc" name="pd" maxlength="500" /></label>
        </div>
        <label class="check"><input type="checkbox" [(ngModel)]="pAuto" name="pa" /> Auto-draft work orders when a task is due soon (manager approval still needed)</label>
        <div class="tbl-wrap"><table class="tbl ed">
          <thead><tr><th>Task</th><th>Every km</th><th>Every days</th><th>Every engine h</th><th>Priority</th><th></th></tr></thead>
          <tbody>
            @for (t of tasks(); track $index; let i = $index) {
              <tr>
                <td><input class="in" [(ngModel)]="t.serviceTypeName" [name]="'tn' + i" list="sg-st2" maxlength="150" placeholder="Engine oil & filter" /></td>
                <td><input class="in n" type="number" min="1" [(ngModel)]="t.intervalKm" [name]="'tk' + i" /></td>
                <td><input class="in n" type="number" min="1" [(ngModel)]="t.intervalDays" [name]="'td' + i" /></td>
                <td><input class="in n" type="number" min="1" [(ngModel)]="t.intervalEngineHours" [name]="'th' + i" /></td>
                <td><select class="select sm" [(ngModel)]="t.priority" [name]="'tp' + i"><option>Low</option><option>Medium</option><option>High</option><option>Critical</option></select></td>
                <td><button type="button" class="btn sm ghost" aria-label="Remove task" (click)="removeTask(i)">×</button></td>
              </tr>
            }
          </tbody>
        </table></div>
        <datalist id="sg-st2">@for (s of serviceTypes(); track s.id) { <option [value]="s.name"></option> }</datalist>
        <button type="button" class="btn sm dashed" (click)="addTask()">+ Add task</button>
        @if (editorError()) { <div class="banner bad">{{ editorError() }}</div> }
        <ng-container foot><button type="button" class="btn" (click)="editorOpen.set(false)">Cancel</button>
          <button type="button" class="btn primary" [disabled]="saving()" (click)="saveProgram()">{{ saving() ? 'Saving…' : 'Save program' }}</button></ng-container>
      </sg-dialog>
    }

    @if (attachOpen()) {
      <sg-dialog title="Attach vehicles" (closed)="attachOpen.set(false)">
        <p class="muted s" style="margin:0">Each vehicle gets one schedule per task interval, counted from its current odometer. Tasks it already has are skipped.</p>
        <label class="search"><input type="search" placeholder="Filter vehicles" [ngModel]="attachFilter()" (ngModelChange)="attachFilter.set($event)" name="af" /></label>
        <div class="vlist">
          @for (v of attachable(); track v.vehicleId) {
            <label class="check"><input type="checkbox" [checked]="picked().has(v.vehicleId)" (change)="toggle(v.vehicleId)" /> {{ v.registrationNumber || v.name }} <span class="muted">· {{ v.name }}</span></label>
          } @empty { <span class="muted s">No vehicles.</span> }
        </div>
        <ng-container foot><button type="button" class="btn" (click)="attachOpen.set(false)">Cancel</button>
          <button type="button" class="btn primary" [disabled]="!picked().size || saving()" (click)="attach()">Attach {{ picked().size || '' }}</button></ng-container>
      </sg-dialog>
    }`,
  styles: [`
    .s{font-size:13px}.sub{font-size:12px;color:var(--sg-muted)}.r{text-align:right}
    .intro{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:flex-end;gap:10px}.intro .h2{font-size:18px;margin:0 0 4px}
    .split{display:flex;flex-wrap:wrap;gap:16px;align-items:flex-start}.progs{flex:1 1 260px;min-width:0;display:flex;flex-direction:column;gap:8px}
    .prog{text-align:left;cursor:pointer;display:flex;flex-direction:column;gap:4px;padding:12px 14px;border-radius:12px;border:1.5px solid var(--sg-line);background:#fff;color:var(--sg-ink)}
    .prog.sel{border-color:var(--sg-primary);background:#F2FAF7}
    .right{flex:999 1 620px;min-width:0;display:flex;flex-direction:column;gap:16px}
    .clip{overflow:hidden}.sec-head{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:10px;padding:14px 16px}
    .chips{display:flex;flex-wrap:wrap;gap:6px}
    .bar{height:10px;border-radius:99px;background:var(--sg-line-3)}.bar div{height:10px;border-radius:99px}
    .auto{display:flex;flex-wrap:wrap;gap:12px;align-items:center;border-color:#D9CFF5;background:#FAF8FF}
    .warn-t{color:var(--warn-fg)}.ok-t{color:#0F5546}
    .two{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:12px}
    .ed td{padding:6px}.in{height:34px;border:1px solid var(--sg-line-2);border-radius:8px;padding:0 8px;width:100%;min-width:90px}.in.n{width:100px}
    .vlist{display:flex;flex-direction:column;gap:8px;max-height:320px;overflow:auto}
  `],
})
export class ServiceProgramsPage {
  api = inject(MaintenanceApi);
  tenant = inject(TenantService);
  private ui = inject(ServiceUi);
  private toast = inject(ToastService);
  private router = inject(Router);
  private programParam = queryParam('program');

  programs = signal<M.MaintenanceProgram[]>([]);
  selId = signal<number | null>(null);
  detail = signal<M.MaintenanceProgramDetail | null>(null);
  allSchedules = signal<MaintenanceScheduleListItem[]>([]);
  schedFilter = signal<'attention' | 'Overdue' | 'DueSoon' | 'all'>('attention');
  schedFilters = [
    { key: 'attention' as const, label: 'Needs attention' }, { key: 'Overdue' as const, label: 'Overdue' },
    { key: 'DueSoon' as const, label: 'Due soon' }, { key: 'all' as const, label: 'All' },
  ];
  busy = signal<number | null>(null);
  saving = signal(false);
  serviceTypes = toSignal(this.api.serviceTypes(), { initialValue: [] });
  vehicles = toSignal(this.api.vehicles(), { initialValue: [] });

  editorOpen = signal(false);
  editorError = signal<string | null>(null);
  editId: number | null = null;
  pName = ''; pDesc = ''; pAuto = false;
  tasks = signal<TaskDraft[]>([]);

  attachOpen = signal(false);
  attachFilter = signal('');
  picked = signal<Set<number>>(new Set());

  schedules = computed(() => {
    const f = this.schedFilter();
    return this.allSchedules().filter((s) => f === 'all' || (f === 'attention' ? s.status !== 'Upcoming' : s.status === f));
  });

  constructor() {
    effect(() => { this.tenant.version(); this.ui.version(); untracked(() => this.load()); });
  }

  load(): void {
    this.api.programs().subscribe((p) => {
      this.programs.set(p);
      const want = this.selId() ?? (Number(this.programParam()) || null);
      const id = p.some((x) => x.id === want) ? want : p[0]?.id ?? null;
      this.select(id);
    });
    this.api.schedules().subscribe((s) => this.allSchedules.set(s ?? []));
  }

  select(id: number | null): void {
    this.selId.set(id);
    if (!id) { this.detail.set(null); return; }
    this.api.program(id).subscribe((d) => this.detail.set(d));
  }

  n(v: number | null): string { return v == null ? '—' : v.toLocaleString('en-US'); }
  color(s: M.ScheduleState): string { return s === 'Overdue' ? '#B42318' : s === 'DueSoon' ? '#B54708' : '#17735F'; }
  due(v: M.MaintenanceProgramVehicle): string { return dueText(v); }
  schedDue(s: MaintenanceScheduleListItem): string { return dueText({ nextDueMileage: s.nextServiceMileage, currentMileage: s.currentMileage, nextDueDate: s.dueDate }); }
  unit(t: string): string { const x = t.toLowerCase(); return x.includes('mileage') ? 'km' : x.includes('engine') ? 'engine h' : x.includes('month') ? 'months' : 'days'; }

  /** Share of the interval used, from the program task interval (km if known, else days). */
  progress(v: M.MaintenanceProgramVehicle): number {
    if (v.status === 'Overdue') return 100;
    const task = this.detail()?.program.tasks.find((t) => t.serviceTypeName === v.nextTask);
    if (task?.intervalKm && v.nextDueMileage != null) {
      return Math.max(3, Math.min(100, Math.round((1 - (v.nextDueMileage - v.currentMileage) / task.intervalKm) * 100)));
    }
    if (task?.intervalDays && v.nextDueDate) {
      const left = (new Date(v.nextDueDate).getTime() - Date.now()) / 86_400_000;
      return Math.max(3, Math.min(100, Math.round((1 - left / task.intervalDays) * 100)));
    }
    return v.status === 'DueSoon' ? 85 : 30;
  }

  woFromSchedule(scheduleId: number): void {
    this.busy.set(scheduleId);
    this.api.workOrderFromSchedule(scheduleId).subscribe({
      next: (id) => { this.busy.set(null); this.ui.changed(); void this.router.navigate(['/fleet-v2/service/work-orders', id]); },
      error: () => this.busy.set(null),
    });
  }

  openEditor(p: M.MaintenanceProgram | null): void {
    this.editId = p?.id ?? null;
    this.pName = p?.name ?? '';
    this.pDesc = p?.description ?? '';
    this.pAuto = p?.autoDraftWorkOrders ?? false;
    this.tasks.set(p?.tasks.length
      ? p.tasks.map((t) => ({ serviceTypeName: t.serviceTypeName, intervalKm: t.intervalKm, intervalDays: t.intervalDays, intervalEngineHours: t.intervalEngineHours, priority: t.priority }))
      : [blankTask()]);
    this.editorError.set(null);
    this.editorOpen.set(true);
  }

  addTask(): void { this.tasks.update((l) => [...l, blankTask()]); }
  removeTask(i: number): void { this.tasks.update((l) => l.filter((_, j) => j !== i)); }

  saveProgram(): void {
    const tasks = this.tasks().filter((t) => t.serviceTypeName.trim());
    if (!this.pName.trim()) { this.editorError.set('Give the program a name.'); return; }
    if (!tasks.length) { this.editorError.set('Add at least one task.'); return; }
    const bad = tasks.find((t) => !(t.intervalKm || t.intervalDays || t.intervalEngineHours));
    if (bad) { this.editorError.set(`“${bad.serviceTypeName}” needs at least one interval (km, days or engine hours).`); return; }
    const body: M.SaveMaintenanceProgram = {
      name: this.pName.trim(), description: this.pDesc.trim() || null, autoDraftWorkOrders: this.pAuto,
      tasks: tasks.map((t) => ({
        serviceTypeName: t.serviceTypeName.trim(),
        intervalKm: t.intervalKm || null, intervalDays: t.intervalDays || null, intervalEngineHours: t.intervalEngineHours || null,
        priority: t.priority || null,
      })),
    };
    this.saving.set(true);
    const call: Observable<number | boolean> = this.editId ? this.api.updateProgram(this.editId, body) : this.api.createProgram(body);
    call.subscribe({
      next: (r) => {
        this.saving.set(false); this.editorOpen.set(false);
        this.toast.show(this.editId ? 'Program saved' : 'Program created — attach vehicles next');
        if (!this.editId && typeof r === 'number') this.selId.set(r);
        this.ui.changed();
      },
      error: () => this.saving.set(false),
    });
  }

  attachable = computed(() => {
    const on = new Set((this.detail()?.vehicles ?? []).map((v) => v.vehicleId));
    const q = this.attachFilter().trim().toLowerCase();
    return this.vehicles().filter((v) => !on.has(v.vehicleId) && (!q || `${v.registrationNumber ?? ''} ${v.name}`.toLowerCase().includes(q)));
  });

  openAttach(): void { this.picked.set(new Set()); this.attachFilter.set(''); this.attachOpen.set(true); }
  toggle(id: number): void { this.picked.update((s) => { const n = new Set(s); if (n.has(id)) n.delete(id); else n.add(id); return n; }); }

  attach(): void {
    const id = this.selId(); if (!id) return;
    this.saving.set(true);
    this.api.attachProgram(id, [...this.picked()]).subscribe({
      next: (r) => {
        this.saving.set(false); this.attachOpen.set(false);
        this.toast.show(`${r.vehiclesAttached} vehicle${r.vehiclesAttached === 1 ? '' : 's'} attached · ${r.schedulesCreated} schedules created${r.schedulesAlreadyPresent ? ` · ${r.schedulesAlreadyPresent} already there` : ''}`);
        this.ui.changed();
      },
      error: () => this.saving.set(false),
    });
  }
}
