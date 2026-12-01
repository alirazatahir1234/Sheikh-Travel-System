import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PredictiveMaintenanceAlert } from '../../../core/models/maintenance.model';
import { fmtDate } from '../core/format';
import { routeParam } from '../core/route-signals';
import { TenantService } from '../core/tenant.service';
import { MaintenanceApi, MoneyPipe, dueText, kmText } from './maintenance-api.service';
import * as M from './maintenance-models';
import { ServiceUi, WorkOrderStatusComponent } from './service-ui';

const DOT: Record<M.TimelineKind, string> = { WorkOrder: '#17735F', Record: '#17735F', Request: '#3D4A46', Alert: '#B42318', Inspection: '#B54708' };

/** Vehicle maintenance profile (design: VehicleHealth artboard): score, component life, timeline, PM, open jobs, cost. */
@Component({
  selector: 'sg-vehicle-health',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MoneyPipe, WorkOrderStatusComponent],
  template: `
    <main class="page-body">
      @if (p(); as p) {
        <section class="card hero">
          <svg width="96" height="96" viewBox="0 0 96 96" role="img" [attr.aria-label]="'Health score ' + (p.healthScore ?? 'not available')">
            <circle cx="48" cy="48" r="40" fill="none" stroke="#EEF1F0" stroke-width="10" />
            @if (p.healthScore != null) {
              <circle cx="48" cy="48" r="40" fill="none" [attr.stroke]="scoreColor()" stroke-width="10" stroke-linecap="round"
                      [attr.stroke-dasharray]="(p.healthScore * 2.513) + ' 252'" transform="rotate(-90 48 48)" />
            }
            <text x="48" y="54" text-anchor="middle" font-size="24" font-weight="800" fill="#14201E">{{ p.healthScore ?? '—' }}</text>
          </svg>
          <div class="spacer info">
            <div class="h-t"><h1>{{ p.vehicleRegistration || p.vehicleName }}</h1>
              @if (overdue() > 0) { <span class="pill sq bad">Service overdue</span> } @else if (dueSoon() > 0) { <span class="pill sq warn">Service due soon</span> }
              @if (p.vehicleStatus) { <span class="pill sq neutral">{{ p.vehicleStatus }}</span> }
            </div>
            <span class="muted">{{ [p.make, p.model, p.year].filter(ok).join(' ') || p.vehicleName }}{{ p.vehicleCode ? ' · ' + p.vehicleCode : '' }}{{ p.branchName ? ' · ' + p.branchName : '' }}{{ p.driverName ? ' · Driver ' + p.driverName : '' }}</span>
            <div class="facts">
              <span>Odometer <b>{{ km(p.currentMileage) }}</b></span>
              @if (p.currentEngineHours != null) { <span>Engine hours <b>{{ p.currentEngineHours }} h</b></span> }
              <span>Cost per km · lifetime <b>{{ p.cost.costPerKm == null ? '—' : (p.cost.costPerKm | sgMoney: p.currencyCode : false : 2) }}</b></span>
              <span>Spend · last 90 days <b>{{ p.cost.last90Days | sgMoney: p.currencyCode }}</b></span>
            </div>
          </div>
          <div class="acts">
            <a class="btn" [routerLink]="['/fleet-v2/vehicles', p.vehicleId]">Vehicle profile</a>
            @if (api.can('request')) { <button type="button" class="btn" (click)="ui.reportIssue.set({ vehicleId: p.vehicleId })" [disabled]="tenant.readOnly()">Report issue</button> }
            @if (api.can('workOrder')) { <button type="button" class="btn primary" (click)="ui.newWorkOrder.set({ vehicleId: p.vehicleId })" [disabled]="tenant.readOnly()">+ Work order</button> }
          </div>
        </section>

        @if (p.predictions.length) {
          <section class="parts">
            @for (c of p.predictions; track c.category + c.title) {
              <div class="card part">
                <div class="row-sb s"><b>{{ c.title }}</b><b [style.color]="lifeColor(c)">{{ life(c) }}%</b></div>
                <div class="bar"><div [style.width.%]="life(c)" [style.background]="lifeColor(c)"></div></div>
                <span class="sub">{{ c.message }}</span>
                @if (api.can('workOrder')) { <button type="button" class="btn sm" (click)="plan(c)" [disabled]="tenant.readOnly()">Plan service</button> }
              </div>
            }
          </section>
        }

        <div class="split">
          <section class="card card-pad tl">
            <div class="row-sb"><h2>Maintenance timeline</h2><span class="sub">Work orders, reports, alerts, inspections</span></div>
            @for (t of p.timeline; track $index) {
              <div class="ev">
                <div class="rail"><span class="dot" [style.background]="dot(t.kind)"></span><span class="ln"></span></div>
                <div class="spacer evb">
                  <div class="row-sb"><b class="s">@if (t.kind === 'WorkOrder' && t.referenceId) { <a [routerLink]="['/fleet-v2/service/work-orders', t.referenceId]">{{ t.title }}</a> } @else { {{ t.title }} }</b>
                    <span class="sub">{{ fmt(t.occurredAt) }}</span></div>
                  <span class="s muted">{{ t.detail }}{{ t.status ? ' · ' + t.status : '' }}{{ t.amount ? ' · ' : '' }}@if (t.amount) { {{ t.amount | sgMoney: p.currencyCode }} }</span>
                </div>
              </div>
            } @empty { <span class="muted s">No maintenance history for this vehicle yet.</span> }
          </section>

          <div class="right">
            <section class="card clip">
              <div class="sec-head"><h2>PM schedule{{ programName() ? ' · Program “' + programName() + '”' : '' }}</h2><a class="s" routerLink="/fleet-v2/service/programs">Programs →</a></div>
              <div class="tbl-wrap"><table class="tbl" style="min-width:560px">
                <thead><tr><th>Task</th><th>Every</th><th>Last done</th><th>Next due</th><th>Status</th></tr></thead>
                <tbody>
                  @for (s of p.schedules; track s.id) {
                    <tr><td><b>{{ s.serviceTypeName }}</b></td><td>{{ every(s) }}</td>
                      <td>{{ s.lastServiceMileage != null ? km(s.lastServiceMileage) : s.lastServiceDate ? fmt(s.lastServiceDate) : '—' }}</td>
                      <td>{{ s.nextDueMileage != null ? km(s.nextDueMileage) : '' }}{{ s.nextDueMileage != null && s.nextDueDate ? ' · ' : '' }}{{ s.nextDueDate ? fmtD(s.nextDueDate) : '' }}</td>
                      <td><b [class.bad-t]="s.status === 'Overdue'" [class.warn-t]="s.status === 'DueSoon'" [class.ok-t]="s.status === 'Upcoming'">{{ status(s, p.currentMileage) }}</b></td></tr>
                  } @empty { <tr><td colspan="5" class="empty">No PM schedule. Attach a service program to start tracking.</td></tr> }
                </tbody>
              </table></div>
            </section>

            <section class="card clip">
              <div class="sec-head"><h2>Open work orders</h2></div>
              <div class="tbl-wrap"><table class="tbl">
                <tbody>
                  @for (w of p.openWorkOrders; track w.id) {
                    <tr><td><a class="strong" [routerLink]="['/fleet-v2/service/work-orders', w.id]">{{ w.workOrderNumber }}</a><div class="sub">{{ w.serviceTypeName }}</div></td>
                      <td><sg-wo-status [status]="w.status" /></td><td class="r num">{{ w.totalCost | sgMoney: p.currencyCode }}</td></tr>
                  } @empty { <tr><td class="empty">No open work orders.</td></tr> }
                </tbody>
              </table></div>
            </section>

            <section class="card card-pad stack">
              <h2>Cost · lifetime</h2>
              <div class="kv3">
                <span>Total<b>{{ p.cost.lifetime | sgMoney: p.currencyCode }}</b></span>
                <span>Preventive<b>{{ p.cost.preventive | sgMoney: p.currencyCode }}</b></span>
                <span>Unplanned<b>{{ p.cost.unplanned | sgMoney: p.currencyCode }}</b></span>
              </div>
              @for (c of p.cost.byCategory; track c.category) {
                <div class="row-sb s"><span>{{ c.category }}</span><b>{{ c.amount | sgMoney: p.currencyCode }}</b></div>
              }
            </section>
          </div>
        </div>
      } @else if (loading()) {
        <div class="card skeleton" style="height:140px"></div><div class="card skeleton" style="height:320px"></div>
      } @else {
        <div class="card empty">Vehicle not found. <a routerLink="/fleet-v2/service">Back to maintenance</a></div>
      }
    </main>`,
  styles: [`
    .s{font-size:13px}.sub{font-size:12px;color:var(--sg-muted)}.r{text-align:right}
    .hero{display:flex;flex-wrap:wrap;gap:22px;align-items:center;padding:18px 22px}.info{display:flex;flex-direction:column;gap:6px;min-width:260px}
    .h-t{display:flex;flex-wrap:wrap;gap:8px;align-items:center}.h-t h1{margin:0;font-size:26px}
    .facts{display:flex;flex-wrap:wrap;gap:18px;font-size:13px;color:var(--sg-muted)}.facts b{color:var(--sg-ink);margin-left:4px}
    .acts{display:flex;flex-wrap:wrap;gap:8px}
    .parts{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:12px}.part{padding:14px 16px;display:flex;flex-direction:column;gap:8px}
    .bar{height:8px;border-radius:99px;background:var(--sg-line-3)}.bar div{height:8px;border-radius:99px}
    .row-sb{display:flex;justify-content:space-between;gap:10px;align-items:center}
    .split{display:flex;flex-wrap:wrap;gap:16px;align-items:flex-start}.tl{flex:1 1 400px;min-width:0;display:flex;flex-direction:column;gap:4px}
    .right{flex:1 1 520px;min-width:0;display:flex;flex-direction:column;gap:16px}
    .ev{display:flex;gap:12px}.rail{display:flex;flex-direction:column;align-items:center}.dot{width:12px;height:12px;border-radius:12px;margin-top:4px}
    .ln{flex:1;width:2px;background:var(--sg-line)}.evb{display:flex;flex-direction:column;gap:2px;padding-bottom:14px}
    .clip{overflow:hidden}.sec-head{display:flex;justify-content:space-between;align-items:center;padding:14px 16px}
    .stack{display:flex;flex-direction:column;gap:10px}.kv3{display:grid;grid-template-columns:repeat(3,1fr);gap:10px;font-size:12px;color:var(--sg-muted)}
    .kv3 b{display:block;font-size:15px;color:var(--sg-ink)}
    .bad-t{color:var(--bad-fg)}.warn-t{color:var(--warn-fg)}.ok-t{color:#0F5546}
  `],
})
export class VehicleHealthPage {
  api = inject(MaintenanceApi);
  ui = inject(ServiceUi);
  tenant = inject(TenantService);
  private idParam = routeParam('id');

