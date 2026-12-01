import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ago, fmtDate } from '../core/format';
import { TenantService } from '../core/tenant.service';
import { IconComponent } from '../shared/icon.component';
import { MaintenanceApi, MoneyPipe, dueText } from './maintenance-api.service';
import * as M from './maintenance-models';
import { ServiceUi, SeverityChipComponent, SourceChipComponent, WorkOrderStatusComponent } from './service-ui';

type Window = 'month' | '30d' | '90d';
type SourceFilter = 'All' | M.IssueSource;

/** Command center: KPIs, AI forecast, one ranked "needs attention" queue, shop floor, due list, spend, pipeline. */
@Component({
  selector: 'sg-service-overview',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, MoneyPipe, IconComponent, SourceChipComponent, SeverityChipComponent, WorkOrderStatusComponent],
  template: `
    <main class="page-body">
      <div class="toolbar">
        <span class="muted s">@if (data(); as d) { Updated {{ agoTxt(d.generatedAtUtc) }} } @else { Loading… }</span>
        <span class="spacer"></span>
        <label class="s muted" for="sg-win">Spend window</label>
        <select id="sg-win" class="select sm" [ngModel]="window()" (ngModelChange)="window.set($event)">
          <option value="month">This month</option><option value="30d">Last 30 days</option><option value="90d">Last 90 days</option>
        </select>
        <button type="button" class="btn sm" (click)="load()" [disabled]="loading()">Refresh</button>
      </div>

      @if (data(); as d) {
        <div class="kpis">
          <div class="kpi" [class.bad]="d.kpis.outOfServiceNow > 0">
            <div class="k-label">Out of service · now</div>
            <div class="k-row"><span class="k-val">{{ d.kpis.outOfServiceNow }}</span><span class="k-sub">of {{ d.kpis.activeVehicles }} vehicles</span></div>
          </div>
          <div class="kpi" [class.warn]="d.kpis.overdueSchedulesNow > 0">
            <div class="k-label">PM compliance · now</div>
            <div class="k-row"><span class="k-val">{{ d.kpis.pmCompliancePctNow == null ? '—' : d.kpis.pmCompliancePctNow + '%' }}</span>
              <span class="k-sub">{{ d.kpis.overdueSchedulesNow }} overdue · {{ d.kpis.dueSoonSchedulesNow }} due soon</span></div>
          </div>
          <div class="kpi">
            <div class="k-label">Open work orders · now</div>
            <div class="k-row"><span class="k-val">{{ d.kpis.openWorkOrdersNow }}</span><span class="k-sub">{{ d.kpis.waitingPartsNow }} waiting parts</span></div>
          </div>
          <div class="kpi" [class.warn]="d.kpis.pendingRequestsNow > 0">
            <div class="k-label">Awaiting approval · now</div>
            <div class="k-row"><span class="k-val">{{ d.kpis.pendingRequestsNow }}</span><span class="k-sub">issue reports</span></div>
          </div>
          <div class="kpi">
            <div class="k-label">Spend · {{ windowLabel() }}</div>
            <div class="k-row"><span class="k-val">{{ d.kpis.spendInWindow | sgMoney: d.currencyCode : true }}</span>
              <span class="k-sub">{{ spendDelta() }}</span></div>
          </div>
          <div class="kpi ai">
            <div class="k-label">AI forecast · next 30 days</div>
            <div class="k-row"><span class="k-val">{{ d.kpis.predictedNext30Days }}</span><span class="k-sub">vehicles likely to need work</span></div>
          </div>
        </div>

        @if (aiTop().length) {
          <a class="card ai-banner" routerLink="/fleet-v2/service/predictions">
            <span class="ai-ico"><sg-icon name="chart" [size]="22" /></span>
            <span class="spacer">
              <b class="blk">AI forecast: {{ d.kpis.predictedNext30Days }} vehicle{{ d.kpis.predictedNext30Days === 1 ? '' : 's' }} likely to need unplanned work in the next 30 days</b>
              <span class="muted s">@for (p of aiTop(); track p.key; let last = $last) { {{ p.vehicleRegistration || p.vehicleName }} {{ p.title.toLowerCase() }}{{ last ? '' : ' · ' }} }</span>
            </span>
            <b class="ai-link">Review predictions →</b>
          </a>
        }

        <div class="split">
          <section class="card clip main">
            <div class="sec-head">
              <div><h2>Needs attention</h2><div class="muted s">Reports, alerts, inspection defects, due PM and AI predictions in one queue, ranked by risk</div></div>
              <div class="chips">
                @for (f of filters(); track f.key) {
                  <button type="button" class="chip" [attr.aria-pressed]="source() === f.key" (click)="source.set(f.key)">{{ f.label }} <span class="n">{{ f.count }}</span></button>
                }
              </div>
            </div>
            <div class="tbl-wrap"><table class="tbl" style="min-width:760px">
              <thead><tr><th>Source</th><th>Vehicle</th><th>Issue</th><th>Risk</th><th>Age</th><th style="text-align:right">Action</th></tr></thead>
              <tbody>
                @for (r of rows(); track r.key) {
                  <tr>
                    <td><sg-source-chip [source]="r.source" /></td>
                    <td><a class="strong" [routerLink]="['/fleet-v2/service/vehicles', r.vehicleId]">{{ r.vehicleRegistration || r.vehicleName }}</a>
                      @if (r.vehicleRegistration && r.vehicleName) { <div class="sub">{{ r.vehicleName }}</div> }</td>
                    <td><b>{{ r.title }}</b>@if (r.detail) { <div class="sub">{{ r.detail }}</div> }</td>
                    <td><sg-sev-chip [severity]="r.severity" /></td>
                    <td class="muted">{{ r.raisedAt ? agoTxt(r.raisedAt) : '—' }}</td>
                    <td style="text-align:right"><button type="button" class="btn sm" [disabled]="busyKey() === r.key || tenant.readOnly()" (click)="act(r)">{{ actionLabel(r) }}</button></td>
                  </tr>
                } @empty { <tr><td colspan="6" class="empty">Nothing needs attention{{ source() === 'All' ? '' : ' from this source' }}.</td></tr> }
              </tbody>
            </table></div>
          </section>

          <aside class="side">
            <section class="card card-pad stack">
              <div class="row-sb"><h2>In the workshop · now</h2><a class="s" routerLink="/fleet-v2/service/work-orders">All →</a></div>
              @for (w of d.inShop; track w.workOrderId) {
                <a class="line" [routerLink]="['/fleet-v2/service/work-orders', w.workOrderId]">
                  <span class="spacer"><b class="blk">{{ w.vehicleRegistration || w.vehicleName }}</b>
                    <span class="sub">{{ w.workOrderNumber }} · {{ w.serviceTypeName || 'Service' }}{{ w.workshopName ? ' · ' + w.workshopName : '' }}</span></span>
                  <span class="end"><sg-wo-status [status]="w.status" />@if (w.estimatedCompletionDate) { <span class="sub">ready {{ fmt(w.estimatedCompletionDate) }}</span> }</span>
                </a>
              } @empty { <span class="muted s">No vehicle is in the workshop.</span> }
            </section>

            <section class="card card-pad stack">
              <div class="row-sb"><h2>Due in the next 7 days</h2><a class="s" routerLink="/fleet-v2/service/programs">Schedules →</a></div>
              @for (s of d.dueNext7Days; track s.scheduleId) {
                <div class="line"><span class="spacer"><b>{{ s.vehicleRegistration || s.vehicleName }}</b> · {{ s.serviceTypeName }}</span>
                  <b [class.over]="s.status === 'Overdue'" class="s">{{ due(s) }}</b></div>
              } @empty { <span class="muted s">Nothing due this week.</span> }
            </section>

            <section class="card card-pad stack">
              <h2>Spend by system · {{ windowLabel() }}</h2>
              @for (s of d.spendByCategory; track s.category) {
                <div class="bar-row">
                  <div class="row-sb s"><span>{{ s.category }}</span><b>{{ s.amount | sgMoney: d.currencyCode }}</b></div>
                  <div class="bar"><div [style.width.%]="spendPct(s.amount)"></div></div>
                </div>
              } @empty { <span class="muted s">No completed work in this window.</span> }
            </section>
          </aside>
        </div>

        <section class="card card-pad stack">
          <div class="row-sb"><h2>Work order pipeline</h2><span class="muted s">Every stage has a gate; nothing skips a stage</span></div>
          <div class="pipe">
            @for (p of d.pipeline; track p.stage) {
              <a class="stage" [routerLink]="'/fleet-v2/service/work-orders'" [queryParams]="{ stage: p.stage }">
                <span class="eyebrow">{{ p.label }}</span><b class="n">{{ p.count }}</b><span class="sub">{{ p.note }}</span>
              </a>
            }
          </div>
        </section>
      } @else if (!loading()) {
        <div class="card empty">Could not load the overview. <button type="button" class="btn sm" (click)="load()">Try again</button></div>
      } @else {
        <div class="kpis">@for (i of [1,2,3,4,5,6]; track i) { <div class="kpi skeleton" style="height:84px"></div> }</div>
        <div class="card skeleton" style="height:360px"></div>
      }
    </main>`,
  styles: [`
    .s{font-size:13px}.blk{display:block}.sub{font-size:12px;color:var(--sg-muted)}
    .toolbar{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
    .kpi.ai{border-color:#D9CFF5;background:#FAF8FF}.kpi.ai .k-label{color:#5B3DB5}
    .ai-banner{display:flex;gap:16px;align-items:center;flex-wrap:wrap;padding:16px 20px;border-color:#D9CFF5;background:#FAF8FF;color:var(--sg-ink);text-decoration:none}
    .ai-ico{width:44px;height:44px;border-radius:12px;background:#EDE7FB;color:#5B3DB5;display:flex;align-items:center;justify-content:center}
    .ai-link{color:#5B3DB5;font-size:14px}
    .split{display:flex;flex-wrap:wrap;gap:16px;align-items:flex-start}.main{flex:999 1 620px;min-width:0}.side{flex:1 1 320px;min-width:0;display:flex;flex-direction:column;gap:16px}
    .clip{overflow:hidden}.sec-head{display:flex;flex-wrap:wrap;gap:12px;justify-content:space-between;align-items:center;padding:16px}
    .chips{display:flex;flex-wrap:wrap;gap:6px}
    .stack{display:flex;flex-direction:column;gap:12px}.row-sb{display:flex;justify-content:space-between;align-items:center;gap:8px}
    .line{display:flex;gap:10px;align-items:center;font-size:13px;color:var(--sg-ink);text-decoration:none}
    a.line:hover b{color:var(--sg-primary)}.end{display:flex;flex-direction:column;align-items:flex-end;gap:2px}
    .over{color:var(--bad-fg)}
    .bar-row{display:flex;flex-direction:column;gap:5px}.bar{height:8px;border-radius:99px;background:var(--sg-line-3)}.bar div{height:8px;border-radius:99px;background:var(--sg-primary)}
    .pipe{display:grid;grid-template-columns:repeat(auto-fit,minmax(140px,1fr));gap:10px}
    .stage{border:1px solid var(--sg-line);border-radius:12px;padding:12px;display:flex;flex-direction:column;gap:4px;background:var(--sg-surface-2);color:var(--sg-ink);text-decoration:none}
    .stage:hover{border-color:var(--sg-primary)}.stage .n{font-size:24px;font-weight:800}
  `],
})
export class ServiceOverviewPage {
  private api = inject(MaintenanceApi);
  private ui = inject(ServiceUi);
  private router = inject(Router);
  tenant = inject(TenantService);

