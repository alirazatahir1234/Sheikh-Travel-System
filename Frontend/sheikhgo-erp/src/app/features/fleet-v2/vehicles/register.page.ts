import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { DecimalPipe } from '@angular/common';
import { Subject, debounceTime } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { STATUS, ago, downloadBlob, initials, km, sinceLabel } from '../core/format';
import { LiveStatus, VehicleGroup, VehicleRegister, VehicleRegisterRow } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { IconComponent } from '../shared/icon.component';
import { DialogComponent } from '../shared/ui';
import { BulkAssignDialogComponent } from '../assignments/bulk-assign-dialog.component';

type Col = 'status' | 'driver' | 'location' | 'telemetry' | 'device' | 'odometer' | 'compliance';
const COLS_KEY = 'sg.fleet.register.cols';

@Component({
  selector: 'sg-register-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, FormsModule, DecimalPipe, IconComponent, DialogComponent, BulkAssignDialogComponent],
  template: `
    <main class="page-body">
      @if (data(); as d) {
        <div class="kpis">
          <div class="kpi"><div class="k-label">Total fleet</div><div class="k-row"><span class="k-val">{{ d.kpis.totalFleet }}</span><span class="k-sub">excl. drafts &amp; retired</span></div></div>
          <div class="kpi"><div class="k-label">Live now</div><div class="k-row"><span class="k-val" style="color:#15803D">{{ d.kpis.liveNow }}</span><span class="k-sub">{{ d.kpis.moving }} moving · {{ d.kpis.idle }} idle · {{ d.kpis.parked }} parked</span></div></div>
          <button type="button" class="kpi as-btn" (click)="quick('Offline')"><div class="k-label">Offline trackers</div><div class="k-row"><span class="k-val" style="color:#475569">{{ d.kpis.offlineTrackers }}</span><span class="k-sub">no ping &gt; 30 min</span></div></button>
          <button type="button" class="kpi as-btn" (click)="quick('NoGps')"><div class="k-label">No tracker</div><div class="k-row"><span class="k-val" style="color:#B91C1C">{{ d.kpis.noTracker }}</span><span class="k-sub">untracked asset</span></div></button>
          <div class="kpi" [class.warn]="d.kpis.serviceDue > 0"><div class="k-label">Service due</div><div class="k-row"><span class="k-val">{{ d.kpis.serviceDue }}</span><span class="k-sub">{{ d.kpis.serviceDuePlates.join(', ') || 'none' }}</span></div></div>
          <a class="kpi as-btn" routerLink="/vehicles/compliance" [class.warn]="d.kpis.documentAlerts > 0"><div class="k-label">Document alerts</div><div class="k-row"><span class="k-val">{{ d.kpis.documentAlerts }}</span><span class="k-sub">insurance, fitness, route permit</span></div></a>
        </div>
      } @else {
        <div class="kpis">@for (i of [1,2,3,4,5,6]; track i) { <div class="skeleton" style="height:78px"></div> }</div>
      }

      <section class="card reg">
        <div class="views">
          @for (w of data()?.views ?? []; track w.key) {
            <span class="vw">
              <button type="button" [attr.aria-pressed]="view() === w.key" [class.on]="view() === w.key" (click)="setView(w.key)">
                {{ w.name }} @if (w.builtIn) { <span class="o">{{ w.count }}</span> }
              </button>
              @if (!w.builtIn) { <button type="button" class="del" [attr.aria-label]="'Delete view ' + w.name" (click)="deleteView(w.id!)">×</button> }
            </span>
          }
          <span class="spacer"></span>
          <button type="button" class="btn md dashed" (click)="saveOpen.set(true)">+ Save view</button>
        </div>

        <div class="filters">
          <label class="search grow">
            <sg-icon name="search" [size]="15" />
            <input aria-label="Search register" placeholder="Plate, VIN, IMEI, SIM, driver" [ngModel]="q()" (ngModelChange)="q$.next($event)" />
          </label>
          <select class="select" aria-label="Vehicle type" [ngModel]="type()" (ngModelChange)="type.set($event); page.set(1)">
            <option value="">All types</option>@for (t of data()?.vehicleTypes ?? []; track t) { <option [value]="t">{{ t }}</option> }
          </select>
          <select class="select" aria-label="Live status" [ngModel]="status()" (ngModelChange)="status.set($event); page.set(1)">
            <option value="">Any live status</option><option value="Moving">Moving</option><option value="Idle">Idle</option>
            <option value="Parked">Parked</option><option value="Offline">Offline</option><option value="NoGps">No tracker</option>
          </select>
          <select class="select" aria-label="Branch" [ngModel]="branchId()" (ngModelChange)="branchId.set($event); page.set(1)">
            <option [ngValue]="null">All branches</option>@for (b of data()?.branches ?? []; track b.id) { <option [ngValue]="b.id">{{ b.name }}</option> }
          </select>
          <span class="pop-wrap">
            <button type="button" class="btn md" [attr.aria-expanded]="moreOpen()" (click)="moreOpen.set(!moreOpen()); colsOpen.set(false)">More filters</button>
            @if (moreOpen()) {
              <div class="pop" role="dialog" aria-label="More filters">
                <label class="field">Sort by
                  <select [ngModel]="sort()" (ngModelChange)="sort.set($event)">
                    <option value="status">Live status</option><option value="plate">Plate</option><option value="odometer">Odometer (high → low)</option><option value="lastping">Last ping</option>
                  </select>
                </label>
                <button type="button" class="btn sm" (click)="reset()">Reset all filters</button>
              </div>
            }
          </span>
          <span class="spacer"></span>
          <span class="pop-wrap">
            <button type="button" class="btn md" [attr.aria-expanded]="colsOpen()" (click)="colsOpen.set(!colsOpen()); moreOpen.set(false)">Columns</button>
            @if (colsOpen()) {
              <div class="pop right" role="dialog" aria-label="Columns">
                @for (c of allCols; track c.key) {
                  <label class="check"><input type="checkbox" [checked]="cols().has(c.key)" (change)="toggleCol(c.key)" />{{ c.label }}</label>
                }
              </div>
            }
          </span>
        </div>

        @if (selected().size) {
          <div class="bulk" role="region" aria-label="Bulk actions">
            <b>{{ selected().size }} selected</b>
            <button type="button" (click)="bulkAssign.set(true)" [disabled]="tenant.isAllCompanies()">Assign driver</button>
            <button type="button" (click)="groupOpen.set(true)" [disabled]="tenant.isAllCompanies()">Move to group</button>
            <button type="button" (click)="serviceOpen.set(true)" [disabled]="tenant.isAllCompanies()">Schedule service</button>
            <button type="button" (click)="exportSel()">Export</button>
            <span class="spacer"></span>
            <button type="button" class="link" (click)="clearSel()">Clear</button>
          </div>
        }

        <div class="tbl-wrap">
          <table class="tbl" style="min-width:1180px">
            <thead><tr>
              <th style="width:36px"><input type="checkbox" aria-label="Select all" [checked]="allChecked()" [indeterminate]="someChecked()" (change)="toggleAll()" /></th>
              <th>Vehicle</th>
              @if (cols().has('status')) { <th>Live status</th> }
              @if (cols().has('driver')) { <th>Driver</th> }
              @if (cols().has('location')) { <th>Location</th> }
              @if (cols().has('telemetry')) { <th>Telemetry</th> }
              @if (cols().has('device')) { <th>Device</th> }
              @if (cols().has('odometer')) { <th>Odometer</th> }
              @if (cols().has('compliance')) { <th>Compliance</th> }
              <th style="text-align:right">Actions</th>
            </tr></thead>
            <tbody>
              @for (r of rows(); track r.live.id) {
                <tr [class.sel]="selected().has(r.live.id)">
                  <td><input type="checkbox" [checked]="selected().has(r.live.id)" (change)="toggle(r.live.id)" [attr.aria-label]="'Select ' + r.live.plate" /></td>
                  <td>
                    <div class="vcell">
                      <span class="veh-ico"><sg-icon name="truck" /></span>
                      <div style="line-height:1.35;min-width:0"><a class="strong num" [routerLink]="['/vehicles', r.live.id]">{{ r.live.plate }}</a>
                        <div class="sub vsub">{{ r.live.model }}{{ r.live.year ? ' ' + r.live.year : '' }}{{ r.live.vehicleCode !== r.live.plate ? ' · ' + r.live.vehicleCode : '' }}</div></div>
                    </div>
                  </td>
                  @if (cols().has('status')) {
                    <td><span class="pill" [style.background]="st(r.live.status).bg" [style.color]="st(r.live.status).fg"><span class="dot"></span>{{ r.live.status === 'NoGps' ? 'No tracker' : st(r.live.status).label }}</span>
                      <div class="sub" style="margin-top:4px">{{ statusSub(r) }}</div></td>
                  }
                  @if (cols().has('driver')) {
                    <td>
                      @if (r.live.driverId) {
                        <a class="drv" [routerLink]="['/drivers', r.live.driverId]"><span class="avatar sm soft">{{ ini(r.live.driverName) }}</span><b>{{ r.live.driverName }}</b></a>
                      } @else if (!r.live.isDraft) {
                        <a class="btn sm dashed-primary" [routerLink]="['/fleet/assignments/new']" [queryParams]="{ vehicleId: r.live.id }">+ Assign driver</a>
                      } @else { <span class="sub">—</span> }
                    </td>
                  }
                  @if (cols().has('location')) { <td><div style="font-weight:500">{{ r.live.address ?? 'Location unavailable' }}</div><div class="sub">{{ pingText(r) }}</div></td> }
                  @if (cols().has('telemetry')) {
                    <td><div class="tags"><span class="tag">ACC {{ r.live.ignition == null ? '—' : r.live.ignition ? 'on' : 'off' }}</span><span class="tag">{{ (r.live.speedKmh ?? 0) | number: '1.0-0' }} km/h</span><span class="tag">{{ r.live.batteryPct != null ? (r.live.batteryPct | number: '1.0-0') + '%' : '—' }}</span></div></td>
                  }
                  @if (cols().has('device')) {
                    <td><div style="font-weight:500">{{ r.live.deviceModel ?? 'No device' }}</div>
                      <div class="sub num">{{ r.live.imei ? '…' + r.live.imei.slice(-9) + (r.live.sim ? ' (SIM ' + r.live.sim + '…)' : '') : 'Link a tracker' }}</div></td>
                  }
                  @if (cols().has('odometer')) { <td class="num">{{ kmTxt(r.live.odometerKm) }}</td> }
                  @if (cols().has('compliance')) { <td><span class="pill sq" [class.ok]="r.complianceState === 'ok'" [class.warn]="r.complianceState === 'warn'">{{ r.complianceLabel }}</span></td> }
                  <td>
                    <div class="row-acts">
                      <a class="btn icon-sm" [routerLink]="['/vehicles', r.live.id]" [attr.aria-label]="'View ' + r.live.plate"><sg-icon name="eye" [size]="16" /></a>
                      <a class="btn icon-sm" routerLink="/vehicles" [queryParams]="{ vehicle: r.live.id }" [attr.aria-label]="'Track ' + r.live.plate + ' live'"
                         [class.dis]="r.live.status === 'NoGps'"><sg-icon name="target" [size]="16" /></a>
                      <span class="pop-wrap">
                        <button type="button" class="btn icon-sm" [attr.aria-label]="'More actions for ' + r.live.plate" [attr.aria-expanded]="menuFor() === r.live.id"
                                (click)="menuFor.set(menuFor() === r.live.id ? null : r.live.id)"><sg-icon name="more" [size]="16" /></button>
                        @if (menuFor() === r.live.id) {
                          <div class="pop right menu" role="menu">
                            <a role="menuitem" [routerLink]="['/fleet/assignments/new']" [queryParams]="{ vehicleId: r.live.id }">{{ r.live.driverId ? 'Reassign driver' : 'Assign driver' }}</a>
                            <button role="menuitem" type="button" (click)="selOnly(r.live.id); serviceOpen.set(true)">Schedule service</button>
                            <button role="menuitem" type="button" (click)="selOnly(r.live.id); groupOpen.set(true)">Move to group</button>
                            @if (r.live.status === 'Idle' && !r.live.driverId) { <button role="menuitem" type="button" (click)="yard(r)">Mark yard move</button> }
                            <a role="menuitem" [routerLink]="['/vehicles', r.live.id, 'documents']">Documents</a>
                          </div>
                        }
                      </span>
                    </div>
                  </td>
                </tr>
              } @empty {
                <tr><td [attr.colspan]="3 + cols().size" class="empty">{{ loading() ? 'Loading…' : 'No vehicles match these filters.' }}</td></tr>
              }
            </tbody>
          </table>
        </div>
        <div class="pager">
          <span>Showing {{ rows().length }} of {{ data()?.page?.total ?? 0 }} vehicles</span>
          <span class="pg">Rows
            <select class="select sm" aria-label="Rows per page" [ngModel]="pageSize()" (ngModelChange)="pageSize.set(+$event); page.set(1)"><option [ngValue]="25">25</option><option [ngValue]="50">50</option><option [ngValue]="100">100</option></select>
            Page {{ page() }} of {{ pages() }}
            <button type="button" class="btn icon-sm" aria-label="Previous page" [disabled]="page() <= 1" (click)="page.set(page() - 1)"><sg-icon name="chevronLeft" [size]="16" /></button>
            <button type="button" class="btn icon-sm" aria-label="Next page" [disabled]="page() >= pages()" (click)="page.set(page() + 1)"><sg-icon name="chevronRight" [size]="16" /></button>
          </span>
        </div>
      </section>
    </main>

    @if (saveOpen()) {
      <sg-dialog title="Save view" (closed)="saveOpen.set(false)">
        <label class="field">View name<input [(ngModel)]="viewName" maxlength="60" placeholder="e.g. Sialkot vans" (keydown.enter)="saveView()" /></label>
        <p class="muted" style="margin:0;font-size:12px">Saves the current search, type, status and branch filters for you in this company.</p>
        <ng-container foot><button type="button" class="btn" (click)="saveOpen.set(false)">Cancel</button><button type="button" class="btn primary" [disabled]="!viewName.trim()" (click)="saveView()">Save view</button></ng-container>
      </sg-dialog>
    }
    @if (groupOpen()) {
      <sg-dialog title="Move {{ selected().size }} vehicle(s) to group" (closed)="groupOpen.set(false)">
        <label class="field">Fleet group
          <select [(ngModel)]="groupId"><option [ngValue]="null">+ New group…</option>@for (g of groups(); track g.id) { <option [ngValue]="g.id">{{ g.name }} ({{ g.vehicles }})</option> }</select>
        </label>
        @if (groupId === null) { <label class="field">New group name<input [(ngModel)]="newGroup" maxlength="100" /></label> }
        <ng-container foot><button type="button" class="btn" (click)="groupOpen.set(false)">Cancel</button><button type="button" class="btn primary" [disabled]="groupId === null && !newGroup.trim()" (click)="moveGroup()">Move</button></ng-container>
      </sg-dialog>
    }
    @if (serviceOpen()) {
      <sg-dialog title="Schedule service · {{ selected().size }} vehicle(s)" (closed)="serviceOpen.set(false)">
        <label class="field">Service date<input type="date" [(ngModel)]="serviceDate" [min]="today" /></label>
        <label class="field">Note<textarea rows="2" [(ngModel)]="serviceNote" placeholder="e.g. 18,000 km service, oil + filters"></textarea></label>
        <ng-container foot><button type="button" class="btn" (click)="serviceOpen.set(false)">Cancel</button><button type="button" class="btn primary" [disabled]="!serviceDate" (click)="schedule()">Schedule</button></ng-container>
      </sg-dialog>
    }
    @if (bulkAssign()) { <sg-bulk-assign-dialog [vehicleIds]="selectedIds()" (closed)="bulkAssign.set(false)" (done)="afterBulk()" /> }
  `,
  styles: [`
    .reg { overflow: visible; }
    .as-btn { text-align: left; cursor: pointer; font: inherit; color: inherit; text-decoration: none; display: block; }
    .as-btn:hover { border-color: var(--sg-primary); }
    .views { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; padding: 12px 14px 0; }
    .vw { display: inline-flex; align-items: center; }
    .vw button:first-child { height: 34px; padding: 0 12px; border-radius: 8px; border: 0; background: transparent; color: var(--sg-muted); font-size: 13px; font-weight: 600; cursor: pointer; }
    .vw button.on { background: var(--sg-primary-tint); color: var(--sg-primary-dark); }
    .vw .o { opacity: .75; }
    .vw .del { border: 0; background: transparent; color: var(--sg-muted); cursor: pointer; font-size: 16px; margin-left: -6px; }
    .filters { display: flex; flex-wrap: wrap; gap: 8px; padding: 12px 14px; border-bottom: 1px solid var(--sg-line); align-items: center; }
    .grow { flex: 1 1 240px; max-width: 320px; height: 36px; border-radius: 8px; }
    .pop-wrap { position: relative; display: inline-flex; }
    .pop { position: absolute; top: calc(100% + 6px); left: 0; z-index: 80; min-width: 220px; background: #fff; border: 1px solid var(--sg-line); border-radius: 12px;
           box-shadow: var(--shadow-pop); padding: 12px; display: flex; flex-direction: column; gap: 10px; }
    .pop.right { left: auto; right: 0; }
    .menu { padding: 6px; gap: 2px; min-width: 190px; }
    .menu a, .menu button { text-align: left; padding: 8px 10px; border-radius: 8px; border: 0; background: transparent; color: var(--sg-ink); text-decoration: none; font-size: 13px; cursor: pointer; }
    .menu a:hover, .menu button:hover { background: var(--sg-selected); }
    .bulk { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; padding: 10px 14px; background: var(--sg-primary-dark); color: #fff; font-size: 13px; }
    .bulk button { height: 30px; padding: 0 10px; border-radius: 7px; border: 1px solid #4B7C76; background: transparent; color: #fff; font-size: 12px; font-weight: 600; cursor: pointer; }
    .bulk button:hover:not(:disabled) { background: rgba(255,255,255,.08); }
    .bulk button:disabled { opacity: .5; }
    .bulk .link { border: 0; text-decoration: underline; }
    .vcell { display: flex; align-items: center; gap: 10px; }
    .vsub { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 210px; }
    .drv { display: flex; align-items: center; gap: 8px; color: var(--sg-ink); text-decoration: none; }
    .tags { display: flex; gap: 6px; flex-wrap: wrap; font-size: 12px; }
    .row-acts { display: flex; gap: 4px; justify-content: flex-end; }
    .dis { opacity: .4; pointer-events: none; }
    .pager { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 10px; padding: 12px 14px; font-size: 13px; color: var(--sg-muted); }
    .pg { display: flex; align-items: center; gap: 8px; }
    /* Phone: stack the filter rail so the plate search gets the full width and the pop-up filter
       buttons line up on a second row. Popovers slide to the left edge with an 8px gutter so they
       don't clip against the page border. */
    @media (max-width: 640px) {
      .filters { flex-direction: column; align-items: stretch; padding: 10px 12px; gap: 8px; }
      .grow { max-width: none; height: 42px; }
      .filters .select { height: 42px; }
      .filters .pop-wrap { width: 100%; }
      .filters .pop-wrap > .btn { width: 100%; }
      .filters .spacer { display: none; }
      .pop { left: 8px; right: 8px; min-width: 0; width: calc(100vw - 16px); max-width: 320px; }
      .pop.right { left: 8px; right: auto; }
      .pager { padding: 10px 12px; font-size: 12.5px; }
      .pg { flex-wrap: wrap; gap: 6px; }
      .views { padding: 10px 12px 0; }
      .bulk { padding: 10px 12px; gap: 8px; font-size: 12.5px; }
      .bulk button { min-height: 36px; padding: 0 12px; }
    }
  `],
})
export class RegisterPage {
  private api = inject(FleetApi);
  tenant = inject(TenantService);
  private toast = inject(ToastService);
  private destroy = inject(DestroyRef);