  p = signal<M.VehicleMaintenanceProfile | null>(null);
  loading = signal(true);
  km = kmText;
  ok = (v: unknown) => v != null && v !== '';

  overdue = computed(() => (this.p()?.schedules ?? []).filter((s) => s.status === 'Overdue').length);
  dueSoon = computed(() => (this.p()?.schedules ?? []).filter((s) => s.status === 'DueSoon').length);
  programName = computed(() => {
    const names = [...new Set((this.p()?.schedules ?? []).map((s) => s.programName).filter((n): n is string => !!n))];
    return names.length === 1 ? names[0] : names.length > 1 ? `${names.length} programs` : null;
  });
  scoreColor = computed(() => { const s = this.p()?.healthScore ?? 0; return s >= 70 ? '#17735F' : s >= 40 ? '#B54708' : '#B42318'; });

  constructor() {
    effect(() => {
      const id = Number(this.idParam()); this.tenant.version(); this.ui.version();
      untracked(() => this.load(id));
    });
  }

  load(id: number): void {
    if (!(id > 0)) { this.loading.set(false); return; }
    this.loading.set(true);
    this.api.vehicleProfile(id).subscribe({
      next: (p) => { this.p.set(p); this.loading.set(false); },
      error: () => { this.p.set(null); this.loading.set(false); },
    });
  }

