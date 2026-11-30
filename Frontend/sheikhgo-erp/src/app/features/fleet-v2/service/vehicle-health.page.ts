import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { SgDatePipe } from '../core/format';
import { routeParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';
import { ServiceApi } from './service-api.service';
import { TimelineKind, VehicleHealth } from './service.models';
import { MoneyPipe, TASK_TONE, healthTone, kmText } from './service.util';

/** Design screen 3: one vehicle's health — score, component life, timeline, PM schedule, cost, warranty and compliance. */
@Component({
  selector: 'sg-service-vehicle-health',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DecimalPipe, FormsModule, RouterLink, MoneyPipe, SgDatePipe, DialogComponent],
  template: `
    <main class="page-body">
      @if (error()) { <div class="banner bad" role="alert">{{ error() }}</div> }
      @if (h(); as v) {
        <div class="crumb"><a routerLink="/fleet-v2/vehicles/register">Vehicles</a> / {{ v.plate }} / Maintenance</div>
        <div class="card head">
          <svg width="96" height="96" viewBox="0 0 96 96" role="img" [attr.aria-label]="v.score == null ? 'No health score yet' : 'Health score ' + v.score + ' of 100'">
            <circle cx="48" cy="48" r="40" fill="none" stroke="#EEF1F0" stroke-width="10"/>
            @if (v.score != null) { <circle cx="48" cy="48" r="40" fill="none" [attr.stroke]="tone(v.score).fg" stroke-width="10" stroke-linecap="round" [attr.stroke-dasharray]="dash(v.score)" transform="rotate(-90 48 48)"/> }
            <text x="48" y="55" text-anchor="middle" font-size="24" font-weight="800" fill="#14201E">{{ v.score ?? '—' }}</text>
          </svg>
          <div class="who">
            <div class="title-row"><h1>{{ v.plate }}</h1>
              @if (v.outOfService) { <span class="pill sq bad">In the workshop</span> } @else if (v.serviceOverdue) { <span class="pill sq warn-p">Service overdue</span> }</div>
            <span class="muted2">{{ v.model }}@if (v.vehicleCode) { · {{ v.vehicleCode }} }@if (v.branchName) { · {{ v.branchName }} }@if (v.driverName) { · Driver {{ v.driverName }} }</span>
            <div class="facts">
              <span>Odometer <b>{{ km(v.odometer) }}</b></span>
              @if (v.engineHours > 0) { <span>Engine hours <b>{{ v.engineHours | number: '1.0-0' }} h</b></span> }
              <span>Avg <b>{{ v.kmPerDay == null ? '—' : v.kmPerDay + ' km/day' }}</b></span>
              <span>Cost per km <b>{{ v.costPerKm == null ? '—' : (v.costPerKm | money: v.currencyCode) }}</b></span>
            </div>
          </div>
          @if (canManageWo) { <a class="btn primary" routerLink="/fleet-v2/service/requests" [queryParams]="{ new: 1 }">+ Work order</a> }
        </div>

        <section class="lifes">
          @for (c of v.components; track c.component) {
            <div class="card lf">
              <div class="row-sb small"><b>{{ c.component === 'Oil' ? 'Engine oil' : c.component }}</b><b [style.color]="tone(c.health).fg">{{ c.health == null ? '—' : c.health + '%' }}</b></div>
              <div class="bar"><span [style.width.%]="c.health ?? 0" [style.background]="tone(c.health).fg"></span></div>
              <span class="small muted">{{ c.note }}</span>
            </div>
          }
        </section>

        <div class="vh-grid">
          <section class="card card-pad">
            <div class="row-sb"><h2>Maintenance timeline</h2><span class="muted small">Service, faults, inspections, predictions</span></div>
            @for (t of v.timeline; track $index) {
              <div class="tl"><span class="tdot" [style.background]="dot(t.kind)"></span>
                <div class="tbody"><div class="row-sb"><b class="small14">{{ t.title }}</b><span class="muted small">{{ t.at | sgDate: 'd MMM yyyy' }}</span></div>
                  @if (t.detail) { <span class="small muted2">{{ t.detail }}</span> }
                  @if (t.workOrderId) { <a class="small" [routerLink]="['/fleet-v2/service/work-orders', t.workOrderId]">Open work order</a> }</div></div>
            } @empty { <p class="muted small">No history yet.</p> }
          </section>

          <div class="col">
            <section class="card clip">
              <div class="row-sb pad"><h2>PM schedule{{ v.programName ? ' · ' + v.programName : '' }}</h2><a class="small" routerLink="/fleet-v2/service/programs">Programs →</a></div>
              <div class="tbl-wrap"><table class="tbl"><thead><tr><th>Task</th><th>Every</th><th>Last done</th><th>Next due</th><th>Status</th></tr></thead>
                <tbody>@for (t of v.tasks; track t.scheduleId) {
                  <tr><td>{{ t.task }}</td><td>{{ t.every }}</td><td>{{ t.lastDone }}</td><td>{{ t.nextDue }}</td>
                    <td [style.color]="taskTone[t.status].fg" class="strong">@if (t.openWorkOrderId) { <a [routerLink]="['/fleet-v2/service/work-orders', t.openWorkOrderId]">In work order</a> } @else { {{ taskTone[t.status].label }} }</td></tr>
                } @empty { <tr><td colspan="5" class="empty">No preventive tasks. Attach a program in Schedules.</td></tr> }</tbody></table></div>
            </section>

            <section class="card card-pad">
              <h2>Cost · lifetime</h2>
              <div class="costs">
                <span>Total <b>{{ v.cost.total | money: v.currencyCode }}</b></span>
                <span>Preventive <b>{{ pct(v.cost.preventive, v.cost.total) }}</b></span>
                <span>Unplanned <b>{{ pct(v.cost.unplanned, v.cost.total) }}</b></span>
                <span>Last 90 days <b>{{ v.cost.last90Days | money: v.currencyCode }}</b></span>
              </div>
              @if (v.cost.bySystem.length) {
                <div class="split" role="img" [attr.aria-label]="'Spend by system'">@for (s of v.cost.bySystem; track s.name) { <span [style.width.%]="share(s.amount, v.cost.total)" [style.background]="splitColor($index)"></span> }</div>
                <div class="small muted2 keys">@for (s of v.cost.bySystem; track s.name) { <span><span class="sw" [style.background]="splitColor($index)"></span>{{ s.name }} {{ pct(s.amount, v.cost.total) }}</span> }</div>
              }
            </section>

            <section class="card card-pad">
              <div class="row-sb"><h2>Warranty & compliance</h2>@if (canManage) { <button type="button" class="btn sm" (click)="openProfile()">Edit</button> }</div>
              <div class="kv"><span>Manufacturer warranty</span><b>{{ v.profile.warrantyUntil ? ('Valid to ' + (v.profile.warrantyUntil | sgDate: 'MMM yyyy')) : 'Not entered' }}{{ v.profile.warrantyKm ? ' · ' + km(v.profile.warrantyKm) : '' }}</b></div>
              @for (c of v.compliance; track c.name) {
                <div class="kv"><span>{{ c.name }}</span><b [class.warn-t]="c.status === 'Expiring'" [class.bad-t]="c.status === 'Expired'">{{ c.expiresOn ? (c.status === 'Expired' ? 'Expired ' : 'Expires ') + (c.expiresOn | sgDate: 'd MMM yyyy') : 'No expiry' }}</b></div>
              }
              @if (v.profile.resaleValue) { <div class="kv"><span>Resale value</span><b>{{ v.profile.resaleValue | money: v.currencyCode }}</b></div> }
            </section>
          </div>
        </div>
      } @else if (!error()) { <div class="card card-pad muted">Loading…</div> }
    </main>

    @if (profileOpen()) {
      <sg-dialog title="Warranty & resale value" (closed)="profileOpen.set(false)">
        <label class="field">Warranty valid to<input type="date" [(ngModel)]="pUntil" /></label>
        <label class="field">Warranty up to (km)<input type="number" min="0" [(ngModel)]="pKm" /></label>
        <label class="field">Resale value (for the repair-or-replace hint)<input type="number" min="0" [(ngModel)]="pResale" /></label>
        <ng-container foot><button type="button" class="btn" (click)="profileOpen.set(false)">Cancel</button>
          <button type="button" class="btn primary" (click)="saveProfile()">Save</button></ng-container>
      </sg-dialog>
    }`,
  styles: [`
    .crumb{font-size:13px;color:var(--sg-muted)}.crumb a{color:inherit}.small{font-size:12px}.small14{font-size:14px}.muted2{color:#4A5753}.strong{font-weight:700}.clip{overflow:hidden}.pad{padding:14px 16px}
    .row-sb{display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap}.row-sb h2,.card h2{margin:0}
    .head{display:flex;flex-wrap:wrap;gap:20px;align-items:center;padding:18px 20px}.who{flex:1 1 300px;display:flex;flex-direction:column;gap:6px}
    .title-row{display:flex;gap:10px;align-items:center;flex-wrap:wrap}.title-row h1{margin:0;font-size:26px}
    .bad{background:#FEE2E2;color:#991B1B}.warn-p{background:#FEF3C7;color:#92400E}
    .facts{display:flex;flex-wrap:wrap;gap:20px;font-size:13px;color:var(--sg-muted)}.facts b{color:var(--sg-ink)}
    .lifes{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(180px,100%),1fr));gap:12px}
    .lf{padding:12px 14px;display:flex;flex-direction:column;gap:8px}.bar{height:8px;border-radius:99px;background:var(--sg-line-3)}.bar span{display:block;height:8px;border-radius:99px}
    .vh-grid{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.2fr);gap:16px;align-items:start}@media (max-width:1000px){.vh-grid{grid-template-columns:minmax(0,1fr)}}
    .col{display:flex;flex-direction:column;gap:16px}
    .tl{display:flex;gap:12px;padding:8px 0}.tdot{width:12px;height:12px;border-radius:12px;margin-top:4px;flex-shrink:0}.tbody{display:flex;flex-direction:column;gap:2px;flex:1}
    .costs{display:flex;flex-wrap:wrap;gap:22px;font-size:13px;color:var(--sg-muted);margin:8px 0}.costs b{display:block;font-size:18px;color:var(--sg-ink)}
    .split{display:flex;height:12px;border-radius:99px;overflow:hidden}.keys{display:flex;flex-wrap:wrap;gap:12px;margin-top:6px}.sw{display:inline-block;width:10px;height:10px;border-radius:2px;margin-right:4px}
    .kv{display:flex;justify-content:space-between;gap:10px;font-size:13px;padding:6px 0;border-top:1px solid var(--sg-line-3)}.warn-t{color:#92400E}.bad-t{color:#991B1B}
  `],
})
export class ServiceVehicleHealthPage {
  private readonly api = inject(ServiceApi);
  private readonly toast = inject(ToastService);
  private readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);
  private readonly id = routeParam('id');
  readonly canManage = this.auth.hasPermission('Maintenance.Manage');
  readonly canManageWo = this.auth.hasPermission('Maintenance.WorkOrder.Manage');
  readonly taskTone = TASK_TONE;
  readonly h = signal<VehicleHealth | null>(null);
  readonly error = signal<string | null>(null);
  readonly profileOpen = signal(false);
  pUntil = ''; pKm: number | null = null; pResale: number | null = null;
  private readonly vehicleId = computed(() => Number(this.id()) || 0);

  constructor() { effect(() => { const id = this.vehicleId(); this.tenant.version(); if (id > 0) untracked(() => this.load(id)); }); }

  load(id: number): void {
    this.error.set(null);
    this.api.vehicleHealth(id).subscribe({ next: (v) => this.h.set(v), error: (e) => this.error.set(apiErrorMessage(e, 'Vehicle health could not be loaded.')) });
  }

  openProfile(): void {
    const p = this.h()?.profile; this.pUntil = p?.warrantyUntil?.slice(0, 10) ?? ''; this.pKm = p?.warrantyKm ?? null; this.pResale = p?.resaleValue ?? null;
    this.profileOpen.set(true);
  }
  saveProfile(): void {
    const id = this.vehicleId();
    this.api.saveVehicleProfile(id, { warrantyUntil: this.pUntil || null, warrantyKm: Number(this.pKm) > 0 ? Number(this.pKm) : null, resaleValue: Number(this.pResale) > 0 ? Number(this.pResale) : null })
      .subscribe({ next: () => { this.profileOpen.set(false); this.toast.show('Saved'); this.load(id); }, error: (e) => this.toast.error(apiErrorMessage(e)) });
  }

  tone = healthTone;
  km = kmText;
  dash(score: number): string { const c = 2 * Math.PI * 40; return `${Math.round((score / 100) * c)} ${Math.round(c)}`; }
  pct(part: number, total: number): string { return total > 0 ? `${Math.round((100 * part) / total)}%` : '—'; }
  share(part: number, total: number): number { return total > 0 ? (100 * part) / total : 0; }
  splitColor(i: number): string { return ['#17735F', '#5FB39C', '#B45309', '#F0B27A'][i % 4]; }
  dot(kind: TimelineKind): string { return kind === 'Prediction' ? '#5B3DB5' : kind === 'Fault' ? '#B42318' : kind === 'Inspection' ? '#B45309' : '#17735F'; }
}
