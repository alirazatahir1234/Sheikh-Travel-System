import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Subject, debounceTime } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { DUTY, dur, fmtDate } from '../core/format';
import { DriverAvailability, DriverRoster, DriverRow } from '../core/models';
import { TenantService } from '../core/tenant.service';

@Component({
  selector: 'sg-roster-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, FormsModule],
  template: `
    <main class="page-body">
      @if (data(); as d) {
        <div class="kpis k6">
          <div class="kpi"><div class="k-label">Roster</div><div class="k-val">{{ d.kpis.roster }}</div><div class="k-sub">{{ d.kpis.active }} active · {{ d.kpis.offDuty }} off duty</div></div>
          <div class="kpi"><div class="k-label">On trip</div><div class="k-val" style="color:#15803D">{{ d.kpis.onTrip }}</div><div class="k-sub">{{ d.kpis.utilizationPct }}% utilization</div></div>
          <div class="kpi"><div class="k-label">Available to dispatch</div><div class="k-val" style="color:#0B7A70">{{ d.kpis.available }}</div><div class="k-sub">{{ d.kpis.availableNames.join(', ') || 'nobody free' }}</div></div>
          <div class="kpi"><div class="k-label">Avg safety score</div><div class="k-val">{{ d.kpis.avgSafety }}</div><div class="k-sub">last 7 days</div></div>
          <div class="kpi" [class.bad]="d.kpis.cannotDispatch > 0"><div class="k-label">Cannot dispatch</div><div class="k-val">{{ d.kpis.cannotDispatch }}</div><div class="k-sub">license expired</div></div>
          <div class="kpi" [class.warn]="d.kpis.needsReview > 0"><div class="k-label">Needs review</div><div class="k-val">{{ d.kpis.needsReview }}</div><div class="k-sub">expiry, verification, conflict</div></div>
        </div>
      } @else { <div class="kpis k6">@for (i of [1,2,3,4,5,6]; track i) { <div class="skeleton" style="height:84px"></div> }</div> }

      <div class="split">
        <section class="card tblcard">
          <div class="filters">
            @for (c of chips(); track c.key) {
              <button type="button" class="chip big" [attr.aria-pressed]="av() === c.key" (click)="av.set(c.key)">{{ c.label }} · {{ c.n }}</button>
            }
            <span class="spacer"></span>
            <label class="search s220"><svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><circle cx="11" cy="11" r="7"/><path d="m20 20-3.5-3.5"/></svg>
              <input aria-label="Search drivers" placeholder="Name, phone, license" (input)="q$.next($any($event.target).value)" /></label>
            <select class="select" aria-label="Branch" [ngModel]="branchId()" (ngModelChange)="branchId.set($event)">
              <option [ngValue]="null">All branches</option>@for (b of data()?.branches ?? []; track b.name) { @if (b.id) { <option [ngValue]="b.id">{{ b.name }}</option> } }
            </select>
          </div>
          <div class="tbl-wrap">
            <table class="tbl" style="min-width:900px">
              <thead><tr><th>Driver</th><th>Duty</th><th>Vehicle</th><th>Today</th><th>Safety</th><th>License</th><th>Verified</th><th style="text-align:right">Actions</th></tr></thead>
              <tbody>
                @for (r of rows(); track r.id) {
                  <tr>
                    <td><a class="who" [routerLink]="['/drivers', r.id]">
                      <span class="avatar soft" style="position:relative;font-size:12px">{{ r.initials }}<span class="presence" [style.background]="duty(r.availability).dot"></span></span>
                      <span style="line-height:1.35"><b style="display:block">{{ r.name }}</b><span class="sub">{{ r.phone }}</span></span></a></td>
                    <td><span class="pill" [style.background]="duty(r.availability).bg" [style.color]="duty(r.availability).fg">{{ duty(r.availability).label }}</span><div class="sub" style="margin-top:4px">{{ r.availabilityNote }}</div></td>
                    <td>@if (r.vehicleId) { <a class="strong" [routerLink]="['/vehicles', r.vehicleId]">{{ r.vehiclePlate }}</a> } @else { <span class="sub">—</span> }
                      @if (r.conflictWith) { <div class="conf">Also on {{ r.conflictWith }}</div> }</td>
                    <td><div class="util" [attr.aria-label]="r.todayUtilizationPct + '% of shift driving'"><span [style.width.%]="r.todayUtilizationPct"></span></div>
                      <div class="sub" style="margin-top:4px">{{ todayText(r) }}</div></td>
                    <td><div class="sc-row"><span class="score num" [style.color]="scoreColor(r.safetyScore)">{{ r.safetyScore }}</span><span class="sub">{{ r.eventsSummary }}</span></div></td>
                    <td class="nw"><div class="num">{{ r.licenseNo ?? '—' }}</div><span class="lic" [style.color]="licColor(r)">{{ licText(r) }}</span></td>
                    <td><span class="pill sq" [class.ok]="r.verification === 'Verified'" [class.warn]="r.verification === 'Pending'" [class.bad]="r.verification === 'Rejected'">{{ r.verification }}</span></td>
                    <td><div class="acts">
                      <a class="btn sm" [routerLink]="['/drivers', r.id]" [attr.aria-label]="'Open ' + r.name">Profile</a>
                      <a class="btn sm" [class.dis]="r.blocked" [routerLink]="['/fleet/assignments/new']" [queryParams]="{ driverId: r.id }" [attr.aria-label]="'Assign ' + r.name">Assign</a>
                    </div></td>
                  </tr>
                } @empty { <tr><td colspan="8" class="empty">{{ data() ? 'No drivers match.' : 'Loading…' }}</td></tr> }
              </tbody>
            </table>
          </div>
        </section>

        <aside class="side">
          <section class="card card-pad">
            <h2>Needs attention</h2>
            <ul class="att">
              @for (a of data()?.attention ?? []; track $index) {
                <li [class]="a.severity">
                  <div class="a-t">{{ a.title }}</div><div class="a-d">{{ a.detail }}</div>
                  @if (a.actionLabel && a.actionRoute) { <a class="btn sm" [routerLink]="a.actionRoute">{{ a.actionLabel }}</a> }
                  @else if (a.actionRoute) { <a class="more" [routerLink]="a.actionRoute">Open profile →</a> }
                </li>
              } @empty { <li class="muted">{{ data() ? 'All clear.' : 'Loading…' }}</li> }
            </ul>
          </section>
          @if (data(); as d) {
            <section class="card card-pad">
              <h2>Duty right now</h2>
              <div class="dbar" role="img" [attr.aria-label]="d.dutyOnTrip + ' on trip, ' + d.dutyAvailable + ' available, ' + d.dutyOff + ' off'">
                <span [style.flex]="d.dutyOnTrip" style="background:#16A34A"></span><span [style.flex]="d.dutyAvailable" style="background:#0FAF9F"></span><span [style.flex]="d.dutyOff" style="background:#94A3B8"></span>
              </div>
              <div class="dleg">
                <span><span><b style="color:#16A34A">●</b> On trip</span><b>{{ d.dutyOnTrip }}</b></span>
                <span><span><b style="color:#0FAF9F">●</b> Available</span><b>{{ d.dutyAvailable }}</b></span>
                <span><span><b style="color:#94A3B8">●</b> Off duty / leave</span><b>{{ d.dutyOff }}</b></span>
              </div>
            </section>
          }
        </aside>
      </div>
    </main>`,
  styles: [`
    .k6 { grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); }
    .k6 .kpi { padding: 12px 14px; } .k6 .k-val { margin-top: 2px; } .k6 .k-sub { margin-top: 2px; }
    .split { display: flex; flex-wrap: wrap; gap: 16px; align-items: flex-start; }
    .tblcard { flex: 999 1 640px; min-width: 0; overflow: hidden; }
    .side { flex: 1 1 300px; min-width: 0; display: flex; flex-direction: column; gap: 16px; }
    .filters { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; padding: 12px 14px; border-bottom: 1px solid var(--sg-line); }
    .chip.big { height: 32px; padding: 0 11px; }
    .s220 { width: 220px; max-width: 100%; height: 34px; border-radius: 8px; }
    .who { display: flex; align-items: center; gap: 10px; color: var(--sg-ink); text-decoration: none; }
    .presence { position: absolute; right: -1px; bottom: -1px; width: 11px; height: 11px; border-radius: 50%; border: 2px solid #fff; }
    .strong { font-weight: 700; text-decoration: none; }
    .conf { margin-top: 4px; font-size: 11px; font-weight: 700; color: #991B1B; }
    .util { display: flex; height: 6px; width: 110px; border-radius: 3px; background: var(--sg-line); overflow: hidden; } .util span { background: #16A34A; }
    .score { font-size: 16px; font-weight: 800; }
    .sc-row { display: flex; align-items: center; gap: 8px; }
    .nw { white-space: nowrap; }
    .lic { font-size: 12px; font-weight: 600; }
    .acts { display: flex; gap: 4px; justify-content: flex-end; }
    .dis { opacity: .45; pointer-events: none; }
    .att { list-style: none; margin: 12px 0 0; padding: 0; display: flex; flex-direction: column; gap: 10px; }
    .att li { padding: 10px 12px; border-radius: 10px; border: 1px solid var(--sg-line); display: flex; flex-direction: column; gap: 6px; align-items: flex-start; }
    .att li.danger { background: #FEF2F2; border-color: #FECACA; } .att li.danger .a-t { color: #991B1B; }
    .att li.warn { background: var(--warn-surface); border-color: var(--warn-line); } .att li.warn .a-t { color: var(--warn-fg); }
    .att li.info { background: var(--sg-surface-2); }
    .a-t { font-size: 13px; font-weight: 700; } .a-d { font-size: 12px; color: var(--sg-ink-2); }
    .more { font-size: 12px; font-weight: 600; text-decoration: none; }
    .dbar { display: flex; height: 12px; border-radius: 6px; overflow: hidden; margin-top: 12px; background: var(--sg-line); }
    .dleg { display: flex; flex-direction: column; gap: 8px; margin-top: 12px; font-size: 13px; }
    .dleg > span { display: flex; justify-content: space-between; }
    /* Phone: the split collapses so the side rail sits below the table card; grow the search field,
       let filters wrap tidy, and align the row action buttons to the left so the thumb reaches them. */
    @media (max-width: 640px) {
      .split { gap: 12px; }
      .tblcard, .side { flex: 1 1 100%; }
      .filters { padding: 10px 12px; gap: 6px; }
      .s220 { width: 100%; height: 42px; font-size: 15px; }
      .chip.big { height: 36px; }
      .util { width: 86px; }
      .acts { justify-content: flex-start; flex-wrap: wrap; }
      .att li { padding: 12px; }
    }
  `],
})
export class RosterPage {
  private api = inject(FleetApi);
  private tenant = inject(TenantService);
  private destroy = inject(DestroyRef);