  data = signal<M.MaintenanceOverview | null>(null);
  loading = signal(true);
  window = signal<Window>('month');
  source = signal<SourceFilter>('All');
  busyKey = signal<string | null>(null);
  agoTxt = ago;

  constructor() {
    effect(() => { this.tenant.version(); this.ui.version(); this.window(); untracked(() => this.load()); });
  }

  load(): void {
    this.loading.set(true);
    const w = this.window();
    let from: string | undefined, to: string | undefined;
    if (w !== 'month') {
      const now = new Date();
      to = now.toISOString();
      from = new Date(now.getTime() - (w === '30d' ? 30 : 90) * 86_400_000).toISOString();
    }
    this.api.overview(from, to).subscribe({
      next: (d) => { this.data.set(d); this.loading.set(false); },
      error: () => this.loading.set(false),
    });
  }

  windowLabel = computed(() => {
    const d = this.data();
    if (this.window() === '30d') return 'last 30 days';
    if (this.window() === '90d') return 'last 90 days';
    return d ? fmtDate(d.windowFromUtc, 'MMM yyyy') : 'this month';
  });

  spendDelta = computed(() => {
    const d = this.data(); if (!d) return '';
    const prev = d.kpis.spendPreviousWindow, cur = d.kpis.spendInWindow;
    if (!prev) return 'no spend in the previous window';
    const pct = Math.round(((cur - prev) / prev) * 100);
    return `${pct >= 0 ? '+' : ''}${pct}% vs previous window`;
  });

