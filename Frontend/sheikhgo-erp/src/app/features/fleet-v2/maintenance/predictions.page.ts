import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PredictiveMaintenanceAlert } from '../../../core/models/maintenance.model';
import { ago, fmtDate } from '../core/format';
import { TenantService } from '../core/tenant.service';
import { MaintenanceApi, daysUntil, kmText } from './maintenance-api.service';
import * as M from './maintenance-models';
import { ServiceUi } from './service-ui';

const SEV_RANK: Record<string, number> = { Critical: 4, High: 3, Warning: 2, Medium: 2, Info: 1, Low: 1 };

/** Predictive maintenance (design: AiPredictions artboard): signal coverage, ranked forecasts with the reasons, fleet component matrix. */
@Component({
  selector: 'sg-service-predictions',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <main class="page-body">
      <div class="intro">
        <div><h2 class="h2">Predictive maintenance</h2>
          <span class="muted s">What is likely to need work, when, and why — from odometer trend, service intervals and service history. Guidance, not a guarantee.</span></div>
        <span class="muted s">@if (d(); as d) { Updated {{ agoTxt(d.generatedAtUtc) }} }</span>
      </div>

      @if (d(); as d) {
        <section class="card cov">
          <b class="s">Signals the forecast can use</b>
          <span class="sig"><i [class.ok-d]="d.coverage.withTracker === d.coverage.totalVehicles" [class.warn-d]="d.coverage.withTracker < d.coverage.totalVehicles"></i>GPS tracker (odometer, km/day) · {{ d.coverage.withTracker }}/{{ d.coverage.totalVehicles }}</span>
          <span class="sig"><i [class.ok-d]="d.coverage.withFuelLogsLast90Days * 2 >= d.coverage.totalVehicles" [class.warn-d]="d.coverage.withFuelLogsLast90Days * 2 < d.coverage.totalVehicles"></i>Fuel logs, last 90 days · {{ d.coverage.withFuelLogsLast90Days }}/{{ d.coverage.totalVehicles }}</span>
          <span class="sig"><i [class.ok-d]="d.coverage.withServiceHistory * 2 >= d.coverage.totalVehicles" [class.warn-d]="d.coverage.withServiceHistory * 2 < d.coverage.totalVehicles"></i>Service history · {{ d.coverage.withServiceHistory }}/{{ d.coverage.totalVehicles }}</span>
          <span class="sig"><i [class.ok-d]="d.coverage.withOilChangeHistory * 2 >= d.coverage.totalVehicles" [class.warn-d]="d.coverage.withOilChangeHistory * 2 < d.coverage.totalVehicles"></i>Oil change recorded · {{ d.coverage.withOilChangeHistory }}/{{ d.coverage.totalVehicles }}</span>
          <a class="s" routerLink="/fleet-v2/vehicles/register" style="margin-left:auto">Improve coverage →</a>
        </section>

        <div class="split">
          <section class="list">
            <h3>Likely in the next 30 days · {{ next30().length }}</h3>
            @for (p of ranked(); track key(p)) {
              <button type="button" class="pred" [class.sel]="key(p) === selKey()" (click)="selKey.set(key(p))">
                <span class="row-sb"><b>{{ p.vehicleRegistration || p.vehicleName }} · {{ p.title }}</b><span class="pill sq" [class.bad]="rank(p) >= 3" [class.warn]="rank(p) === 2" [class.neutral]="rank(p) <= 1">{{ p.severity }}</span></span>
                <span class="muted s">{{ p.message }}</span>
                <span class="meta">@if (p.predictedDueDate) { <span>Window <b>{{ windowText(p) }}</b></span> }@if (p.remainingKm != null) { <span>Left <b>{{ km(p.remainingKm) }}</b></span> }<span>Category <b>{{ p.category }}</b></span></span>
              </button>
            } @empty { <div class="card empty">No predictions inside the planning horizon. Keep odometer and service history current for better forecasts.</div> }
          </section>

          @if (sel(); as s) {
            <section class="card detail">
              <div class="row-sb top">
                <div><span class="eyebrow ai">Prediction · {{ s.category }}</span><h2 class="big">{{ s.vehicleRegistration || s.vehicleName }} · {{ s.title }}</h2><span class="muted">{{ s.message }}</span></div>
                <div class="life"><span class="sub">Remaining life</span><b>{{ life(s) }}%</b></div>
              </div>
              <div class="lifebar"><div [style.width.%]="life(s)" [style.background]="lifeColor(s)"></div></div>
              <div class="row-sb sub"><span>Today</span><span>@if (s.predictedDueDate) { Due window: {{ windowText(s) }} } @else { Due by odometer }</span></div>

              <h3>Why the forecast says so</h3>
              <ul class="why">
                @if (s.progressPercent != null) { <li><b>{{ round(s.progressPercent) }}% of the interval used</b><span class="sub">since the last recorded service</span></li> }
                @if (s.dueMileage != null) { <li><b>Due at {{ km(s.dueMileage) }}</b><span class="sub">{{ s.remainingKm != null ? km(s.remainingKm) + ' left at the current odometer' : '' }}</span></li> }
                @if (avgKm(s) != null) { <li><b>About {{ avgKm(s) }} km per day</b><span class="sub">average use of this vehicle</span></li> }
                @if (s.predictedDueDate) { <li><b>Expected around {{ fmt(s.predictedDueDate) }}</b><span class="sub">at the current daily distance</span></li> }
              </ul>

              <div class="reco">
                <h3>Recommended action</h3>
                <span class="s">Plan “{{ s.title }}” before {{ s.predictedDueDate ? fmt(s.predictedDueDate) : 'the due odometer' }}. Book it together with any PM due on the same vehicle so it is one workshop visit.</span>
              </div>
              <div class="acts">
                @if (api.can('workOrder')) { <button type="button" class="btn primary" (click)="plan(s)" [disabled]="tenant.readOnly()">Plan service</button> }
                <a class="btn" [routerLink]="['/fleet-v2/service/vehicles', s.vehicleId]">Open vehicle health</a>
              </div>
              <span class="sub">Forecasts use telematics and service records. Closing work orders with odometer out keeps them accurate.</span>
            </section>
          }
        </div>

        <section class="card clip">
          <div class="sec-head"><h2>Fleet component health</h2>
            <div class="legend"><span><i style="background:#D6EFE6"></i>Healthy 70–100</span><span><i style="background:#FDE7C7"></i>Watch 40–69</span><span><i style="background:#F7C9C4"></i>Act &lt;40</span><span><i style="background:#EEF1F0"></i>No data</span></div></div>
          <div class="tbl-wrap"><table class="tbl hm" style="min-width:760px">
            <thead><tr><th>Vehicle</th><th>Score</th><th>Oil life</th><th>Tyres</th><th>Engine service</th><th>Worst PM task</th><th>km / day</th><th>Tracker</th></tr></thead>
            <tbody>
              @for (v of vehicles(); track v.vehicleId) {
                <tr>
                  <td><a class="strong" [routerLink]="['/fleet-v2/service/vehicles', v.vehicleId]">{{ v.vehicleRegistration || v.vehicleName }}</a><div class="sub">{{ km(v.currentMileage) }}</div></td>
                  <td class="score">{{ v.healthScore ?? '—' }}</td>
                  @for (c of [v.oilRemainingPct, v.tireRemainingPct, v.engineRemainingPct, v.worstScheduleRemainingPct]; track $index) {
                    <td><div class="cell" [style.background]="cell(c).bg" [style.color]="cell(c).fg">{{ cell(c).text }}</div></td>
                  }
                  <td class="num">{{ v.avgDailyKm == null ? '—' : round(v.avgDailyKm) }}</td>
                  <td>@if (v.hasTracker) { <span class="pill sq ok">Yes</span> } @else { <span class="pill sq neutral">No</span> }</td>
                </tr>
              } @empty { <tr><td colspan="8" class="empty">No active vehicles.</td></tr> }
            </tbody>
          </table></div>
        </section>
      } @else if (loading()) {
        <div class="card skeleton" style="height:60px"></div><div class="card skeleton" style="height:420px"></div>
      } @else {
        <div class="card empty">Could not load predictions. <button type="button" class="btn sm" (click)="load()">Try again</button></div>
      }
    </main>`,
  styles: [`
    .s{font-size:13px}.sub{font-size:12px;color:var(--sg-muted)}.intro{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:flex-end;gap:10px}
    .intro .h2{font-size:18px;margin:0 0 4px}
    .cov{display:flex;flex-wrap:wrap;gap:10px 20px;align-items:center;padding:12px 16px}
    .sig{display:flex;align-items:center;gap:6px;font-size:13px}.sig i{width:8px;height:8px;border-radius:9px;background:#94A3B8}
    .sig i.ok-d{background:#17735F}.sig i.warn-d{background:#B54708}
    .split{display:flex;flex-wrap:wrap;gap:16px;align-items:flex-start}.list{flex:1 1 360px;min-width:0;display:flex;flex-direction:column;gap:10px}
    .list h3,.detail h3{margin:0;font-size:15px}
    .pred{text-align:left;cursor:pointer;background:#fff;border:1.5px solid var(--sg-line);border-radius:14px;padding:14px;display:flex;flex-direction:column;gap:8px;color:var(--sg-ink)}
    .pred.sel{border-color:#5B3DB5;background:#FAF8FF}.row-sb{display:flex;justify-content:space-between;gap:10px;align-items:flex-start}
    .meta{display:flex;flex-wrap:wrap;gap:14px;font-size:12px;color:var(--sg-muted)}.meta b{color:var(--sg-ink)}
    .detail{flex:999 1 520px;min-width:0;padding:20px;display:flex;flex-direction:column;gap:14px}
    .eyebrow.ai{color:#5B3DB5}.big{margin:2px 0 4px;font-size:20px}.life{display:flex;flex-direction:column;align-items:flex-end}.life b{font-size:28px}
    .lifebar{height:10px;border-radius:99px;background:var(--sg-line-3)}.lifebar div{height:10px;border-radius:99px}
    .why{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:8px}
    .why li{display:flex;flex-direction:column;gap:2px;padding:10px 12px;border-radius:10px;background:var(--sg-surface-2);border:1px solid var(--sg-line-3);font-size:13px}
    .reco{display:flex;flex-direction:column;gap:6px;padding:12px 14px;border-radius:12px;background:#F2FAF7;border:1px solid #CFE7DF}.reco h3{color:#0F5546}
    .acts{display:flex;flex-wrap:wrap;gap:8px}
    .clip{overflow:hidden}.sec-head{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:10px;padding:14px 16px}
    .legend{display:flex;flex-wrap:wrap;gap:12px;font-size:12px;color:var(--sg-muted)}.legend span{display:flex;gap:6px;align-items:center}.legend i{width:12px;height:12px;border-radius:3px}
    .hm td{padding:8px}.cell{height:40px;display:flex;align-items:center;justify-content:center;font-size:13px;font-weight:700;border-radius:6px}
    .score{font-size:18px;font-weight:800}
  `],
})
export class ServicePredictionsPage {
  api = inject(MaintenanceApi);
  tenant = inject(TenantService);
  private ui = inject(ServiceUi);

  d = signal<M.MaintenancePredictions | null>(null);
  loading = signal(true);
  selKey = signal<string | null>(null);
  agoTxt = ago;
  km = kmText;
  round = Math.round;
  cell = M.healthCell;

  ranked = computed(() => [...(this.d()?.predictions ?? [])].sort((a, b) =>
    this.rank(b) - this.rank(a) || (daysUntil(a.predictedDueDate) ?? 9999) - (daysUntil(b.predictedDueDate) ?? 9999)));
  next30 = computed(() => this.ranked().filter((p) => { const n = daysUntil(p.predictedDueDate); return n == null ? (p.remainingKm ?? 1) <= 0 : n <= 30; }));
  sel = computed(() => this.ranked().find((p) => this.key(p) === this.selKey()) ?? this.ranked()[0] ?? null);
  vehicles = computed(() => [...(this.d()?.vehicles ?? [])].sort((a, b) => (a.healthScore ?? 101) - (b.healthScore ?? 101)));

  constructor() { effect(() => { this.tenant.version(); this.ui.version(); untracked(() => this.load()); }); }

  load(): void {
    this.loading.set(true);
    this.api.predictions().subscribe({
      next: (d) => { this.d.set(d); this.loading.set(false); },
      error: () => this.loading.set(false),
    });
  }

  key(p: PredictiveMaintenanceAlert): string { return `${p.vehicleId}-${p.category}-${p.title}`; }
  rank(p: PredictiveMaintenanceAlert): number { return SEV_RANK[p.severity] ?? 1; }
  life(p: PredictiveMaintenanceAlert): number { return Math.max(0, Math.min(100, Math.round(100 - (p.progressPercent ?? 0)))); }
  lifeColor(p: PredictiveMaintenanceAlert): string { const l = this.life(p); return l >= 70 ? '#17735F' : l >= 40 ? '#B54708' : '#B42318'; }
  avgKm(p: PredictiveMaintenanceAlert): number | null {
    const v = this.d()?.vehicles.find((x) => x.vehicleId === p.vehicleId);
    return v?.avgDailyKm == null ? null : Math.round(v.avgDailyKm);
  }
  fmt(iso: string): string { return fmtDate(iso, 'd MMM yyyy'); }
  windowText(p: PredictiveMaintenanceAlert): string {
    const n = daysUntil(p.predictedDueDate);
    if (n == null) return '—';
    return n < 0 ? `overdue ${-n} d` : n === 0 ? 'today' : `in ${n} d · ${fmtDate(p.predictedDueDate, 'd MMM')}`;
  }

  plan(p: PredictiveMaintenanceAlert): void {
    this.ui.newWorkOrder.set({
      vehicleId: p.vehicleId, serviceTypeName: p.title, maintenanceType: 'Preventive',
      priority: this.rank(p) >= 3 ? 'High' : 'Medium', notes: `Predicted: ${p.message}`,
    });
  }
}