  data = signal<DriverRoster | null>(null);
  all = signal<DriverRoster | null>(null);
  av = signal<DriverAvailability | 'all'>('all');
  q = signal(''); q$ = new Subject<string>();
  branchId = signal<number | null>(null);

  rows = computed(() => {
    const d = this.data(); if (!d) return [];
    const t = this.q().trim().toLowerCase();
    return d.rows.filter((r) => (this.av() === 'all' || r.availability === this.av()) && (this.branchId() == null || r.branchId === this.branchId()) &&
      (!t || r.name.toLowerCase().includes(t) || (r.licenseNo ?? '').toLowerCase().includes(t) || r.phone.replace(/\D/g, '').includes(t.replace(/\D/g, '') || '¤')));
  });
  chips = computed(() => {
    const r = this.data()?.rows ?? [];
    return [
      { key: 'all' as const, label: 'All', n: r.length },
      { key: 'OnTrip' as const, label: 'On trip', n: r.filter((x) => x.availability === 'OnTrip').length },
      { key: 'Available' as const, label: 'Available', n: r.filter((x) => x.availability === 'Available').length },
      { key: 'OffDuty' as const, label: 'Off duty', n: r.filter((x) => x.availability === 'OffDuty').length },
    ];
  });

  duty = (a: DriverAvailability) => DUTY[a];
  scoreColor = (s: number) => (s >= 90 ? '#15803D' : s >= 80 ? '#0F1F1D' : '#B45309');
  licColor = (r: DriverRow) => ['#166534', '#92400E', '#991B1B'][r.licenseSeverity];
  licText(r: DriverRow): string {
    if (!r.licenseExpiresOn) return 'No license on file';
    if (r.licenseSeverity === 2) return `Expired ${fmtDate(r.licenseExpiresOn, 'd MMM')}`;
    if (r.licenseSeverity === 1) return `Expires in ${Math.max(0, Math.round((new Date(r.licenseExpiresOn).getTime() - Date.now()) / 86400000))} days`;
    return `Valid · ${fmtDate(r.licenseExpiresOn, 'MMM yyyy')}`;
  }
  todayText(r: DriverRow): string {
    if (r.availability === 'OffDuty') return 'Off duty';
    if (!r.todayDriveMin) return 'No activity today';
    return `${dur(r.todayDriveMin)} · ${Math.round(r.todayKm)} km`;
  }

  constructor() {
    this.q$.pipe(debounceTime(150), takeUntilDestroyed(this.destroy)).subscribe((v) => this.q.set(v));
    effect(() => { this.tenant.version(); untracked(() => this.api.roster({}).subscribe((d) => this.data.set(d))); });
  }
}
