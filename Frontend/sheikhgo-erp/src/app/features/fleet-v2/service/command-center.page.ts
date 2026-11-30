import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { SgDatePipe } from '../core/format';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { ServiceApi } from './service-api.service';
import { AttentionItem, AttentionSource, CommandCenter } from './service.models';
import { MoneyPipe, SEVERITY_TONE, SOURCE_LABEL, SOURCE_TONE, STAGE_LABEL, TASK_TONE, age, barPct, budgetPct, money } from './service.util';

/** Design screen 1: one "Needs attention" queue ranked by risk, KPIs, workshop now, due soon, spend and the pipeline. */
@Component({
  selector: 'sg-service-command-center',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MoneyPipe, SgDatePipe],
  template: `
    <main class="page-body">
      @if (error()) { <div class="banner bad" role="alert">{{ error() }} <button type="button" class="btn sm" (click)="load()">Try again</button></div> }
      @if (data(); as d) {
        <div class="kpis">
          <div class="kpi"><div class="k-label">Fleet uptime · 30 days</div><div class="k-row"><span class="k-val">{{ d.kpis.uptimePct30d == null ? '—' : d.kpis.uptimePct30d + '%' }}</span></div><div class="k-sub">{{ d.kpis.totalVehicles }} vehicles in service</div></div>
          <div class="kpi" [class.warn]="d.kpis.outOfService > 0"><div class="k-label">Out of service</div><div class="k-row"><span class="k-val">{{ d.kpis.outOfService }}</span></div><div class="k-sub">{{ d.kpis.outOfServiceNote ?? 'None in the workshop' }}</div></div>
          <div class="kpi" [class.warn]="d.kpis.pmOverdue > 0"><div class="k-label">PM compliance</div><div class="k-row"><span class="k-val">{{ d.kpis.pmCompliancePct == null ? '—' : d.kpis.pmCompliancePct + '%' }}</span></div><div class="k-sub">{{ d.kpis.pmOverdue }} overdue · {{ d.kpis.pmDueSoon }} due soon</div></div>
          <div class="kpi"><div class="k-label">Open work orders</div><div class="k-row"><span class="k-val">{{ d.kpis.openWorkOrders }}</span></div><div class="k-sub">{{ d.kpis.waitingParts }} waiting parts</div></div>
          <div class="kpi" [class.warn]="(spendPct() ?? 0) > 100"><div class="k-label">Spend · this month</div><div class="k-row"><span class="k-val">{{ d.kpis.spendThisMonth | money: d.currencyCode : true }}</span></div>
            <div class="k-sub">@if (d.kpis.monthlyBudget) { Budget {{ d.kpis.monthlyBudget | money: d.currencyCode : true }} · {{ spendPct() }}% } @else { <a routerLink="/fleet-v2/service/settings">Set a budget</a> }</div></div>
          <div class="kpi"><div class="k-label">Cost per km</div><div class="k-row"><span class="k-val">{{ d.kpis.costPerKm90d == null ? '—' : (d.kpis.costPerKm90d | money: d.currencyCode) }}</span></div><div class="k-sub">{{ d.kpis.costPerKm90d == null ? 'No tracker km in 90 days' : 'Fleet average, 90 days' }}</div></div>
        </div>

        @if (predictionCount() > 0) {
          <a class="card ai" routerLink="/fleet-v2/service/predictions">
            <span class="ai-ic" aria-hidden="true"><svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M3 12h4l3-8 4 16 3-8h4"/></svg></span>
            <span class="ai-t"><b>Next 30 days: {{ predictionCount() }} vehicle{{ predictionCount() > 1 ? 's' : '' }} likely to need unplanned work</b>
              <span class="small muted2">{{ predictionLine() }}</span></span>
            <span class="ai-l">Review predictions →</span>
          </a>
        }
        <div class="cc-grid">
          <section class="card clip">
            <div class="q-head">
              <div><h2>Needs attention</h2><p class="muted sub">Due service, inspection defects, driver reports and requests in one queue, ranked by risk</p></div>
              <div class="chips" role="group" aria-label="Filter the queue">
                <button type="button" class="chip" [attr.aria-pressed]="filter() === null" (click)="filter.set(null)">All <span class="n">{{ d.attention.length }}</span></button>
                @for (s of sources(); track s.source) {
                  <button type="button" class="chip" [attr.aria-pressed]="filter() === s.source" (click)="filter.set(s.source)">{{ s.label }} <span class="n">{{ s.count }}</span></button>
                }
              </div>
            </div>
            <div class="tbl-wrap"><table class="tbl">
              <thead><tr><th>Source</th><th>Vehicle</th><th>Issue</th><th>Risk</th><th>Age</th><th class="r">Action</th></tr></thead>
              <tbody>
                @for (r of rows(); track r.key) {
                  <tr>
                    <td><span class="pill sq" [style.background]="srcTone[r.source].bg" [style.color]="srcTone[r.source].fg">{{ srcLabel[r.source] }}</span></td>
                    <td><a class="plate" [routerLink]="['/fleet-v2/vehicles', r.vehicleId, 'maintenance']">{{ r.plate }}</a><div class="muted small">{{ r.model }}</div></td>
                    <td><b>{{ r.title }}</b>@if (r.detail) { <div class="muted small">{{ r.detail }}</div> }</td>
                    <td><span class="pill sq" [style.background]="sevTone[r.severity].bg" [style.color]="sevTone[r.severity].fg">{{ r.severity }}</span></td>
                    <td class="muted">{{ ageOf(r.raisedAt) }}</td>
                    <td class="r">
                      @if (r.action === 'Open' && r.workOrderId) { <a class="btn sm" [routerLink]="['/fleet-v2/service/work-orders', r.workOrderId]">Open WO</a> }
                      @else if (r.action === 'Review' && (r.source === 'Prediction' || r.source === 'FaultCode')) { <a class="btn sm" [routerLink]="['/fleet-v2/service/vehicles', r.vehicleId]">Review</a> }
                      @else if (r.action === 'Review') { <a class="btn sm" routerLink="/fleet-v2/service/requests" [queryParams]="{ id: r.referenceId }">Review</a> }
                      @else if (canManageWo) { <button type="button" class="btn sm" [disabled]="busy() === r.key" (click)="act(r)">{{ r.action === 'Schedule' ? 'Schedule' : 'Create WO' }}</button> }
                    </td>
                  </tr>
                } @empty { <tr><td colspan="6" class="empty">Nothing needs attention right now.</td></tr> }
              </tbody>
            </table></div>
          </section>

          <aside class="side">
            <section class="card card-pad">
              <h2>In the workshop now</h2>
              @for (w of d.inWorkshop; track w.workOrderId) {
                <a class="li" [routerLink]="['/fleet-v2/service/work-orders', w.workOrderId]">
                  <span><b>{{ w.plate }}</b>@if (w.model) { · {{ w.model }} }<span class="muted small block">{{ w.workOrderNumber }} · {{ w.serviceTypeName ?? 'Service' }}@if (w.workshopName) { · {{ w.workshopName }} }</span></span>
                  <span class="state" [class.warn-t]="w.waitingParts">{{ w.waitingParts ? 'Waiting parts' : (w.slotEnd ? 'Ready ' + (w.slotEnd | sgDate: 'h:mm a') : stageLabel[w.stage]) }}</span>
                </a>
              } @empty { <p class="muted small">No vehicle is in the workshop.</p> }
            </section>
            <section class="card card-pad">
              <div class="row-sb"><h2>Due in the next 7 days</h2><a class="small" routerLink="/fleet-v2/service/programs">Schedules →</a></div>
              @for (t of d.dueSoon; track t.scheduleId) {
                <div class="li"><span><b>{{ t.plate }}</b> · {{ t.task }}</span><span [style.color]="taskTone[t.status].fg" [class.strong]="t.status === 'Overdue'">{{ t.dueText }}</span></div>
              } @empty { <p class="muted small">Nothing due this week.</p> }
            </section>
            <section class="card card-pad">
              <h2>Spend by system · this month</h2>
              @for (s of d.spendBySystem; track s.name) {
                <div class="bar-row"><div class="row-sb small"><span>{{ s.name }}</span><b>{{ s.amount | money: d.currencyCode }}</b></div>
                  <div class="bar"><span [style.width.%]="bar(s.amount)"></span></div></div>
              } @empty { <p class="muted small">No closed work orders this month.</p> }
            </section>
          </aside>
        </div>

        <section class="card card-pad">
          <div class="row-sb"><h2>Work order pipeline</h2><span class="muted small">Every stage has a gate; nothing skips a stage</span></div>
          <div class="pipe">
            @for (p of d.pipeline; track p.stage) {
              <a class="stage" routerLink="/fleet-v2/service/work-orders" [queryParams]="{ stage: p.stage }"><span class="s-l">{{ p.label }}</span><span class="s-n">{{ p.count }}</span></a>
            }
            <a class="stage" routerLink="/fleet-v2/service/work-orders" [queryParams]="{ stage: 'Closed' }"><span class="s-l">Closed · this month</span><span class="s-n">{{ d.closedThisMonth }}</span><span class="muted small">{{ d.closedThisMonthAmount | money: d.currencyCode }} posted</span></a>
          </div>
        </section>
      } @else if (!error()) { <div class="card card-pad muted">Loading…</div> }
    </main>
  `,
  styles: [`
    .clip{overflow:hidden}.r{text-align:right}.small{font-size:12px}.block{display:block}.strong{font-weight:700}
    .row-sb{display:flex;justify-content:space-between;align-items:center;gap:8px}
    .cc-grid{display:grid;grid-template-columns:minmax(0,1fr) 340px;gap:16px;align-items:start}
    @media (max-width:1100px){.cc-grid{grid-template-columns:minmax(0,1fr)}}
    .q-head{display:flex;flex-wrap:wrap;justify-content:space-between;gap:12px;padding:14px 16px}
    .q-head h2{margin:0}.sub{margin:2px 0 0;font-size:13px}.chips{display:flex;flex-wrap:wrap;gap:6px}
    .plate{font-weight:700;color:inherit}
    .side{display:flex;flex-direction:column;gap:16px}.side h2{margin:0 0 8px}
    .li{display:flex;justify-content:space-between;gap:10px;padding:7px 0;font-size:13px;color:inherit;text-decoration:none;border-top:1px solid var(--sg-line-3)}
    .li:first-of-type{border-top:0}.state{font-size:12px;font-weight:700;color:#1D4ED8;white-space:nowrap}.warn-t{color:var(--warn-fg)}
    .bar-row{margin:6px 0}.bar{height:8px;border-radius:99px;background:var(--sg-line-3);margin-top:4px}.bar span{display:block;height:8px;border-radius:99px;background:var(--sg-primary)}
    .pipe{display:grid;grid-template-columns:repeat(auto-fit,minmax(140px,1fr));gap:10px;margin-top:10px}
    .ai{display:flex;flex-wrap:wrap;gap:16px;align-items:center;padding:16px 20px;border-color:#D9CFF5;background:#FAF8FF;color:inherit;text-decoration:none}.ai-ic{width:44px;height:44px;border-radius:12px;background:#EDE7FB;color:#5B3DB5;display:flex;align-items:center;justify-content:center}.ai-t{flex:1 1 360px;display:flex;flex-direction:column;gap:4px}.ai-l{font-weight:700;color:#5B3DB5;font-size:14px}.muted2{color:#4A5753}
    .stage{border:1px solid var(--sg-line);border-radius:var(--radius-md);padding:12px;display:flex;flex-direction:column;gap:2px;background:var(--sg-surface-2);color:inherit;text-decoration:none}
    .s-l{font-size:12px;font-weight:700;color:var(--sg-muted);text-transform:uppercase;letter-spacing:.04em}.s-n{font-size:22px;font-weight:800}
  `],
})
export class ServiceCommandCenterPage {
  private readonly api = inject(ServiceApi);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly auth = inject(AuthService);
  readonly tenant = inject(TenantService);
  readonly canManageWo = this.auth.hasPermission('Maintenance.WorkOrder.Manage');

