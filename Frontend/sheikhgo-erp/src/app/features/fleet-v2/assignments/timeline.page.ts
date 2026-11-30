import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { NavigationEnd, Router, RouterLink, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { fromZonedDateTimeLocal, toZonedDateInput, zonedAddDays } from '../../../core/utils/zoned-time.util';
import { FleetApi } from '../core/fleet-api.service';
import { FleetLiveService } from '../core/fleet-live.service';
import { BAR, fmtDate, fromLocalInput, toLocalInput } from '../core/format';
import { AttentionItem, Timeline, TimelineBar } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { IconComponent } from '../shared/icon.component';
import { DialogComponent } from '../shared/ui';

const DAY = 86400000;
const WD = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];

@Component({
  selector: 'sg-timeline-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, RouterOutlet, FormsModule, IconComponent, DialogComponent],
  template: `
    <main class="page-body">
      @if (t(); as t) {
        <div class="kpis k6">
          <div class="kpi"><div class="k-label">Active</div><div class="k-val" style="color:#0B7A70">{{ t.kpis.active }}</div><div class="k-sub">{{ t.kpis.fleetAssignedPct }}% of fleet assigned</div></div>
          <div class="kpi" [class.bad]="t.kpis.overdue > 0"><div class="k-label">Overdue</div><div class="k-val">{{ t.kpis.overdue }}</div><div class="k-sub">{{ t.kpis.overdueNote }}</div></div>
          <div class="kpi" [class.warn]="t.kpis.conflicts > 0"><div class="k-label">Conflicts</div><div class="k-val">{{ t.kpis.conflicts }}</div><div class="k-sub">{{ t.kpis.conflictNote }}</div></div>
          <div class="kpi"><div class="k-label">Upcoming</div><div class="k-val" style="color:#6D28D9">{{ t.kpis.upcoming }}</div><div class="k-sub">{{ t.kpis.upcomingNote }}</div></div>
          <div class="kpi"><div class="k-label">Free vehicles</div><div class="k-val">{{ t.kpis.freeVehicles }}</div><div class="k-sub">+{{ t.kpis.draftNotAssignable }} draft not assignable</div></div>
          <div class="kpi"><div class="k-label">Free drivers</div><div class="k-val">{{ t.kpis.freeDrivers }}</div><div class="k-sub">{{ t.kpis.blockedDrivers }} blocked (license)</div></div>
        </div>
      } @else { <div class="kpis k6">@for (i of [1,2,3,4,5,6]; track i) { <div class="skeleton" style="height:84px"></div> }</div> }

      <section class="card clip">
        <div class="toolbar">
          <span class="nav">
            <button type="button" class="btn icon-sm" aria-label="Previous period" (click)="shift(-1)"><sg-icon name="chevronLeft" [size]="16" /></button>
            <span class="range">{{ rangeText() }}</span>
            <button type="button" class="btn icon-sm" aria-label="Next period" (click)="shift(1)"><sg-icon name="chevronRight" [size]="16" /></button>
          </span>
          <button type="button" class="btn md" (click)="from.set(null)">Today</button>
          <span class="seg">
            @for (o of spans; track o.d) { <button type="button" [attr.aria-pressed]="days() === o.d" [class.on]="days() === o.d" (click)="days.set(o.d)">{{ o.l }}</button> }
          </span>
          <select class="select" aria-label="Group rows by" [ngModel]="rowsBy()" (ngModelChange)="rowsBy.set($event)">
            <option value="vehicles">Rows: vehicles</option><option value="drivers">Rows: drivers</option>
          </select>
          <span class="spacer"></span>
          <span class="legend">
            @for (l of legend; track l.k) { <span><span class="sw" [style.background]="bar(l.k).bg" [style.border]="bar(l.k).border"></span>{{ l.l }}</span> }
          </span>
        </div>

        <div class="scroll">
          <div class="gantt" [style.--n]="days()" [style.minWidth.px]="220 + days() * 56">
            <div class="g-head">
              <div class="g-first">{{ rowsBy() === 'vehicles' ? 'VEHICLE' : 'DRIVER' }}</div>
              @for (d of dayCols(); track d.iso) {
                <div class="g-day" [class.today]="d.today"><div class="wd">{{ d.today ? 'Today' : d.wd }}</div><div class="dn">{{ d.n }}</div></div>
              }
            </div>
            @for (r of t()?.rows ?? []; track r.id) {
              <div class="g-row" [style.gridTemplateRows]="'repeat(' + r.lanes + ', 34px)'" [style.opacity]="r.dim ? 0.7 : 1">
                <a class="g-name" [routerLink]="rowsBy() === 'vehicles' ? ['/fleet-v2/vehicles', r.id] : ['/fleet-v2/drivers', r.id]">
                  <b class="num">{{ r.title }}</b><span>{{ r.subtitle }}</span>
                </a>
                @if (todayIdx() >= 0) { <span class="today-col" [style.gridColumn]="(todayIdx() + 2) + ' / ' + (todayIdx() + 3)"></span> }
                @for (b of r.bars; track $index) {
                  @if (place(b); as p) {
                    <a class="g-bar" [routerLink]="link(b, r.id)" [queryParams]="query(b, r.id)"
                       [style.gridColumn]="p" [style.gridRow]="b.lane" [style.background]="bar(b.kind).bg" [style.color]="bar(b.kind).fg" [style.border]="bar(b.kind).border"
                       [attr.aria-label]="b.text + ' · ' + b.sub" [title]="(b.number ? b.number + ' · ' : '') + b.text.replace('◀ ', '') + ' · ' + b.sub">
                      {{ b.text }}<span class="g-sub">{{ b.sub }}</span>
                    </a>
                  }
                }
              </div>
            } @empty { <div class="empty">{{ t() ? 'Nothing to show.' : 'Loading…' }}</div> }
          </div>
        </div>
      </section>

      @if ((t()?.attention ?? []).length) {
        <div class="att">
          @for (a of t()!.attention; track $index) {
            <section class="card card-pad" [class.danger]="a.severity === 'danger'">
              <div class="a-t">{{ a.title }}</div>
              <div class="a-d">{{ a.detail }}</div>
              <div class="a-acts">
                @if (a.kind === 'overdue') {
                  <a class="btn md red" [routerLink]="['/fleet-v2/assignments', a.assignmentId]">{{ a.actionLabel }}</a>
                  <button type="button" class="btn md" (click)="openExtend(a)" [disabled]="tenant.isAllCompanies()">Extend</button>
                } @else if (a.kind === 'unassigned_running') {
                  <a class="btn md primary" routerLink="/fleet-v2/assignments/new" [queryParams]="{ vehicleId: a.vehicleId }">{{ a.actionLabel }}</a>
                  <button type="button" class="btn md" (click)="yard(a)" [disabled]="tenant.isAllCompanies()">Mark yard move</button>
                }
              </div>
            </section>
          }
        </div>
      }
    </main>
    <router-outlet />

    @if (extendFor(); as a) {
      <sg-dialog title="Extend {{ a.title.replace('Overdue return · ', '') }}" (closed)="extendFor.set(null)">
        <label class="field">New expected return<input type="datetime-local" [(ngModel)]="extendTo" /></label>
        <ng-container foot><button type="button" class="btn" (click)="extendFor.set(null)">Cancel</button><button type="button" class="btn primary" [disabled]="!extendTo" (click)="extend(a)">Extend</button></ng-container>
      </sg-dialog>
    }
  `,
  styles: [`
    .k6 { grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); }
    .k6 .kpi { padding: 12px 14px; }
    .clip { overflow: hidden; }
    .toolbar { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; padding: 12px 14px; border-bottom: 1px solid var(--sg-line); }
    .nav { display: flex; align-items: center; gap: 6px; }
    .range { font-size: 14px; font-weight: 700; min-width: 150px; text-align: center; }
    .seg { display: flex; gap: 2px; background: var(--sg-line-3); border-radius: 9px; padding: 3px; }
    .seg button { height: 30px; padding: 0 10px; border: 0; border-radius: 7px; background: transparent; font-size: 12px; font-weight: 600; color: var(--sg-ink-2); cursor: pointer; }
    .seg button.on { background: #fff; color: var(--sg-primary-dark); box-shadow: 0 1px 3px rgba(12,42,39,.15); }
    .legend { display: flex; flex-wrap: wrap; gap: 12px; font-size: 12px; color: var(--sg-ink-2); }
    .legend > span { display: inline-flex; align-items: center; gap: 6px; }
    .sw { width: 14px; height: 10px; border-radius: 3px; box-sizing: border-box; }
    .scroll { overflow-x: auto; }
    .gantt { --n: 14; }
    .g-head, .g-row { display: grid; grid-template-columns: 220px repeat(var(--n), minmax(56px, 1fr)); }
    .g-head { border-bottom: 1px solid var(--sg-line); background: var(--sg-surface-2); position: sticky; top: 0; z-index: 2; }
    .g-first { padding: 10px 14px; font-size: 11px; font-weight: 700; letter-spacing: .05em; color: var(--sg-muted); }
    .g-day { padding: 8px 0; text-align: center; color: var(--sg-ink-2); border-left: 1px solid var(--sg-line-3); }
    .g-day.today { background: var(--sg-primary-tint); color: var(--sg-primary); }
    .wd { font-size: 11px; font-weight: 600; } .dn { font-size: 14px; font-weight: 700; }
    .g-row { border-bottom: 1px solid var(--sg-line-3); row-gap: 6px; padding: 8px 0; position: relative; }
    .g-name { grid-column: 1 / 2; grid-row: 1 / -1; padding: 0 14px; display: flex; flex-direction: column; justify-content: center; color: var(--sg-ink); text-decoration: none; line-height: 1.35; }
    .g-name b { font-size: 13px; } .g-name span { font-size: 12px; color: var(--sg-muted); }
    .today-col { grid-row: 1 / -1; background: rgba(11,122,112,0.07); border-left: 2px solid var(--sg-primary); margin: -8px 0; }
    .g-bar { margin: 0 3px; height: 34px; border-radius: 8px; display: flex; align-items: center; gap: 6px; padding: 0 10px; font-size: 12px; font-weight: 700;
             text-decoration: none; overflow: hidden; white-space: nowrap; box-sizing: border-box; position: relative; z-index: 1; }
    .g-bar:hover { filter: brightness(0.95); box-shadow: 0 2px 8px rgba(12,42,39,.2); }
    .g-sub { font-weight: 500; opacity: .85; overflow: hidden; text-overflow: ellipsis; }
    .att { display: grid; grid-template-columns: repeat(auto-fit, minmax(320px, 1fr)); gap: 16px; }
    .att .danger { background: #FEF2F2; border-color: #FECACA; } .att .danger .a-t { color: #991B1B; }
    .a-t { font-size: 14px; font-weight: 700; } .a-d { font-size: 13px; color: var(--sg-ink-2); margin-top: 6px; }
    .a-acts { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 12px; }
    .red { background: #991B1B; border-color: #991B1B; color: #fff; } .red:hover { background: #7F1D1D !important; color: #fff !important; }
  `],
})
export class TimelinePage {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  private live = inject(FleetLiveService);
  private toast = inject(ToastService);
  private router = inject(Router);
  private destroy = inject(DestroyRef);