  readonly allCols: { key: Col; label: string }[] = [
    { key: 'status', label: 'Live status' }, { key: 'driver', label: 'Driver' }, { key: 'location', label: 'Location' },
    { key: 'telemetry', label: 'Telemetry' }, { key: 'device', label: 'Device' }, { key: 'odometer', label: 'Odometer' }, { key: 'compliance', label: 'Compliance' },
  ];
  readonly today = new Date().toISOString().slice(0, 10);

  data = signal<VehicleRegister | null>(null);
  loading = signal(true);
  q = signal(''); q$ = new Subject<string>();
  type = signal(''); status = signal<LiveStatus | ''>(''); branchId = signal<number | null>(null);
  view = signal('all'); sort = signal('status'); page = signal(1); pageSize = signal(25);
  selected = signal<Set<number>>(new Set());
  cols = signal<Set<Col>>(this.loadCols());
  moreOpen = signal(false); colsOpen = signal(false); saveOpen = signal(false); groupOpen = signal(false); serviceOpen = signal(false);
  bulkAssign = signal(false); menuFor = signal<number | null>(null);
  groups = signal<VehicleGroup[]>([]);
  viewName = ''; groupId: number | null = null; newGroup = ''; serviceDate = ''; serviceNote = '';

  rows = computed(() => this.data()?.page.items ?? []);
  selectedIds = computed(() => [...this.selected()]);
  pages = computed(() => Math.max(1, Math.ceil((this.data()?.page.total ?? 0) / this.pageSize())));
  allChecked = computed(() => this.rows().length > 0 && this.rows().every((r) => this.selected().has(r.live.id)));
  someChecked = computed(() => !this.allChecked() && this.rows().some((r) => this.selected().has(r.live.id)));