  life(c: PredictiveMaintenanceAlert): number { return Math.max(0, Math.min(100, Math.round(100 - (c.progressPercent ?? 0)))); }
  lifeColor(c: PredictiveMaintenanceAlert): string { const l = this.life(c); return l >= 70 ? '#17735F' : l >= 40 ? '#B54708' : '#B42318'; }
  dot(k: M.TimelineKind): string { return DOT[k] ?? '#5B6B69'; }
  fmt(iso: string): string { return fmtDate(iso, 'd MMM yyyy'); }
  fmtD(iso: string): string { return fmtDate(iso, 'MMM yyyy'); }

  every(s: M.VehicleSchedule): string {
    const t = s.intervalType.toLowerCase();
    if (t.includes('mileage') || t === 'km') return `${s.intervalValue.toLocaleString('en-US')} km`;
    if (t.includes('engine')) return `${s.intervalValue} engine h`;
    if (t.includes('month')) return `${s.intervalValue} mo`;
    return `${s.intervalValue} days`;
  }

  status(s: M.VehicleSchedule, current: number): string {
    if (s.status === 'Upcoming') return 'OK';
    return dueText({ nextDueMileage: s.nextDueMileage, currentMileage: current, nextDueDate: s.nextDueDate });
  }

  plan(c: PredictiveMaintenanceAlert): void {
    const p = this.p(); if (!p) return;
    this.ui.newWorkOrder.set({ vehicleId: p.vehicleId, serviceTypeName: c.title, maintenanceType: 'Preventive', priority: c.severity === 'Critical' ? 'High' : 'Medium', notes: `AI prediction: ${c.message}` });
  }
}