  t = signal<Timeline | null>(null);
  from = signal<string | null>(null);
  days = signal(14);
  rowsBy = signal<'vehicles' | 'drivers'>('vehicles');
  extendFor = signal<AttentionItem | null>(null);
  extendTo = '';

  readonly spans = [{ d: 7, l: 'Week' }, { d: 14, l: '2 weeks' }, { d: 31, l: 'Month' }];
  readonly legend = [{ k: 'perm', l: 'Permanent' }, { k: 'temp', l: 'Temporary' }, { k: 'trip', l: 'Trip' }, { k: 'rent', l: 'Rental' }, { k: 'over', l: 'Overdue' }] as const;
  bar = (k: keyof typeof BAR) => BAR[k];

  private fromMs = computed(() => { const t = this.t(); return t ? (fromZonedDateTimeLocal(t.from) ?? new Date()).getTime() : Date.now(); });
  dayCols = computed(() => {
    const start = this.fromMs();
    const todayIso = fmtDate(new Date().toISOString(), 'd MMM yyyy');
    return Array.from({ length: this.days() }, (_, i) => {
      const d = zonedAddDays(start, i);
      const iso = d.toISOString();
      return { iso, wd: WD[(new Date(toZonedDateInput(d) + 'T12:00:00Z').getUTCDay() + 6) % 7], n: Number(fmtDate(iso, 'd MMM').slice(0, 2)), today: fmtDate(iso, 'd MMM yyyy') === todayIso };
    });
  });
  todayIdx = computed(() => this.dayCols().findIndex((d) => d.today));
  rangeText = computed(() => {
    const t = this.t(); if (!t) return '…';
    const a = (fromZonedDateTimeLocal(t.from) ?? new Date()).toISOString(), b = (fromZonedDateTimeLocal(t.to) ?? new Date()).toISOString();
    return `${fmtDate(a, 'd MMM').replace(/^0/, '')} – ${fmtDate(b, 'd MMM yyyy')}`;
  });