  aiTop = computed(() => (this.data()?.issues ?? []).filter((i) => i.source === 'Prediction').slice(0, 3));

  filters = computed(() => {
    const all = this.data()?.issues ?? [];
    const keys: SourceFilter[] = ['All', 'Request', 'Alert', 'Inspection', 'Schedule', 'Prediction'];
    return keys
      .map((k) => ({ key: k, label: k === 'All' ? 'All' : M.SOURCE_META[k].label, count: k === 'All' ? all.length : all.filter((i) => i.source === k).length }))
      .filter((f) => f.key === 'All' || f.count > 0);
  });

  rows = computed(() => {
    const s = this.source();
    return (this.data()?.issues ?? []).filter((i) => s === 'All' || i.source === s);
  });

  spendPct(amount: number): number {
    const max = Math.max(...(this.data()?.spendByCategory ?? []).map((s) => s.amount), 1);
    return Math.max(2, Math.round((amount / max) * 100));
  }

  fmt(iso: string): string { return fmtDate(iso, 'd MMM, h:mm a'); }
  due(s: M.DueItem): string { return dueText(s); }
  actionLabel(r: M.MaintenanceIssue): string { return M.ACTION_LABEL[r.action] ?? r.action; }

  /** One button per row; what it does depends on where the issue came from. */
  act(r: M.MaintenanceIssue): void {
    const priority = r.severity === 'Critical' ? 'Critical' : r.severity === 'High' ? 'High' : r.severity === 'Low' ? 'Low' : 'Medium';
    if (r.source === 'Request' && r.referenceId) {
      if (r.action === 'Review') { void this.router.navigate(['/fleet-v2/service/issues'], { queryParams: { open: r.referenceId } }); return; }
      this.busyKey.set(r.key);
      this.api.convertRequest(r.referenceId).subscribe({ next: (id) => this.opened(id), error: () => this.busyKey.set(null) });
      return;
    }
    if (r.source === 'Schedule' && r.referenceId) {
      this.busyKey.set(r.key);
      this.api.workOrderFromSchedule(r.referenceId).subscribe({ next: (id) => this.opened(id), error: () => this.busyKey.set(null) });
      return;
    }
    this.ui.newWorkOrder.set({
      vehicleId: r.vehicleId,
      serviceTypeName: r.title,
      maintenanceType: r.source === 'Prediction' ? 'Preventive' : r.severity === 'Critical' ? 'Emergency' : 'Corrective',
      priority,
      notes: [M.SOURCE_META[r.source].label + ': ' + r.title, r.detail].filter(Boolean).join('\n'),
    });
  }

  private opened(id: number): void {
    this.busyKey.set(null);
    this.ui.changed();
    void this.router.navigate(['/fleet-v2/service/work-orders', id]);
  }
}