  st = (s: LiveStatus) => STATUS[s];
  ini = initials; kmTxt = km;
  pingText = (r: VehicleRegisterRow) => r.live.status === 'NoGps' ? 'No tracker linked' : `Updated ${ago(r.live.lastFixUtc)}`;

  constructor() {
    this.q$.pipe(debounceTime(250), takeUntilDestroyed(this.destroy)).subscribe((v) => { this.q.set(v); this.page.set(1); });
    effect(() => {
      this.tenant.version();
      const query = { q: this.q(), type: this.type(), status: this.status(), branchId: this.branchId(), view: this.view(), page: this.page(), pageSize: this.pageSize(), sort: this.sort() };
      untracked(() => this.load(query));
    });
    effect(() => { if (this.groupOpen()) untracked(() => this.api.groups().subscribe((g) => { this.groups.set(g); this.groupId = g[0]?.id ?? null; })); });
  }

  private load(query: Parameters<FleetApi['register']>[0]): void {
    this.loading.set(true);
    this.api.register(query).subscribe({
      next: (d) => { this.data.set(d); this.loading.set(false); },
      error: () => this.loading.set(false),
    });
  }
  private reload(): void { this.tenant.version.update((v) => v + 1); }

  statusSub(r: VehicleRegisterRow): string {
    const v = r.live;
    if (v.isDraft) return 'Profile incomplete';
    if (v.status === 'Offline') return `Last seen ${ago(v.lastFixUtc)}`;
    if (v.status === 'Moving') return `${sinceLabel(v).replace('Moving ', '')} on trip`;
    if (v.status === 'Idle') return `Engine on ${sinceLabel(v).replace('Idle ', '')}`;
    if (v.status === 'Parked') return `ACC off ${sinceLabel(v).replace('Parked ', '')}`;
    return 'No tracker linked';
  }

