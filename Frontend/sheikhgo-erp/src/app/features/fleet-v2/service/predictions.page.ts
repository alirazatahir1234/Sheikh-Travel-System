import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { DialogComponent } from '../shared/ui';
import { ServiceApi } from './service-api.service';
import { FleetPredictions, Prediction, PredictionComponent } from './service.models';
import { MoneyPipe, SEVERITY_TONE, healthTone, sparkPoints } from './service.util';

/**
 * Design screen 2. Every number comes from the company's own tracker data and work orders (rules, not an AI model);
 * a vehicle without the needed signal shows "No data" instead of a guess.
 */
@Component({
  selector: 'sg-service-predictions',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, MoneyPipe, DialogComponent],
  template: `
    <main class="page-body">
      <p class="muted intro">Forecasts what is likely to fail, when, why, and the cheapest moment to fix it — from your trackers and service history.</p>
      @if (error()) { <div class="banner bad" role="alert">{{ error() }}</div> }
      @if (data(); as d) {
        <div class="card cov" role="list" aria-label="Signals the predictions can see">
          <b>Signals the model can see</b>
          @for (c of d.coverage; track c.signal) {
            <span class="cv" role="listitem"><span class="dot" [class.part]="c.vehicles < c.total" [class.none]="c.vehicles === 0"></span>{{ c.label }} · {{ c.vehicles }}/{{ c.total }}</span>
          }
          @if (obdMissing()) { <span class="muted small">Fault codes and coolant need an OBD tracker (e.g. Teltonika with OBD).</span> }
        </div>

        <div class="pr-grid">
          <section class="list" aria-label="Likely in the next 30 days">
            <h2>Likely in the next 30 days</h2>
            @for (p of d.predictions; track p.key) {
              <button type="button" class="pcard" [class.on]="p.key === sel()?.key" (click)="selKey.set(p.key)">
                <span class="row-sb"><b>{{ p.plate }} · {{ p.part }}</b><span class="pill sq" [style.background]="sev[p.severity].bg" [style.color]="sev[p.severity].fg">{{ p.severity }}</span></span>
                <span class="small muted2">{{ p.headline }}</span>
                <span class="meta"><span>Window <b>{{ p.window }}</b></span><span>Confidence <b>{{ p.confidence }}%</b></span><span>If ignored <b class="bad-t">{{ p.ifIgnored }}</b></span></span>
              </button>
            } @empty { <div class="card card-pad muted small">Nothing is likely to fail in the next 30 days from the data the trackers send.</div> }
          </section>

          @if (sel(); as p) {
            <section class="card detail">
              <div class="row-sb top">
                <div><span class="eyebrow">Prediction · {{ p.model }}</span><h2>{{ p.plate }} · {{ p.part }}</h2><p class="muted2">{{ p.headline }}</p></div>
                <div class="life"><span class="muted small">Remaining life</span><b>{{ p.remaining }}</b></div>
              </div>
              <div class="lbar"><span [style.width.%]="p.lifePct" [style.background]="sev[p.severity].bg === '#FFFFFF' ? '#B42318' : (p.lifePct < 30 ? '#B42318' : '#B45309')"></span></div>
              <div class="row-sb small muted"><span>Today</span><span>Failure window: {{ p.window }}</span></div>
              <h3>Why the prediction says so</h3>
              @for (e of p.evidence; track e.label) {
                <div class="ev">
                  @if (spark(e.series); as pts) { <svg width="96" height="28" viewBox="0 0 96 28" role="img" [attr.aria-label]="e.label + ' trend'"><polyline [attr.points]="pts" fill="none" stroke="#5B3DB5" stroke-width="2"/></svg> }
                  @else { <span class="nospark" aria-hidden="true"></span> }
                  <span><b>{{ e.label }}</b><span class="small muted block">{{ e.note }}</span></span>
                </div>
              }
              <div class="rec">
                <h3>Recommended action</h3>
                <span>{{ p.action }}</span>
                @if (p.bundle) { <span class="small muted2">{{ p.bundle }}</span> }
                <span class="small">
                  @if (p.costNow != null) { Fix now <b>{{ p.costNow | money: d.currencyCode }}</b> }
                  @if (p.costIfFails != null) { · If it fails on the road <b class="bad-t">{{ p.costIfFails | money: d.currencyCode }}</b> }
                  @if (p.costNow == null && p.costIfFails == null) { <span class="muted">Costs appear once your work orders have this kind of job.</span> }
                </span>
              </div>
              <div class="actions">
                <a class="btn primary" [routerLink]="['/fleet-v2/service/vehicles', p.vehicleId]">Open vehicle health</a>
                @if (canManageWo) { <a class="btn" routerLink="/fleet-v2/service/requests" [queryParams]="{ new: 1 }">Create work order</a> }
                @if (canManageWo) { <button type="button" class="btn" (click)="feedbackFor.set(p)">Not accurate…</button> }
              </div>
              <p class="muted small">Predictions are guidance from tracker data, not a guarantee. A mechanic's “not accurate” lowers the confidence for that vehicle and part.</p>
            </section>
          }
        </div>

        <section class="card clip">
          <div class="row-sb pad"><h2>Fleet component health</h2>
            <span class="legend small"><span class="lg" style="background:#D6EFE6"></span>Healthy 70–100<span class="lg" style="background:#FDE7C7"></span>Watch 40–69<span class="lg" style="background:#F7C9C4"></span>Act &lt;40<span class="lg" style="background:#EEF1F0"></span>No data</span></div>
          <div class="tbl-wrap"><table class="tbl hm">
            <thead><tr><th>Vehicle</th><th class="num">Score</th>@for (c of components; track c) { <th>{{ c === 'Oil' ? 'Oil life' : c }}</th> }</tr></thead>
            <tbody>@for (h of d.heatmap; track h.vehicleId) {
              <tr><td><a [routerLink]="['/fleet-v2/service/vehicles', h.vehicleId]"><b>{{ h.plate }}</b></a><div class="muted small">{{ h.model }}</div></td>
                <td class="num score">{{ h.score ?? '—' }}</td>
                @for (c of h.cells; track c.component) {
                  <td><span class="cell" [style.background]="tone(c.health).bg" [style.color]="tone(c.health).fg" [attr.aria-label]="c.component + ': ' + (c.health ?? 'no data')">{{ c.health ?? '—' }}</span></td>
                }</tr>
            } @empty { <tr><td colspan="9" class="empty">No vehicles yet.</td></tr> }</tbody>
          </table></div>
        </section>

        @if (d.insights.length) {
          <section class="ins">
            @for (i of d.insights; track i.kind + i.vehicleId) {
              <div class="card card-pad"><span class="eyebrow">{{ insightLabel(i.kind) }}</span><b>{{ i.title }}</b><span class="small muted2">{{ i.detail }}</span>
                <a class="small" [routerLink]="i.kind === 'IntervalTuning' ? '/fleet-v2/service/programs' : ['/fleet-v2/service/vehicles', i.vehicleId]">{{ i.kind === 'IntervalTuning' ? 'Open schedules →' : 'Open vehicle →' }}</a></div>
            }
          </section>
        }
      } @else if (!error()) { <div class="card card-pad muted">Loading…</div> }
    </main>

    @if (feedbackFor(); as p) {
      <sg-dialog [title]="'Not accurate: ' + p.plate + ' · ' + p.part" (closed)="feedbackFor.set(null)">
        <p class="muted small">Tell us what the mechanic found. Confidence for this part of this vehicle goes down; after two reports in 30 days it stops being predicted.</p>
        <label class="field">What was found (optional)<input [(ngModel)]="feedbackNote" maxlength="500" /></label>
        <ng-container foot><button type="button" class="btn" (click)="feedbackFor.set(null)">Cancel</button>
          <button type="button" class="btn primary" (click)="sendFeedback(p)">Send</button></ng-container>
      </sg-dialog>
    }`,
  styles: [`
    .intro{margin:0;font-size:13px}.small{font-size:12px}.block{display:block}.muted2{color:#4A5753}.bad-t{color:#B42318}.clip{overflow:hidden}.pad{padding:14px 16px}
    .row-sb{display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap}.row-sb h2{margin:0}
    .cov{display:flex;flex-wrap:wrap;gap:8px 20px;align-items:center;padding:12px 16px;font-size:13px}
    .cv{display:flex;align-items:center;gap:6px}.dot{width:8px;height:8px;border-radius:9px;background:#17735F}.dot.part{background:#B45309}.dot.none{background:#9CA3AF}
    .pr-grid{display:grid;grid-template-columns:minmax(280px,380px) minmax(0,1fr);gap:16px;align-items:start}@media (max-width:1000px){.pr-grid{grid-template-columns:minmax(0,1fr)}}
    .list{display:flex;flex-direction:column;gap:10px}.list h2{margin:0;font-size:16px}
    .pcard{text-align:left;font:inherit;color:inherit;cursor:pointer;background:#fff;border:1.5px solid var(--sg-line);border-radius:var(--radius-lg);padding:14px;display:flex;flex-direction:column;gap:8px}
    .pcard.on{border-color:#5B3DB5}.meta{display:flex;gap:14px;flex-wrap:wrap;font-size:12px;color:var(--sg-muted)}.meta b{color:var(--sg-ink)}.meta .bad-t{color:#B42318}
    .detail{padding:20px;display:flex;flex-direction:column;gap:12px}.detail h2{margin:2px 0;font-size:20px}.detail h3{margin:6px 0 0;font-size:14px}
    .eyebrow{font-size:11px;font-weight:700;color:#5B3DB5;text-transform:uppercase;letter-spacing:.06em}
    .life{display:flex;flex-direction:column;align-items:flex-end}.life b{font-size:24px}
    .lbar{height:10px;border-radius:99px;background:var(--sg-line-3)}.lbar span{display:block;height:10px;border-radius:99px}
    .ev{display:flex;gap:12px;align-items:center;padding:8px 10px;border-radius:10px;background:var(--sg-surface-2);border:1px solid var(--sg-line-3)}
    .nospark{width:96px;height:28px;flex-shrink:0}
    .rec{display:flex;flex-direction:column;gap:6px;padding:12px;border-radius:12px;background:#F2FAF7;border:1px solid #CFE7DF}.rec h3{margin:0;color:#0F5546}
    .actions{display:flex;gap:8px;flex-wrap:wrap}
    .legend{display:flex;gap:6px;align-items:center;flex-wrap:wrap;color:var(--sg-muted)}.lg{width:12px;height:12px;border-radius:3px;margin-left:8px}
    .hm td{padding:4px}.cell{display:flex;align-items:center;justify-content:center;height:40px;min-width:52px;border-radius:6px;font-weight:700;font-size:13px}.score{font-size:17px;font-weight:800}
    .ins{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(300px,100%),1fr));gap:14px}.ins .card{display:flex;flex-direction:column;gap:6px}
  `],
})
export class ServicePredictionsPage {
  private readonly api = inject(ServiceApi);
  private readonly toast = inject(ToastService);
  private readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);
  readonly canManageWo = this.auth.hasPermission('Maintenance.WorkOrder.Manage');
  readonly sev = SEVERITY_TONE;
  readonly components: PredictionComponent[] = ['Engine', 'Battery', 'Brakes', 'Tyres', 'Cooling', 'Oil', 'AC'];
  readonly data = signal<FleetPredictions | null>(null);
  readonly error = signal<string | null>(null);
  readonly selKey = signal<string | null>(null);
  readonly feedbackFor = signal<Prediction | null>(null);
  feedbackNote = '';
  readonly sel = computed(() => { const d = this.data(); return d?.predictions.find((p) => p.key === this.selKey()) ?? d?.predictions[0] ?? null; });
  readonly obdMissing = computed(() => { const c = this.data()?.coverage.find((x) => x.signal === 'Obd'); return !!c && c.vehicles < c.total; });

  constructor() { effect(() => { this.tenant.version(); untracked(() => this.load()); }); }

  load(): void {
    this.error.set(null);
    this.api.predictions().subscribe({ next: (d) => this.data.set(d), error: (e) => this.error.set(apiErrorMessage(e, 'Predictions could not be loaded.')) });
  }

  sendFeedback(p: Prediction): void {
    this.feedbackFor.set(null);
    this.api.predictionFeedback(p.vehicleId, p.component, 'Inaccurate', this.feedbackNote.trim() || undefined).subscribe({
      next: () => { this.feedbackNote = ''; this.toast.show('Thanks — the confidence for this part goes down.'); this.load(); },
      error: (e) => this.toast.error(apiErrorMessage(e)),
    });
  }

  spark(series: (number | null)[]): string { return sparkPoints(series); }
  tone = healthTone;
  insightLabel(k: string): string { return k === 'IntervalTuning' ? 'Interval tuning' : k === 'DriverLink' ? 'Driver link' : 'Repair or replace'; }
}
