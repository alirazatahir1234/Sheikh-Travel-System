import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, exhaustMap, interval, map, of, switchMap, timer } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { GpsRealtimeService } from '../../../core/services/gps-realtime.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { FreshnessBadgeComponent } from '../../../shared/components/freshness-badge/freshness-badge.component';
import { IconComponent } from '../../fleet-v2/shared/icon.component';
import { CargoApi } from '../core/cargo-api.service';
import { arrivalWords, kg, loadRoute, mergePosition, onBoard, packs, vehicleState, whereWords } from '../core/cargo-format';
import { cargoProducts, onlyWhen } from '../core/cargo-products';
import { CARGO_PERMISSIONS, CargoLoad, CargoTrack } from '../core/cargo.models';
import { CargoMapComponent, CargoMapStop, CargoMapVehicle } from '../shared/cargo-map.component';
import { CargoHeaderComponent } from '../shared/cargo-ui';

const POLL_MS = 30_000, TRACK_MS = 120_000;

/** Every vehicle with goods on it. The list is read again every 30 seconds; the tracking hub moves the vehicles in between. */
@Component({
  selector: 'cg-live',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, IconComponent, CargoHeaderComponent, CargoMapComponent, FreshnessBadgeComponent],
  template: `
    <cg-header title="Live map">
      @if (canLoad) { <a class="btn" routerLink="/cargo/load"><sg-icon name="truck" [size]="16" />Load a vehicle</a> }
      @if (canMake) { <a class="btn primary" routerLink="/cargo/new"><sg-icon name="plus" [size]="16" />New bilty</a> }
    </cg-header>
    <main class="wrap">
      <section class="list" aria-label="Vehicles carrying goods">
        @if (error(); as e) { <div class="banner warn" role="status">{{ e }}</div> }
        @if (loads(); as list) {
          <h2>{{ list.length === 1 ? '1 vehicle carrying goods' : list.length + ' vehicles carrying goods' }}</h2>
          @for (c of cards(); track c.load.loadId) {
            <article class="v" [class.on]="c.load.loadId === selectedId()">
              <button type="button" [attr.aria-expanded]="c.load.loadId === selectedId()" (click)="select(c.load.loadId)">
                <span class="top"><span class="plate">{{ c.load.vehiclePlate }}</span>
                  @if (c.state.tone === 'old') { <app-freshness-badge [at]="c.load.position?.fixAt" [now]="now()" /> }
                  @else { <span class="pill" [class]="c.state.tone"><span class="dot" aria-hidden="true"></span>{{ c.state.label }}</span> }</span>
                <span class="route">{{ c.route }}</span>
                <span class="where">{{ c.where }}</span>
              </button>
              @if (c.load.loadId === selectedId()) {
                <div class="goods">
                  <div class="sum">{{ c.sum }}</div>
                  <ul>
                    @for (b of c.bilties; track b.id) {
                      <li><a [routerLink]="['/cargo', b.id]"><span><b>{{ b.biltyNo }}</b><small>{{ packs(b.packageCount, b.packing) }}</small></span>
                        <span class="to"><b>{{ b.destinationCity }}</b><small>{{ b.eta }}</small></span></a></li>
                    }
                  </ul>
                  <a class="sheet" [routerLink]="['/cargo/print/load', c.load.loadId]" target="_blank"><sg-icon name="print" [size]="16" />Print load sheet</a>
                </div>
              }
            </article>
          } @empty { <p class="muted">When you load a vehicle, it shows here until the goods are delivered.</p> }
        } @else if (!error()) { <p class="muted">Loading vehicles…</p> }
      </section>
      <section class="mapbox" aria-label="Map">
        <cg-map label="Map of the vehicles carrying goods" [vehicles]="pins()" [selectedId]="selected()?.vehicleId ?? null" [travelled]="line()"
          [aheadPolyline]="track()?.aheadPolyline ?? null" [stops]="stops()" [fitKey]="fitKey()" (picked)="selectVehicle($event)" />
      </section>
    </main>`,
  styles: [`
    .wrap { display: flex; flex-wrap: wrap; align-items: stretch; min-height: calc(100vh - var(--fx-top, 72px) - 130px); }
    .list { flex: 1 1 340px; max-width: 460px; min-width: 0; background: var(--sg-surface); border-right: 1px solid var(--sg-line); padding: 18px 20px 24px; display: flex; flex-direction: column; gap: 12px; }
    .list h2 { margin: 0; font-size: 15px; }
    .mapbox { flex: 999 1 460px; min-width: 0; min-height: 460px; position: relative; }
    .v { border: 1px solid var(--sg-line-2); border-radius: 12px; overflow: hidden; background: var(--sg-surface); }
    .v.on { border-color: var(--sg-primary); background: var(--sg-selected); }
    .v > button { width: 100%; border: 0; background: transparent; padding: 14px 16px; text-align: left; cursor: pointer; display: flex; flex-direction: column; gap: 4px; }
    .top { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
    .plate { font-size: 16px; font-weight: 700; } .route { font-size: 14px; } .where { font-size: 13px; color: var(--sg-muted); }
    .pill.moving { background: var(--ok-bg); color: var(--ok-fg); } .pill.stopped { background: var(--warn-bg); color: var(--warn-fg); } .pill.loaded { background: #DBEAFE; color: #1E40AF; }
    .goods { padding: 0 16px 14px; }
    .sum { padding: 10px 0 4px; border-top: 1px solid var(--sg-line-2); font-size: 13px; font-weight: 700; }
    ul { list-style: none; margin: 0; padding: 0; } .sheet { min-height: 44px; display: inline-flex; align-items: center; gap: 8px; font-size: 13px; font-weight: 600; }
    li a { min-height: 48px; padding: 6px 0; display: flex; align-items: center; justify-content: space-between; gap: 12px; text-decoration: none; color: var(--sg-ink); }
    li b { display: block; font-size: 14px; } li span:first-child b { color: var(--sg-primary); } li small { font-size: 13px; color: var(--sg-muted); } .to { text-align: right; } .to b { font-size: 13px; font-weight: 600; }
    @media (max-width: 860px) { .wrap { flex-direction: column-reverse; min-height: 0; } .list { max-width: none; border-right: 0; } .mapbox { flex: none; height: 46vh; min-height: 300px; } }
  `],
})
export class CargoLivePage {
  private readonly api = inject(CargoApi);
  private readonly hub = inject(GpsRealtimeService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly auth = inject(AuthService);
  readonly canMake = this.auth.hasPermission(CARGO_PERMISSIONS.manage);
  readonly canLoad = this.auth.hasPermission(CARGO_PERMISSIONS.loads);
  readonly packs = packs;

  readonly loads = signal<CargoLoad[] | null>(null);
  readonly error = signal<string | null>(null);
  readonly now = signal(new Date());
  readonly selectedId = signal<number | null>(Number(this.route.snapshot.queryParamMap.get('load')) || null);
  readonly track = signal<CargoTrack | null>(null);
  private readonly trackOf = signal<number | null>(null);

  readonly cards = computed(() => (this.loads() ?? []).map((load) => {
    const now = this.now(), left = !!load.leftAt, on = onBoard(load);
    const n = on.reduce((a, b) => a + b.packageCount, 0);
    return {
      load, state: vehicleState(load.position, left, now), route: loadRoute(load), where: whereWords(load.position, left, load.fromPlace, now),
      sum: `${n === 1 ? '1 package' : `${n} packages`} on board, ${kg(on.reduce((a, b) => a + b.weightKg, 0))}`,
      bilties: on.map((b) => ({ ...b, eta: arrivalWords(b, left, now) })),
    };
  }));
  readonly selected = computed(() => this.loads()?.find((l) => l.loadId === this.selectedId()) ?? null);
  readonly pins = computed<CargoMapVehicle[]>(() => this.cards().filter((c) => c.load.position).map(({ load, state }) => ({
    id: load.vehicleId, plate: load.vehiclePlate, lat: load.position!.latitude, lng: load.position!.longitude, heading: load.position!.heading, tone: state.tone,
  })));
  readonly stops = computed<CargoMapStop[]>(() => {
    const l = this.selected(), seen = new Set<string>();
    return !l ? [] : onBoard(l).filter((b) => b.destinationLatitude != null && b.destinationLongitude != null && !seen.has(b.destinationCity) && !!seen.add(b.destinationCity))
      .map((b) => ({ name: b.destinationCity, lat: b.destinationLatitude!, lng: b.destinationLongitude! }));
  });
  /** The way travelled, drawn up to where the vehicle is now. */
  readonly line = computed(() => {
    if (this.trackOf() !== this.selectedId()) return [];
    const p = this.selected()?.position, path = (this.track()?.travelled ?? []).map((t) => ({ lat: t.latitude, lng: t.longitude }));
    return p && path.length ? [...path, { lat: p.latitude, lng: p.longitude }] : path;
  });
  readonly fitKey = computed(() => `${this.selectedId() ?? 'all'}:${this.trackOf() === this.selectedId()}`);

  constructor() {
    onlyWhen(cargoProducts().tracked);
    const destroy = inject(DestroyRef);
    interval(10_000).pipe(takeUntilDestroyed()).subscribe(() => this.now.set(new Date()));

    timer(0, POLL_MS).pipe(
      exhaustMap(() => this.api.liveLoads().pipe(
        map((loads) => ({ loads, error: null as string | null })),
        catchError((e) => of({ loads: null, error: apiErrorMessage(e, 'The vehicles could not be read.') })),
      )),
      takeUntilDestroyed(),
    ).subscribe((r) => {
      this.now.set(new Date());
      this.error.set(r.error && this.loads() ? 'No answer from the server. These are the last known positions.' : r.error);
      if (!r.loads) return;
      this.loads.set(r.loads);
      if (!r.loads.some((l) => l.loadId === this.selectedId())) this.selectedId.set(r.loads[0]?.loadId ?? null);
    });

    // The selected vehicle's way: read when it is chosen, then every two minutes.
    toObservable(this.selectedId).pipe(
      switchMap((id) => (id == null ? of({ id, track: null }) : timer(0, TRACK_MS).pipe(
        exhaustMap(() => this.api.loadTrack(id).pipe(catchError(() => of(null)))), map((track) => ({ id, track })),
      ))),
      takeUntilDestroyed(),
    ).subscribe(({ id, track }) => { if (track || this.trackOf() !== id) { this.track.set(track); this.trackOf.set(id); } });

    this.hub.locationUpdates$.pipe(takeUntilDestroyed()).subscribe((p) => {
      const list = this.loads();
      if (!list?.some((l) => l.vehicleId === p.vehicleId)) return;
      this.now.set(new Date());
      this.loads.set(list.map((l) => (l.vehicleId === p.vehicleId ? { ...l, position: mergePosition(l.position, p) } : l)));
    });
    void this.hub.connect({ asDispatcher: true }).catch(() => undefined);
    destroy.onDestroy(() => void this.hub.releaseDispatcher());
  }

  select(id: number): void {
    this.selectedId.set(id);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { load: id }, replaceUrl: true });
  }
  selectVehicle(vehicleId: number): void {
    const l = this.loads()?.find((x) => x.vehicleId === vehicleId);
    if (l) this.select(l.loadId);
  }
}