  readonly data = signal<CommandCenter | null>(null);
  readonly error = signal<string | null>(null);
  readonly filter = signal<AttentionSource | null>(null);
  readonly busy = signal<string | null>(null);

  readonly srcLabel = SOURCE_LABEL;
  readonly srcTone = SOURCE_TONE;
  readonly sevTone = SEVERITY_TONE;
  readonly taskTone = TASK_TONE;
  readonly stageLabel = STAGE_LABEL;

  readonly sources = computed(() => {
    const items = this.data()?.attention ?? [];
    const order: AttentionSource[] = ['FaultCode', 'Prediction', 'Inspection', 'PmDue', 'DriverReport', 'Request'];
    return order.map((source) => ({ source, label: SOURCE_LABEL[source], count: items.filter((i) => i.source === source).length }))
      .filter((s) => s.count > 0);
  });
  readonly rows = computed(() => {
    const f = this.filter();
    return (this.data()?.attention ?? []).filter((r) => !f || r.source === f);
  });
  private readonly predictionItems = computed(() => (this.data()?.attention ?? []).filter((a) => a.source === 'Prediction'));
  readonly predictionCount = computed(() => new Set(this.predictionItems().map((p) => p.vehicleId)).size);
  readonly predictionLine = computed(() => this.predictionItems().slice(0, 3).map((p) => `${p.plate} ${p.title.toLowerCase()}`).join(' · '));
  readonly spendPct = computed(() => budgetPct(this.data()?.kpis.spendThisMonth ?? 0, this.data()?.kpis.monthlyBudget));
  private readonly maxSpend = computed(() => Math.max(0, ...(this.data()?.spendBySystem ?? []).map((s) => s.amount)));

  constructor() { effect(() => { this.tenant.version(); untracked(() => this.load()); }); }

  load(): void {
    this.error.set(null);
    this.api.commandCenter().subscribe({
      next: (d) => this.data.set(d),
      error: (e) => this.error.set(apiErrorMessage(e, 'The maintenance overview could not be loaded.')),
    });
  }

  ageOf(iso: string): string { return age(iso); }
  bar(v: number): number { return barPct(v, this.maxSpend()); }

  act(r: AttentionItem): void {
    if (!r.referenceId) return;
    this.busy.set(r.key);
    const done = (id: number) => { this.busy.set(null); void this.router.navigate(['/fleet-v2/service/work-orders', id]); };
    const fail = (e: unknown) => { this.busy.set(null); this.toast.error(apiErrorMessage(e)); };
    if (r.source === 'PmDue') this.api.createFor('Schedule', r.referenceId).subscribe({ next: done, error: fail });
    else if (r.source === 'Inspection') this.api.createFor('Inspection', r.referenceId).subscribe({ next: done, error: fail });
    else this.api.convertRequest(r.referenceId).subscribe({ next: done, error: fail });
  }

  /** Kept for templates that format outside the pipe. */
  money = money;
}
