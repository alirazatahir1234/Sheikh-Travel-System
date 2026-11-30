import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';
import { ServiceApi } from './service-api.service';
import { ProgramDetail, ProgramSummary, ProgramVehicle, SaveProgram, SaveProgramTask, VehicleOption } from './service.models';
import { TASK_TONE } from './service.util';

/** Design screen 5: service programs — tasks every km / months / engine hours, whichever first — and their vehicles. */
@Component({
  selector: 'sg-service-programs',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, DialogComponent],
  template: `
    <main class="page-body">
      <div class="row-sb">
        <p class="muted intro">A program is a reusable checklist of preventive tasks. Attach it to vehicles once; due points come from the live odometer and engine hours.</p>
        @if (canManage) { <button type="button" class="btn primary" (click)="edit(null)">+ New program</button> }
      </div>
      @if (error()) { <div class="banner bad" role="alert">{{ error() }}</div> }
      <div class="pg-grid">
        <aside class="list">
          @for (p of programs(); track p.id) {
            <button type="button" class="prog" [class.on]="p.id === selectedId()" (click)="select(p.id)">
              <b>{{ p.name }}</b>
              <span class="muted small">{{ p.taskCount }} tasks · {{ p.vehicleCount }} vehicles</span>
              <span class="small" [class.bad-t]="p.overdueCount > 0">{{ p.compliancePct == null ? 'No vehicles yet' : 'Compliance ' + p.compliancePct + '%' }}@if (p.overdueCount) { · {{ p.overdueCount }} overdue }</span>
            </button>
          } @empty { <div class="card card-pad muted small">No programs yet. Make one for each kind of vehicle (e.g. “Sedan city duty”).</div> }
        </aside>

        @if (detail(); as d) {
          <div class="col">
            <section class="card clip">
              <div class="row-sb pad"><div><h2>{{ d.name }} · tasks</h2><p class="muted small">Whichever comes first. “Due soon” warns early so the job can be planned.</p></div>
                @if (canManage) { <div class="actions"><button type="button" class="btn sm" (click)="edit(d)">Edit tasks</button><button type="button" class="btn sm ghost" (click)="remove(d)">Delete</button></div> }</div>
              <div class="tbl-wrap"><table class="tbl">
                <thead><tr><th>Task</th><th class="num">Every km</th><th class="num">Every months</th><th class="num">Every engine h</th><th>Due-soon alert</th><th>Parts kit</th></tr></thead>
                <tbody>@for (t of d.tasks; track t.id) {
                  <tr><td><b>{{ t.name }}</b>@if (t.note) { <div class="muted small">{{ t.note }}</div> }</td>
                    <td class="num">{{ n(t.everyKm) }}</td><td class="num">{{ n(t.everyMonths) }}</td><td class="num">{{ n(t.everyEngineHours) }}</td>
                    <td>{{ soon(t.dueSoonKm, t.dueSoonDays) }}</td><td>{{ t.partsKit ?? '—' }}</td></tr>
                } @empty { <tr><td colspan="6" class="empty">No tasks yet.</td></tr> }</tbody>
              </table></div>
            </section>

            <section class="card clip">
              <div class="row-sb pad"><h2>Vehicles on this program</h2>@if (canManage) { <button type="button" class="btn sm" (click)="openAttach()">Attach vehicles</button> }</div>
              <div class="tbl-wrap"><table class="tbl">
                <thead><tr><th>Vehicle</th><th>Next task</th><th>Progress to due</th><th>Due</th><th class="r">Action</th></tr></thead>
                <tbody>@for (v of d.vehicles; track v.vehicleId) {
                  <tr><td><b>{{ v.plate }}</b><div class="muted small">{{ v.model }}</div></td>
                    <td>{{ v.nextTask ?? '—' }}</td>
                    <td><div class="bar" role="img" [attr.aria-label]="v.progressPct + '% of the interval used'"><span [style.width.%]="v.progressPct" [style.background]="tone[v.status].fg"></span></div></td>
                    <td [style.color]="tone[v.status].fg" [class.strong]="v.status !== 'Upcoming'">{{ v.dueText }}</td>
                    <td class="r">
                      @if (v.openWorkOrderId) { <a class="btn sm" [routerLink]="['/fleet-v2/service/work-orders', v.openWorkOrderId]">Open WO</a> }
                      @else if (v.scheduleId && canManageWo && v.status !== 'Upcoming') { <button type="button" class="btn sm" (click)="plan(v)">Plan</button> }
                      @if (canManage) { <button type="button" class="btn sm ghost" [attr.aria-label]="'Remove ' + v.plate + ' from the program'" (click)="detach(d, v)">Remove</button> }
                    </td></tr>
                } @empty { <tr><td colspan="5" class="empty">No vehicles on this program yet.</td></tr> }</tbody>
              </table></div>
            </section>
          </div>
        } @else if (programs().length) { <div class="card card-pad muted">Choose a program.</div> }
      </div>
    </main>

    @if (editing(); as e) {
      <sg-dialog [title]="e.id ? 'Edit program' : 'New program'" width="min(860px, calc(100vw - 32px))" (closed)="editing.set(null)">
        <div class="two"><label class="field">Name<input [(ngModel)]="e.name" maxlength="150" /></label>
          <label class="field">Description<input [(ngModel)]="e.description" maxlength="500" /></label></div>
        <div class="tbl-wrap"><table class="tbl compact">
          <thead><tr><th>Task</th><th>Every km</th><th>Every months</th><th>Every engine h</th><th>Due soon km</th><th>Due soon days</th><th>Parts kit</th><th></th></tr></thead>
          <tbody>@for (t of e.tasks; track $index) {
            <tr><td><input [(ngModel)]="t.name" maxlength="150" aria-label="Task name" /></td>
              <td><input type="number" min="1" [(ngModel)]="t.everyKm" aria-label="Every km" /></td>
              <td><input type="number" min="1" [(ngModel)]="t.everyMonths" aria-label="Every months" /></td>
              <td><input type="number" min="1" [(ngModel)]="t.everyEngineHours" aria-label="Every engine hours" /></td>
              <td><input type="number" min="0" [(ngModel)]="t.dueSoonKm" aria-label="Due soon km" /></td>
              <td><input type="number" min="0" [(ngModel)]="t.dueSoonDays" aria-label="Due soon days" /></td>
              <td><input [(ngModel)]="t.partsKit" maxlength="300" aria-label="Parts kit" /></td>
              <td><button type="button" class="btn sm ghost" aria-label="Remove task" (click)="e.tasks.splice($index, 1)">×</button></td></tr>
          }</tbody></table></div>
        <button type="button" class="btn sm" (click)="e.tasks.push(blankTask())">+ Add task</button>
        @if (editProblem(e); as p) { <p class="err">{{ p }}</p> }
        <ng-container foot><button type="button" class="btn" (click)="editing.set(null)">Cancel</button>
          <button type="button" class="btn primary" [disabled]="busy() || !!editProblem(e)" (click)="saveProgram(e)">Save program</button></ng-container>
      </sg-dialog>
    }
    @if (attaching()) {
      <sg-dialog title="Attach vehicles" (closed)="attaching.set(false)">
        <p class="muted small">A vehicle can be on one program. Attaching moves it off its current one.</p>
        <div class="pick">@for (v of vehicles(); track v.vehicleId) {
          <label class="check"><input type="checkbox" [checked]="picked.has(v.vehicleId)" (change)="toggle(v.vehicleId)" /> {{ v.registrationNumber || v.vehicleCode || v.name }} <span class="muted small">{{ v.registrationNumber ? v.name : '' }}</span></label>
        }</div>
        <ng-container foot><button type="button" class="btn" (click)="attaching.set(false)">Cancel</button>
          <button type="button" class="btn primary" [disabled]="busy() || picked.size === 0" (click)="attach()">Attach {{ picked.size || '' }}</button></ng-container>
      </sg-dialog>
    }`,
  styles: [`
    .row-sb{display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap}.row-sb h2{margin:0}.intro{margin:0;font-size:13px;max-width:720px}
    .pg-grid{display:grid;grid-template-columns:280px minmax(0,1fr);gap:16px;align-items:start}@media (max-width:900px){.pg-grid{grid-template-columns:minmax(0,1fr)}}
    .list{display:flex;flex-direction:column;gap:8px}
    .prog{text-align:left;display:flex;flex-direction:column;gap:3px;padding:12px 14px;border-radius:var(--radius-md);border:1.5px solid var(--sg-line);background:#fff;cursor:pointer;font:inherit;color:inherit}
    .prog.on{border-color:var(--sg-primary);background:var(--sg-selected)}
    .col{display:flex;flex-direction:column;gap:16px}.clip{overflow:hidden}.pad{padding:14px 16px}.small{font-size:12px}.r{text-align:right;white-space:nowrap}.strong{font-weight:700}
    .bad-t{color:var(--bad-fg);font-weight:600}.actions{display:flex;gap:6px}
    .bar{height:8px;border-radius:99px;background:var(--sg-line-3);min-width:120px}.bar span{display:block;height:8px;border-radius:99px}
    .two{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1fr);gap:10px}.two input,.two select{min-width:0;width:100%;box-sizing:border-box}.compact input{width:100%;min-width:70px;height:30px;border:1px solid var(--sg-line-2);border-radius:6px;padding:0 6px}
    .err{color:var(--bad-fg);font-size:12px;margin:6px 0 0}.pick{max-height:320px;overflow:auto;display:flex;flex-direction:column}.check{display:flex;gap:8px;align-items:center;min-height:36px;font-size:13px}
  `],
})
export class ServiceProgramsPage {
  private readonly api = inject(ServiceApi);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);
  readonly canManage = this.auth.hasPermission('Maintenance.Manage');
  readonly canManageWo = this.auth.hasPermission('Maintenance.WorkOrder.Manage');
  readonly tone = TASK_TONE;
  readonly programs = signal<ProgramSummary[]>([]);
  readonly selectedId = signal<number | null>(null);
  readonly detail = signal<ProgramDetail | null>(null);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);
  readonly editing = signal<(SaveProgram & { id: number | null; tasks: SaveProgramTask[] }) | null>(null);
  readonly attaching = signal(false);
  readonly vehicles = signal<VehicleOption[]>([]);
  picked = new Set<number>();
  private readonly firstId = computed(() => this.programs()[0]?.id ?? null);

  constructor() { effect(() => { this.tenant.version(); untracked(() => this.loadList()); }); }

  loadList(keep?: number): void {
    this.error.set(null);
    this.api.programs().subscribe({
      next: (p) => { this.programs.set(p); const id = keep ?? this.selectedId() ?? this.firstId(); if (id && p.some((x) => x.id === id)) this.select(id); else { this.selectedId.set(null); this.detail.set(null); } },
      error: (e) => this.error.set(apiErrorMessage(e)),
    });
  }

  select(id: number): void {
    this.selectedId.set(id);
    this.api.program(id).subscribe({ next: (d) => this.detail.set(d), error: (e) => this.error.set(apiErrorMessage(e)) });
  }

  blankTask(): SaveProgramTask { return { id: null, name: '', everyKm: null, everyMonths: null, everyEngineHours: null, dueSoonKm: null, dueSoonDays: null, partsKit: null, note: null }; }

  edit(d: ProgramDetail | null): void {
    this.editing.set(d
      ? { id: d.id, name: d.name, description: d.description, tasks: d.tasks.map((t) => ({ ...t })) }
      : { id: null, name: '', description: '', tasks: [this.blankTask()] });
  }

  editProblem(e: SaveProgram): string | null {
    if (!e.name.trim()) return 'Name the program.';
    if (!e.tasks.length) return 'Add at least one task.';
    if (e.tasks.some((t) => !t.name.trim())) return 'Name every task.';
    if (e.tasks.some((t) => !(Number(t.everyKm) > 0 || Number(t.everyMonths) > 0 || Number(t.everyEngineHours) > 0))) return 'Give every task an interval: km, months or engine hours.';
    return null;
  }

  saveProgram(e: SaveProgram & { id: number | null }): void {
    const body: SaveProgram = { name: e.name.trim(), description: e.description?.trim() || null, tasks: e.tasks.map((t) => ({
      id: t.id ?? null, name: t.name.trim(), everyKm: pos(t.everyKm), everyMonths: pos(t.everyMonths), everyEngineHours: pos(t.everyEngineHours),
      dueSoonKm: pos(t.dueSoonKm), dueSoonDays: pos(t.dueSoonDays), partsKit: t.partsKit?.trim() || null, note: t.note?.trim() || null })) };
    this.busy.set(true);
    const done = (id: number) => { this.busy.set(false); this.editing.set(null); this.toast.show('Program saved'); this.loadList(id); };
    const fail = (err: unknown) => { this.busy.set(false); this.toast.error(apiErrorMessage(err)); };
    if (e.id) this.api.updateProgram(e.id, body).subscribe({ next: () => done(e.id!), error: fail });
    else this.api.createProgram(body).subscribe({ next: done, error: fail });
  }

  remove(d: ProgramDetail): void {
    if (!confirm(`Delete “${d.name}”? Its vehicles stop getting these tasks.`)) return;
    this.api.deleteProgram(d.id).subscribe({ next: () => { this.toast.show('Program deleted'); this.selectedId.set(null); this.loadList(); }, error: (e) => this.toast.error(apiErrorMessage(e)) });
  }

  openAttach(): void {
    this.picked = new Set(); this.attaching.set(true);
    this.api.vehicles().subscribe({ next: (v) => this.vehicles.set(v.filter((x) => !this.detail()?.vehicles.some((d) => d.vehicleId === x.vehicleId))), error: () => this.vehicles.set([]) });
  }
  toggle(id: number): void { this.picked.has(id) ? this.picked.delete(id) : this.picked.add(id); }
  attach(): void {
    const d = this.detail(); if (!d) return;
    this.busy.set(true);
    this.api.attachVehicles(d.id, [...this.picked]).subscribe({
      next: (n) => { this.busy.set(false); this.attaching.set(false); this.toast.show(n === 1 ? '1 vehicle attached' : `${n} vehicles attached`); this.loadList(d.id); },
      error: (e) => { this.busy.set(false); this.toast.error(apiErrorMessage(e)); },
    });
  }
  detach(d: ProgramDetail, v: ProgramVehicle): void {
    this.api.detachVehicle(d.id, v.vehicleId).subscribe({ next: () => { this.toast.show(`${v.plate} removed from the program`); this.loadList(d.id); }, error: (e) => this.toast.error(apiErrorMessage(e)) });
  }
  plan(v: ProgramVehicle): void {
    if (!v.scheduleId) return;
    this.api.createFor('Schedule', v.scheduleId).subscribe({ next: (id) => void this.router.navigate(['/fleet-v2/service/work-orders', id]), error: (e) => this.toast.error(apiErrorMessage(e)) });
  }

  n(v: number | null): string { return v == null ? '—' : v.toLocaleString('en-US'); }
  soon(km: number | null, days: number | null): string {
    const bits = [km ? `${km.toLocaleString('en-US')} km` : null, days ? `${days} days` : null].filter(Boolean);
    return bits.length ? bits.join(' / ') : 'Default';
  }
}

function pos(v: unknown): number | null { const n = Number(v); return v == null || v === '' || !(n > 0) ? null : n; }