  constructor() {
    effect(() => {
      this.tenant.version();
      const q = { from: this.from(), days: this.days(), rows: this.rowsBy() };
      untracked(() => this.load(q.from, q.days, q.rows));
    });
    // refresh after a drawer saves / closes, and when another dispatcher changes something
    this.live.acquire();
    this.destroy.onDestroy(() => this.live.release());
    this.live.assignment$.pipe(takeUntilDestroyed(this.destroy)).subscribe(() => this.reload());
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd), takeUntilDestroyed(this.destroy))
      .subscribe(() => { if (this.router.url.split('?')[0] === '/fleet-v2/assignments') this.reload(); });
  }

  reload(): void { this.load(this.from(), this.days(), this.rowsBy()); }
  private load(from: string | null, days: number, rows: 'vehicles' | 'drivers'): void {
    this.api.timeline(from ?? undefined, days, rows).subscribe((t) => this.t.set(t));
  }

  shift(dir: number): void {
    const t = this.t(); if (!t) return;
    const step = this.days() === 31 ? 31 : 7;
    this.from.set(toZonedDateInput(zonedAddDays(fromZonedDateTimeLocal(t.from) ?? new Date(), dir * step)));
  }

  /** CSS grid-column for a bar, or null if it doesn't intersect the window. */
  place(b: TimelineBar): string | null {
    const start = this.fromMs(), n = this.days();
    const s = new Date(b.startUtc).getTime();
    const e = b.endUtc ? new Date(b.endUtc).getTime() : start + n * DAY;
    if (e <= start || s >= start + n * DAY) return null;
    const si = Math.max(0, Math.floor((s - start) / DAY));
    const ei = Math.min(n - 1, Math.max(si, Math.ceil((e - start) / DAY) - 1));
    return `${si + 2} / ${ei + 3}`;
  }

  link(b: TimelineBar, rowId: number): unknown[] {
    if (b.assignmentId) return ['/fleet-v2/assignments', b.assignmentId];
    if (b.kind === 'block') return this.rowsBy() === 'vehicles' ? ['/fleet-v2/vehicles', rowId] : ['/fleet-v2/drivers', rowId];
    return ['/fleet-v2/assignments/new'];
  }
  query(b: TimelineBar, rowId: number): Record<string, number> | null {
    if (b.assignmentId || b.kind === 'block') return null;
    return this.rowsBy() === 'vehicles' ? { vehicleId: rowId } : { driverId: rowId };
  }

  openExtend(a: AttentionItem): void { this.extendTo = toLocalInput(new Date(Date.now() + 2 * DAY).toISOString()); this.extendFor.set(a); }
  extend(a: AttentionItem): void {
    if (!a.assignmentId) return;
    this.api.extend(a.assignmentId, fromLocalInput(this.extendTo)).subscribe(() => { this.toast.show('Assignment extended'); this.extendFor.set(null); this.reload(); });
  }
  yard(a: AttentionItem): void {
    if (!a.vehicleId) return;
    this.api.yardMove(a.vehicleId).subscribe(() => { this.toast.show('Marked as yard move for 2 h'); this.reload(); });
  }
}
