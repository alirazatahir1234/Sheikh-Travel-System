import { AfterViewInit, ChangeDetectionStrategy, Component, DestroyRef, ElementRef, OnDestroy, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import * as L from 'leaflet';
import { interval } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { FleetLiveService } from '../core/fleet-live.service';
import { STATUS, STATUS_ORDER, ago, coords, ignitionText, km, speedText } from '../core/format';
import { Geofence, LiveCounts, LiveStatus, VehicleLive } from '../core/models';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { FLEET_MAP_TILES, PAKISTAN_CENTER, vehicleIcon } from '../shared/fleet-map';
import { IconComponent } from '../shared/icon.component';
import { SinceChipComponent, TruckTileComponent } from '../shared/ui';
import { PlaybackDialogComponent } from './playback-dialog.component';

type Filter = 'all' | LiveStatus;
type GroupBy = 'status' | 'branch' | 'group';

@Component({
  selector: 'sg-live-map-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, IconComponent, SinceChipComponent, TruckTileComponent, PlaybackDialogComponent],
  template: `
    <div class="wrap">
      <section class="list" aria-label="Vehicle list">
        <div class="tools">
          <label class="search">
            <sg-icon name="search" [size]="16" />
            <input aria-label="Filter vehicles" placeholder="Plate, driver, IMEI…" (input)="q.set($any($event.target).value)" />
          </label>
          <div class="chips">
            @for (c of chips(); track c.key) {
              <button type="button" class="chip" [attr.aria-pressed]="filter() === c.key" (click)="filter.set(c.key)">
                <span class="dot" [style.background]="c.dot"></span>{{ c.label }}<span class="n">{{ c.count }}</span>
              </button>
            }
          </div>
          <div class="meta">
            <span>Showing {{ list().length }} of {{ vehicles().length }} vehicles</span>
            <label class="gb">Group by
              <select class="select sm" (change)="groupBy.set($any($event.target).value)">
                <option value="status">Status</option><option value="branch">Branch</option><option value="group">Fleet group</option>
              </select>
            </label>
          </div>
        </div>
        <div class="cards" role="list">
          @if (loading()) {
            @for (i of [1,2,3,4,5]; track i) { <div class="skeleton" style="height:78px"></div> }
          }
          @for (g of groups(); track g.name) {
            @if (groupBy() !== 'status' || filter() === 'all') { <div class="g-name">{{ g.name }} · {{ g.items.length }}</div> }
            @for (v of g.items; track v.id) {
              <button type="button" role="listitem" class="vcard" [class.on]="v.id === selId()" (click)="select(v.id, true)">
                <span class="r1">
                  <sg-truck-tile [status]="v.status" />
                  <span class="mid">
                    <span class="plate num">{{ v.plate }}</span>
                    <span class="model">{{ v.model }}{{ v.year ? ' · ' + v.year : '' }}{{ v.vehicleCode && v.vehicleCode !== v.plate ? ' · ' + v.vehicleCode : '' }}</span>
                  </span>
                  <span class="spd">
                    <span class="num" [style.color]="meta(v.status).fg">{{ speed(v) }}</span>
                    <span class="ping">{{ pingAgo(v) }}</span>
                  </span>
                </span>
                <span class="r2">
                  <sg-since [v]="v" [tick]="tick()" />
                  <span class="ellipsis">{{ v.driverName ?? 'No driver' }} · {{ v.address ?? 'Location unavailable' }}</span>
                </span>
              </button>
            }
          }
          @if (!loading() && !list().length) { <div class="empty">No vehicles match.</div> }
        </div>
      </section>

      <section class="mapbox" aria-label="Live map">
        <div #mapEl class="map"></div>

        <div class="ctl tl">
          <span class="seg">
            <button type="button" [class.on]="layer() === 'street'" (click)="layer.set('street')">Map</button>
            <button type="button" [class.on]="layer() === 'satellite'" (click)="layer.set('satellite')">Satellite</button>
          </span>
          <span class="seg">
            <button type="button" [attr.aria-pressed]="showFences()" [class.on2]="showFences()" (click)="showFences.set(!showFences())">Geofences</button>
            <button type="button" [attr.aria-pressed]="showTraffic()" [class.on2]="showTraffic()" [disabled]="!tiles.traffic"
                    [title]="tiles.traffic ? '' : 'Add a traffic tile URL in FLEET_MAP_TILES to enable'" (click)="showTraffic.set(!showTraffic())">Traffic</button>
            <button type="button" [attr.aria-pressed]="showLabels()" [class.on2]="showLabels()" (click)="showLabels.set(!showLabels())">Labels</button>
          </span>
        </div>

        <div class="ctl zoom">
          <button type="button" aria-label="Zoom in" (click)="map?.zoomIn()">+</button>
          <button type="button" aria-label="Zoom out" (click)="map?.zoomOut()">−</button>
          <button type="button" aria-label="Fit all vehicles" (click)="fitAll()"><sg-icon name="fit" /></button>
        </div>

        @if (sel(); as s) {
          <article class="sel" aria-label="Selected vehicle">
            <div class="s-head">
              <div class="spacer" style="min-width:0">
                <div class="s-plate num">{{ s.plate }}</div>
                <div class="muted s-model">{{ s.model }}{{ s.year ? ' · ' + s.year : '' }}{{ s.vehicleCode !== s.plate ? ' · ' + s.vehicleCode : '' }}</div>
              </div>
              <span class="pill" [style.background]="meta(s.status).bg" [style.color]="meta(s.status).fg">{{ meta(s.status).label }}</span>
              <button type="button" class="x" aria-label="Close vehicle card" (click)="selId.set(null)">×</button>
            </div>
            <div class="trio">
              <div><div class="k">Speed</div><div class="v num">{{ speed(s) }}</div></div>
              <div><div class="k">Ignition</div><div class="v">{{ ign(s.ignition) }}</div></div>
              <div><div class="k">Battery</div><div class="v num">{{ pct(s.batteryPct) }}</div></div>
            </div>
            <dl class="dl">
              <dt>Driver</dt><dd class="b">{{ s.driverName ?? 'No driver' }}</dd>
              <dt>Location</dt><dd>{{ s.address ?? 'Location unavailable' }}</dd>
              <dt>Coordinates</dt><dd class="num">{{ coord(s) }}</dd>
              <dt>Odometer</dt><dd class="num">{{ odo(s.odometerKm) }}</dd>
              <dt>Last ping</dt><dd>{{ pingAgo(s) }} · {{ s.deviceModel ?? (s.imei ? 'IMEI …' + s.imei.slice(-4) : 'No device') }}</dd>
            </dl>
            @for (f of s.flags.slice(0, 2); track f.code) {
              <div class="flag" [class.danger]="f.severity === 'danger'">{{ f.text }}</div>
            }
            <div class="acts">
              <button type="button" [class.on]="follow()" [attr.aria-pressed]="follow()" [disabled]="s.status === 'NoGps'" (click)="toggleFollow()">
                <sg-icon name="target" [size]="16" />Follow</button>
              <button type="button" [disabled]="s.status === 'NoGps'" (click)="playbackFor.set(s)"><sg-icon name="play" [size]="16" />Playback</button>
              <button type="button" [disabled]="s.status === 'NoGps' || sharing()" (click)="share(s)"><sg-icon name="share" [size]="16" />Share link</button>
              <a [routerLink]="['/fleet/assignments/new']" [queryParams]="{ vehicleId: s.id }" [attr.aria-disabled]="s.isDraft"
                 [class.dis]="s.isDraft"><sg-icon name="swap" [size]="16" />{{ s.driverId ? 'Reassign' : 'Assign' }}</a>
            </div>
            <a class="open" [routerLink]="['/vehicles', s.id]">Open vehicle profile →</a>
          </article>
        }
      </section>
    </div>
    @if (playbackFor(); as p) { <sg-playback-dialog [vehicle]="p" (closed)="playbackFor.set(null)" /> }
  `,
  styles: [`
    :host { display: block; }
    .wrap { display: flex; flex-wrap: wrap; min-height: calc(100vh - var(--fx-top, 64px) - 106px); }
    .list { flex: 1 1 340px; max-width: 400px; background: #fff; border-right: 1px solid var(--sg-line); display: flex; flex-direction: column; height: calc(100vh - var(--fx-top, 64px) - 106px); min-height: 560px; }
    .tools { padding: 14px 16px 10px; display: flex; flex-direction: column; gap: 10px; border-bottom: 1px solid var(--sg-line); }
    .chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .meta { display: flex; justify-content: space-between; align-items: center; font-size: 12px; color: var(--sg-muted); }
    .gb { display: flex; align-items: center; gap: 6px; }
    .cards { flex: 1; overflow-y: auto; padding: 10px 12px; display: flex; flex-direction: column; gap: 8px; }
    .g-name { font-size: 11px; font-weight: 700; letter-spacing: .06em; color: var(--sg-muted); text-transform: uppercase; padding: 6px 2px 0; }
    .vcard { text-align: left; width: 100%; padding: 12px; border-radius: 12px; border: 1px solid var(--sg-line); background: #fff; display: flex; flex-direction: column; gap: 7px; cursor: pointer; color: var(--sg-ink); }
    .vcard:hover { border-color: var(--sg-line-2); background: #FBFDFC; }
    .vcard.on { border-color: var(--sg-primary); background: var(--sg-selected); }
    .r1 { display: flex; align-items: center; gap: 10px; width: 100%; }
    .mid { flex: 1; min-width: 0; display: flex; flex-direction: column; line-height: 1.3; }
    .plate { font-size: 14px; font-weight: 700; }
    .model { font-size: 12px; color: var(--sg-muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .spd { display: flex; flex-direction: column; align-items: flex-end; line-height: 1.3; }
    .spd .num { font-size: 14px; font-weight: 700; }
    .ping { font-size: 11px; color: var(--sg-muted); }
    .r2 { display: flex; align-items: center; gap: 6px; font-size: 12px; color: var(--sg-ink-2); min-width: 0; }
    .mapbox { flex: 999 1 560px; position: relative; min-height: 520px; height: calc(100vh - var(--fx-top, 64px) - 106px); overflow: hidden; background: #EAF0EC; }
    .map { position: absolute; inset: 0; z-index: 0; }
    .ctl { position: absolute; z-index: 500; }
    .tl { left: 16px; top: 16px; display: flex; flex-wrap: wrap; gap: 8px; }
    .seg { display: flex; gap: 4px; background: #fff; border-radius: 10px; padding: 3px; box-shadow: var(--shadow-card); }
    .seg button { height: 32px; padding: 0 12px; border: 0; border-radius: 8px; background: transparent; color: var(--sg-ink); font-size: 12px; font-weight: 600; cursor: pointer; }
    .seg button.on { background: var(--sg-primary-dark); color: #fff; }
    .seg button.on2 { background: var(--sg-primary-tint); color: var(--sg-primary-dark); }
    .seg button:disabled { opacity: .5; cursor: not-allowed; }
    .zoom { right: 16px; bottom: 16px; display: flex; flex-direction: column; background: #fff; border-radius: 10px; box-shadow: var(--shadow-card); overflow: hidden; }
    .zoom button { width: 40px; height: 40px; border: 0; border-bottom: 1px solid var(--sg-line); background: #fff; font-size: 18px; color: var(--sg-ink); display: flex; align-items: center; justify-content: center; cursor: pointer; }
    .zoom button:last-child { border-bottom: 0; }
    .sel { position: absolute; z-index: 600; right: 16px; top: 16px; width: 330px; max-width: calc(100% - 32px); background: #fff; border-radius: 14px; box-shadow: var(--shadow-pop); overflow: hidden; }
    .s-head { padding: 14px 16px; display: flex; align-items: flex-start; gap: 10px; border-bottom: 1px solid var(--sg-line); }
    .s-plate { font-size: 17px; font-weight: 800; } .s-model { font-size: 12px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .x { border: 0; background: transparent; font-size: 20px; line-height: 1; color: var(--sg-muted); cursor: pointer; padding: 0 0 0 2px; }
    .trio { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 1px; background: var(--sg-line); }
    .trio > div { background: #fff; padding: 10px 12px; } .k { font-size: 11px; color: var(--sg-muted); } .v { font-size: 15px; font-weight: 700; }
    .dl { margin: 0; padding: 12px 16px; display: grid; grid-template-columns: 92px 1fr; row-gap: 7px; font-size: 13px; }
    .dl dt { color: var(--sg-muted); } .dl dd { margin: 0; } .dl .b { font-weight: 600; }
    .flag { margin: 0 16px 12px; padding: 8px 10px; border-radius: 8px; background: var(--warn-bg); color: var(--warn-fg); font-size: 12px; font-weight: 600; }
    .flag.danger { background: var(--bad-bg); color: var(--bad-fg); }
    .acts { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 6px; padding: 0 12px 12px; }
    .acts > * { height: 52px; border-radius: 9px; border: 1px solid var(--sg-line-2); background: #fff; font-size: 11px; font-weight: 600; color: var(--sg-ink);
                display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 4px; cursor: pointer; text-decoration: none; }
    .acts > *:hover { border-color: var(--sg-primary); }
    .acts > .on { background: var(--sg-primary-tint); border-color: var(--sg-primary); color: var(--sg-primary-dark); }
    .acts > *:disabled, .acts > .dis { opacity: .45; pointer-events: none; }
    .open { display: flex; align-items: center; justify-content: center; height: 44px; background: var(--sg-primary); color: #fff; text-decoration: none; font-size: 13px; font-weight: 700; }
    .open:hover { background: var(--sg-primary-dark); color: #fff; }
    @media (max-width: 900px) { .list { max-width: none; height: auto; max-height: 50vh; } .mapbox { height: 70vh; } }
  `],
})
export class LiveMapPage implements AfterViewInit, OnDestroy {
  private api = inject(FleetApi);
  private live = inject(FleetLiveService);
  private tenant = inject(TenantService);
  private toast = inject(ToastService);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private destroy = inject(DestroyRef);
  readonly tiles = inject(FLEET_MAP_TILES);
  private mapEl = viewChild.required<ElementRef<HTMLDivElement>>('mapEl');

  map?: L.Map;
  private markers = new Map<number, L.Marker>();
  private fenceLayer = L.layerGroup();
  private street?: L.TileLayer; private satellite?: L.TileLayer; private traffic?: L.TileLayer;

  vehicles = signal<VehicleLive[]>([]);
  geofences = signal<Geofence[]>([]);
  loading = signal(true);
  filter = signal<Filter>('all');
  groupBy = signal<GroupBy>('status');
  q = signal('');
  selId = signal<number | null>(null);
  follow = signal(false);
  layer = signal<'street' | 'satellite'>('street');
  showFences = signal(true);
  showTraffic = signal(false);
  showLabels = signal(true);
  sharing = signal(false);
  playbackFor = signal<VehicleLive | null>(null);
  tick = signal(0);

  meta = (s: LiveStatus) => STATUS[s];
  speed = speedText; ign = ignitionText; odo = km;
  pct = (n?: number | null) => (n == null ? '—' : `${Math.round(n)}%`);
  coord = (v: VehicleLive) => coords(v.lat, v.lng);
  pingAgo = (v: VehicleLive) => { this.tick(); return v.status === 'NoGps' ? '—' : ago(v.lastFixUtc); };

  counts = computed<LiveCounts>(() => {
    const c: LiveCounts = { total: 0, moving: 0, idle: 0, parked: 0, offline: 0, noGps: 0 };
    for (const v of this.vehicles()) {
      c.total++;
      c[(v.status === 'NoGps' ? 'noGps' : v.status.toLowerCase()) as 'moving'] ++;
    }
    return c;
  });
  chips = computed(() => {
    const c = this.counts();
    const key = { Moving: 'moving', Idle: 'idle', Parked: 'parked', Offline: 'offline', NoGps: 'noGps' } as const;
    return [
      { key: 'all' as Filter, label: 'All', count: c.total, dot: this.filter() === 'all' ? '#FFFFFF' : '#0E3D3A' },
      ...STATUS_ORDER.map((s) => ({ key: s as Filter, label: STATUS[s].label, count: c[key[s]], dot: STATUS[s].fg })),
    ];
  });
  list = computed(() => {
    const t = this.q().trim().toLowerCase();
    return this.vehicles().filter((v) =>
      (this.filter() === 'all' || v.status === this.filter()) &&
      (!t || [v.plate, v.vehicleCode, v.driverName, v.imei, v.sim, v.model, v.address].some((x) => x?.toLowerCase().includes(t))));
  });
  groups = computed(() => {
    const by = this.groupBy();
    const items = [...this.list()].sort((a, b) => STATUS_ORDER.indexOf(a.status) - STATUS_ORDER.indexOf(b.status) || a.plate.localeCompare(b.plate));
    if (by === 'status') {
      if (this.filter() !== 'all') return [{ name: STATUS[this.filter() as LiveStatus].label, items }];
      return STATUS_ORDER.map((s) => ({ name: STATUS[s].label, items: items.filter((v) => v.status === s) })).filter((g) => g.items.length);
    }
    const key = (v: VehicleLive) => (by === 'branch' ? v.branchName : v.fleetGroupName) ?? 'Unassigned';
    const names = [...new Set(items.map(key))].sort();
    return names.map((n) => ({ name: n, items: items.filter((v) => key(v) === n) }));
  });
  sel = computed(() => this.vehicles().find((v) => v.id === this.selId()) ?? null);

  constructor() {
    effect(() => { this.tenant.version(); untracked(() => this.load()); });
    this.live.vehicle$.pipe(takeUntilDestroyed(this.destroy)).subscribe((u) => this.patch(u));
    interval(15000).pipe(takeUntilDestroyed(this.destroy)).subscribe(() => this.tick.update((t) => t + 1));
    // keep the map in sync with list filters / selection / label toggle
    effect(() => { const l = this.list(); const s = this.selId(); const lab = this.showLabels(); untracked(() => this.drawMarkers(l, s, lab)); });
    effect(() => { const lay = this.layer(); untracked(() => this.setLayer(lay)); });
    effect(() => { const on = this.showFences(); const f = this.geofences(); untracked(() => this.drawFences(on, f)); });
    effect(() => { const on = this.showTraffic(); untracked(() => this.setTraffic(on)); });
  }

  ngAfterViewInit(): void {
    this.map = L.map(this.mapEl().nativeElement, { zoomControl: false, attributionControl: true }).setView(PAKISTAN_CENTER, 9);
    this.street = L.tileLayer(this.tiles.street, { maxZoom: 19, attribution: this.tiles.attribution });
    this.satellite = L.tileLayer(this.tiles.satellite, { maxZoom: 19, attribution: this.tiles.satelliteAttribution });
    if (this.tiles.traffic) this.traffic = L.tileLayer(this.tiles.traffic, { maxZoom: 19, opacity: 0.8 });
    this.setLayer(this.layer());
    this.fenceLayer.addTo(this.map);
    this.map.on('dragstart', () => this.follow.set(false));
    this.drawMarkers(this.list(), this.selId(), this.showLabels());
    this.drawFences(this.showFences(), this.geofences());
    this.live.acquire();
    // the list column can change width after first paint
    setTimeout(() => this.map?.invalidateSize(), 50);
  }

  ngOnDestroy(): void { this.live.release(); this.map?.remove(); }

  private load(): void {
    this.loading.set(true);
    this.api.liveMap().subscribe({
      next: (d) => {
        this.vehicles.set(d.vehicles);
        this.geofences.set(d.geofences);
        this.loading.set(false);
        const fromUrl = Number(this.route.snapshot.queryParamMap.get('vehicle'));
        const first = d.vehicles.find((v) => v.id === fromUrl) ?? d.vehicles.find((v) => v.flags.length && v.status !== 'NoGps') ?? d.vehicles[0];
        if (first) this.select(first.id, false);
        setTimeout(() => (fromUrl ? this.centerOn(first) : this.fitAll()));
      },
      error: () => this.loading.set(false),
    });
  }

  private patch(u: VehicleLive): void {
    this.vehicles.update((list) => {
      const i = list.findIndex((v) => v.id === u.id);
      if (i < 0) return list;
      const next = [...list]; next[i] = u; return next;
    });
    if (this.follow() && u.id === this.selId()) this.centerOn(u);
  }

  select(id: number, pan: boolean): void {
    this.selId.set(id);
    if (pan) {
      void this.router.navigate([], { queryParams: { vehicle: id }, queryParamsHandling: 'merge', replaceUrl: true });
      const v = this.vehicles().find((x) => x.id === id);
      if (v) this.centerOn(v);
    }
  }

  private centerOn(v?: VehicleLive): void {
    if (!v || v.lat == null || v.lng == null || !this.map) return;
    this.map.panTo([v.lat, v.lng], { animate: true });
  }

  toggleFollow(): void {
    this.follow.set(!this.follow());
    if (this.follow()) { const s = this.sel(); if (s && this.map && s.lat != null) this.map.setView([s.lat, s.lng!], Math.max(this.map.getZoom(), 14)); }
  }

  fitAll(): void {
    const pts = this.list().filter((v) => v.lat != null && v.lng != null).map((v) => [v.lat!, v.lng!] as L.LatLngTuple);
    if (!this.map || !pts.length) return;
    // leave room for the selected-vehicle card on the right
    const right = this.sel() && this.mapEl().nativeElement.clientWidth > 760 ? 380 : 60;
    pts.length === 1 ? this.map.setView(pts[0], 14) : this.map.fitBounds(L.latLngBounds(pts), { paddingTopLeft: [60, 70], paddingBottomRight: [right, 60], maxZoom: 14 });
  }

  share(v: VehicleLive): void {
    this.sharing.set(true);
    this.api.share(v.id).subscribe({
      next: async (s) => {
        this.sharing.set(false);
        try { await navigator.clipboard.writeText(s.url); this.toast.show(`Live link for ${v.plate} copied · expires in 4 h`); }
        catch { this.toast.show(`Live link: ${s.url}`, 'info', 12000); }
      },
      error: () => this.sharing.set(false),
    });
  }

  private drawMarkers(list: VehicleLive[], selId: number | null, labels: boolean): void {
    if (!this.map) return;
    const keep = new Set<number>();
    for (const v of list) {
      if (v.lat == null || v.lng == null) continue;
      keep.add(v.id);
      const icon = vehicleIcon(v, v.id === selId, labels);
      let m = this.markers.get(v.id);
      if (!m) {
        m = L.marker([v.lat, v.lng], { icon, keyboard: true, title: `${v.plate}, ${STATUS[v.status].label}`, riseOnHover: true })
          .on('click', () => this.select(v.id, false)).addTo(this.map);
        this.markers.set(v.id, m);
      } else {
        m.setLatLng([v.lat, v.lng]); m.setIcon(icon);
      }
      m.setZIndexOffset(v.id === selId ? 1000 : 0);
    }
    for (const [id, m] of this.markers) if (!keep.has(id)) { m.remove(); this.markers.delete(id); }
  }

  private drawFences(on: boolean, fences: Geofence[]): void {
    this.fenceLayer.clearLayers();
    if (!on) return;
    const style = { color: '#0B7A70', weight: 2, dashArray: '8 6', fillColor: '#0FAF9F', fillOpacity: 0.08 };
    for (const f of fences) {
      const layer = f.kind === 'circle' && f.lat != null && f.lng != null ? L.circle([f.lat, f.lng], { radius: f.radiusM ?? 200, ...style })
        : f.kind === 'polygon' && f.polygon?.length ? L.polygon(f.polygon as L.LatLngTuple[], style) : null;
      layer?.bindTooltip(f.name, { permanent: true, direction: 'top', className: 'fence-label' }).addTo(this.fenceLayer);
    }
  }

  private setLayer(l: 'street' | 'satellite'): void {
    if (!this.map || !this.street || !this.satellite) return;
    const [on, off] = l === 'street' ? [this.street, this.satellite] : [this.satellite, this.street];
    off.remove(); on.addTo(this.map); on.bringToBack();
  }

  private setTraffic(on: boolean): void {
    if (!this.map || !this.traffic) return;
    on ? this.traffic.addTo(this.map) : this.traffic.remove();
  }
}