  quick(s: LiveStatus): void { this.status.set(this.status() === s ? '' : s); this.page.set(1); }
  setView(k: string): void {
    const saved = this.data()?.views.find((v) => v.key === k && !v.builtIn);
    if (saved?.filterJson) {
      try {
        const f = JSON.parse(saved.filterJson) as { q?: string; type?: string; status?: LiveStatus | ''; branchId?: number | null };
        this.q.set(f.q ?? ''); this.type.set(f.type ?? ''); this.status.set(f.status ?? ''); this.branchId.set(f.branchId ?? null);
        this.view.set('all'); this.page.set(1);
        return;
      } catch { /* fall through */ }
    }
    this.view.set(k); this.page.set(1);
  }
  reset(): void { this.q.set(''); this.type.set(''); this.status.set(''); this.branchId.set(null); this.sort.set('status'); this.view.set('all'); this.moreOpen.set(false); }

  clearSel(): void { this.selected.set(new Set()); }
  selOnly(id: number): void { this.selected.set(new Set([id])); this.menuFor.set(null); }
  toggle(id: number): void { const s = new Set(this.selected()); s.has(id) ? s.delete(id) : s.add(id); this.selected.set(s); }
  toggleAll(): void { this.selected.set(this.allChecked() ? new Set() : new Set(this.rows().map((r) => r.live.id))); }

  private loadCols(): Set<Col> {
    try { const raw = localStorage.getItem(COLS_KEY); if (raw) return new Set(JSON.parse(raw) as Col[]); } catch { /* ignore */ }
    return new Set<Col>(['status', 'driver', 'location', 'telemetry', 'device', 'odometer', 'compliance']);
  }
  toggleCol(c: Col): void {
    const s = new Set(this.cols()); s.has(c) ? s.delete(c) : s.add(c); this.cols.set(s);
    try { localStorage.setItem(COLS_KEY, JSON.stringify([...s])); } catch { /* ignore */ }
  }

  saveView(): void {
    const name = this.viewName.trim(); if (!name) return;
    const filter = JSON.stringify({ q: this.q(), type: this.type(), status: this.status(), branchId: this.branchId() });
    this.api.saveView('vehicles.register', name, filter, JSON.stringify([...this.cols()])).subscribe(() => {
      this.toast.show(`View “${name}” saved`); this.saveOpen.set(false); this.viewName = ''; this.reload();
    });
  }
  deleteView(id: number): void { this.api.deleteView(id).subscribe(() => { this.toast.show('View deleted'); this.reload(); }); }

  exportSel(): void {
    this.api.exportVehicles([...this.selected()]).subscribe((b) => downloadBlob(b, `vehicles-selected-${this.today}.csv`));
  }
  moveGroup(): void {
    const ids = [...this.selected()];
    this.api.moveToGroup(ids, this.groupId, this.groupId === null ? this.newGroup.trim() : undefined).subscribe(() => {
      this.toast.show(`${ids.length} vehicle(s) moved`); this.groupOpen.set(false); this.newGroup = ''; this.selected.set(new Set()); this.reload();
    });
  }
  schedule(): void {
    const ids = [...this.selected()];
    this.api.scheduleService(ids, this.serviceDate, this.serviceNote || undefined).subscribe(() => {
      this.toast.show(`Service scheduled for ${ids.length} vehicle(s) on ${this.serviceDate}`); this.serviceOpen.set(false); this.serviceNote = ''; this.selected.set(new Set()); this.reload();
    });
  }
  yard(r: VehicleRegisterRow): void {
    this.menuFor.set(null);
    this.api.yardMove(r.live.id).subscribe(() => { this.toast.show(`${r.live.plate} marked as yard move for 2 h`); this.reload(); });
  }
  afterBulk(): void { this.selected.set(new Set()); this.reload(); }
}
