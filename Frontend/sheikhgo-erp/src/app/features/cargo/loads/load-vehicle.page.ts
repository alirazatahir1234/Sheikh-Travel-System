import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subject, catchError, debounceTime, map, of, startWith, switchMap } from 'rxjs';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { IconComponent } from '../../fleet-v2/shared/icon.component';
import { CargoApi } from '../core/cargo-api.service';
import { bilties, busyTrip, kg, lastTrip, packs, vehicleMatches, vehicleState, whenWords } from '../core/cargo-format';
import { cargoProducts } from '../core/cargo-products';
import { BiltyListItem, CargoDriver, CargoVehicle } from '../core/cargo.models';
import { CargoTaskBarComponent } from '../shared/cargo-ui';
import { VehicleDialog } from '../vehicles/vehicle.dialog';
import { DriverDialog } from './driver.dialog';
import { PayloadDialog } from './payload.dialog';

export interface LoadSums { weight: number; packages: number; over: number; percent: number; }

/** Weight and packages of the chosen bilties against what the vehicle carries. The API refuses too much weight as well. */
export function loadSums(chosen: Pick<BiltyListItem, 'weightKg' | 'packageCount'>[], payloadKg: number | null): LoadSums {
  const weight = chosen.reduce((a, b) => a + b.weightKg, 0), packages = chosen.reduce((a, b) => a + b.packageCount, 0);
  return {
    weight, packages, over: payloadKg == null ? 0 : Math.max(0, weight - payloadKg),
    percent: payloadKg ? Math.min(100, Math.round((weight / payloadKg) * 100)) : 0,
  };
}

/** Which vehicle, then what goes on it. From then on each package follows that vehicle. */
@Component({
  selector: 'cg-load-vehicle',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, IconComponent, CargoTaskBarComponent, PayloadDialog, DriverDialog, VehicleDialog],
  template: `
    <cg-task-bar title="Load a vehicle" />
    <main class="steps-page">
      @if (done(); as x) {
        <section class="panel done">
          <span class="done-mark"><sg-icon name="check" [size]="28" [stroke]="2.5" /></span>
          <div><h2 class="q">{{ x.plate }} is loaded</h2><p class="q-sub">{{ x.text }}</p></div>
          <div class="stack">@if (tracked()) { <a class="btn primary" routerLink="/cargo/live" [queryParams]="{ load: x.loadId }"><sg-icon name="map" />See it on the live map</a> }
            <a class="btn" [class.primary]="!tracked()" [routerLink]="['/cargo/print/load', x.loadId]" target="_blank"><sg-icon name="print" />Print load sheet for the driver</a></div>
          <a class="textlink" routerLink="/cargo">Back to all bilties</a>
        </section>
      } @else if (step() === 1) {
        <section class="panel">
          <h2 class="q">Which vehicle is going?</h2>
          @if (error(); as e) { <p class="err-line" role="alert">{{ e }}</p> }
          @if (vehicleError(); as e) { <p class="err-line" role="alert">{{ e }}</p><button type="button" class="btn" (click)="loadVehicles()">Try again</button> }
          @else if (!vehicles()) { <p class="quiet">Loading vehicles…</p> }
          @else {
            @if (vehicles()!.length > 8) {
              <label class="search"><sg-icon name="search" /><input type="search" aria-label="Search vehicles" placeholder="Number plate or driver" [value]="vehicleText()" (input)="vehicleText.set($any($event.target).value)" /></label>
            }
            <div class="stack" role="radiogroup" aria-label="Free vehicles">
              <h3 class="group">Free now</h3>
              @for (v of free(); track v.vehicleId) {
                <label class="opt veh" [class.on]="vehicle()?.vehicleId === v.vehicleId">
                  <input type="radio" name="vehicle" [checked]="vehicle()?.vehicleId === v.vehicleId" (change)="pickVehicle(v)" />
                  <span class="main"><span class="t">{{ v.plate }}</span><span class="s">{{ kind(v) }}, {{ limit(v) ? 'carries ' + kg(limit(v)) : 'weight limit not set' }}</span></span>
                  <span class="main"><span class="t2">{{ v.driverName || noDriver() }}</span><span class="s">{{ tracked() ? place(v) : lastTrip(v) }}</span></span>
                </label>
              } @empty { <p class="quiet">{{ vehicleText() ? 'No free vehicle matches this.' : vehicles()!.length ? 'No vehicle is free now.' : 'No vehicles yet.' }}</p> }
              @if (ownVehicles()) { <button type="button" class="btn dashed" (click)="adding.set(true)"><sg-icon name="plus" [size]="17" />{{ vehicles()!.length ? 'Add another vehicle' : 'Add a vehicle' }}</button> }
            </div>
            @if (busy().length) {
              <div class="stack">
                <h3 class="group">Busy</h3>
                <ul class="busy">
                  @for (v of busy(); track v.vehicleId) { <li><span><b>{{ v.plate }}</b> {{ kind(v) }}{{ v.payloadKg ? ', ' + kg(v.payloadKg) : '' }}</span><span>{{ busyWith(v) }}</span></li> }
                </ul>
              </div>
            }
            <div class="feet"><span class="spacer"></span><button type="button" class="btn primary big" [disabled]="!vehicle()" (click)="toGoods()">Next</button></div>
          }
        </section>
      } @else {
        <div class="cols">
          <section class="panel">
            <div><h2 class="q">What goes on {{ vehicle()!.plate }}?</h2>@if (onePlace(); as p) { <p class="q-sub">Waiting at {{ p }}</p> }</div>
            @if (waitingTotal() > 10 || goodsText()) {
              <label class="search"><sg-icon name="search" /><input type="search" aria-label="Search waiting bilties" placeholder="Bilty number, name or city" [value]="goodsText()" (input)="findGoods($any($event.target).value)" /></label>
            }
            @if (goodsError(); as e) { <p class="err-line" role="alert">{{ e }}</p> }
            @else if (!waiting()) { <p class="quiet">Loading bilties…</p> }
            @else {
              @for (g of groups(); track g.place) {
                <div class="stack">
                  @if (!onePlace()) { <h3 class="group">{{ g.place }}</h3> }
                  @for (b of g.items; track b.id) {
                    <label class="opt" [class.on]="chosen().has(b.id)">
                      <input type="checkbox" [checked]="chosen().has(b.id)" (change)="toggle(b)" />
                      <span class="main"><span class="t">{{ b.biltyNo }} to {{ b.destinationCity }}</span><span class="s">{{ b.senderName }}</span></span>
                      <span class="end"><span class="t2 num">{{ kg(b.weightKg) }}</span><span class="s">{{ packs(b.packageCount, b.packing) }}</span></span>
                    </label>
                  }
                </div>
              } @empty { <p class="quiet">{{ goodsText() ? 'No waiting bilty matches this.' : 'No goods are waiting. Make a bilty first.' }}</p> }
              @if (waitingTotal() > waiting()!.length) { <p class="muted">Showing {{ waiting()!.length }} of {{ waitingTotal() }}. Search to find the others.</p> }
            }
            <div><button type="button" class="btn big" [disabled]="saving()" (click)="step.set(1)"><sg-icon name="chevronLeft" />Change vehicle</button></div>
          </section>
          <aside class="side" aria-label="This load">
            <div class="muted">Weight on {{ vehicle()!.plate }}</div>
            <div class="weight num" [class.over]="sums().over > 0">{{ kg(sums().weight) }}</div>
            <div class="muted">of {{ kg(limit(vehicle()!)) }}</div>
            <div class="gauge" role="img" [attr.aria-label]="kg(sums().weight) + ' of ' + kg(limit(vehicle()!))"><div [class.over]="sums().over > 0" [style.width.%]="sums().percent"></div></div>
            @if (sums().over > 0) { <p class="err-line" role="alert">{{ kg(sums().over) }} too heavy. Remove a bilty or choose a bigger vehicle.</p> }
            <dl>
              <div><dt>Driver</dt><dd>{{ driver()?.name || vehicle()!.driverName || noDriver() }}@if (ownVehicles()) { <button type="button" class="change" [disabled]="saving()" (click)="choosing.set(true)">{{ driver() || vehicle()!.driverName ? 'Change' : 'Choose' }}</button> }</dd></div>
              <div><dt>Packages</dt><dd class="num">{{ sums().packages }}</dd></div>
              <div><dt>Stops</dt><dd>{{ stops() || 'None yet' }}</dd></div>
            </dl>
            @if (error(); as e) { <p class="err-line" role="alert">{{ e }}</p> }
            <button type="button" class="btn primary go" [disabled]="!chosen().size || sums().over > 0 || saving()" (click)="save()">{{ saving() ? 'Loading…' : chosen().size ? 'Load ' + biltyCount() : 'Choose a bilty' }}</button>
          </aside>
        </div>
      }
    </main>
    @if (asking(); as v) { <cg-payload [plate]="v.plate" [start]="limit(v)" (saved)="setLimit(v, $event)" (closed)="asking.set(null)" /> }
    @if (choosing()) { <cg-driver [vehicle]="vehicle()!" [free]="allFree()" [current]="driver()" (chosen)="driver.set($event); choosing.set(false)" (closed)="choosing.set(false)" /> }
    @if (adding()) { <cg-vehicle (saved)="added($event)" (closed)="adding.set(false)" /> }`,
  styleUrl: '../shared/cargo-steps.scss',
  styles: [`
    .veh .t { font-size: 17px; } .veh .s { font-size: 14px; }
    .t2 { display: block; font-size: 14px; font-weight: 600; }
    .end { text-align: right; }
    .busy { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
    .busy li { min-height: 56px; padding: 10px 16px; border: 1px solid var(--sg-line); border-radius: 12px; background: var(--sg-surface-2); display: flex; flex-wrap: wrap; align-items: center; gap: 4px 14px; color: var(--sg-muted); }
    .busy li span { flex: 1 1 200px; } .busy b { color: var(--sg-ink); }
    .side { display: flex; flex-direction: column; gap: 6px; font-size: 14px; }
    .weight { font-size: 30px; font-weight: 800; letter-spacing: -0.02em; line-height: 1.15; } .weight.over { color: var(--bad-fg); }
    .gauge { height: 14px; margin: 10px 0; border-radius: 7px; background: var(--sg-line-3); overflow: hidden; }
    .gauge div { height: 100%; background: var(--sg-primary); } .gauge div.over { background: #B42318; }
    .side dl { margin: 6px 0; display: flex; flex-direction: column; gap: 12px; }
    .side dl div { display: flex; align-items: baseline; justify-content: space-between; gap: 12px; } .side dt { color: var(--sg-muted); } .side dd { margin: 0; font-weight: 600; text-align: right; }
    .change { min-height: 32px; margin-left: 10px; padding: 0; border: 0; background: transparent; color: var(--sg-primary); font: inherit; text-decoration: underline; cursor: pointer; }
    .go { min-height: 52px; font-size: 15px; margin-top: 6px; }
    .go:disabled { background: var(--sg-line-2); border-color: var(--sg-line-2); color: var(--sg-ink-2); opacity: 1; }
  `],
})
export class LoadVehiclePage {
  private readonly api = inject(CargoApi);
  private readonly destroy = inject(DestroyRef);
  private readonly products = cargoProducts();
  readonly tracked = this.products.tracked; readonly ownVehicles = this.products.ownVehicles;
  readonly kg = kg; readonly packs = packs; readonly lastTrip = lastTrip;
  readonly noDriver = computed(() => (this.ownVehicles() ? 'No driver yet' : 'No driver'));

  readonly step = signal<1 | 2>(1);
  readonly vehicles = signal<CargoVehicle[] | null>(null);
  readonly vehicleError = signal<string | null>(null);
  readonly vehicleText = signal('');
  readonly vehicle = signal<CargoVehicle | null>(null);
  /** Who drives this trip, when it is not the usual driver. */
  readonly driver = signal<CargoDriver | null>(null);
  readonly choosing = signal(false);
  readonly adding = signal(false);
  /** The vehicle whose weight limit is being asked. */
  readonly asking = signal<CargoVehicle | null>(null);
  /** Limits typed here by vehicle id. The API stores one with the load, so until then it can still be corrected. */
  private readonly typedLimits = signal<ReadonlyMap<number, number>>(new Map());
  readonly waiting = signal<BiltyListItem[] | null>(null);
  readonly waitingTotal = signal(0);
  readonly goodsError = signal<string | null>(null);
  readonly goodsText = signal('');
  /** Kept by id, so a bilty stays chosen while another one is searched. */
  readonly chosen = signal<ReadonlyMap<number, BiltyListItem>>(new Map());
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly done = signal<{ loadId: number; plate: string; text: string } | null>(null);
  private readonly goods$ = new Subject<string>();
  private readonly requestId = crypto.randomUUID();
  private readonly opened = inject(ActivatedRoute).snapshot.queryParamMap;
  /** The bilty this page was opened for (?bilty=). */
  private wanted = Number(this.opened.get('bilty')) || null;

  private readonly matching = computed(() => (this.vehicles() ?? []).filter((v) => vehicleMatches(v, this.vehicleText())));
  readonly allFree = computed(() => (this.vehicles() ?? []).filter((v) => !v.busyLoadId && !v.inMaintenance));
  readonly free = computed(() => this.matching().filter((v) => !v.busyLoadId && !v.inMaintenance));
  readonly busy = computed(() => this.matching().filter((v) => v.busyLoadId || v.inMaintenance));

  readonly groups = computed(() => {
    const by = new Map<string, BiltyListItem[]>();
    const shown = this.waiting() ?? [], ids = new Set(shown.map((b) => b.id));
    for (const b of [...this.chosen().values()].filter((x) => !ids.has(x.id)).concat(shown)) by.set(b.currentPlace, [...(by.get(b.currentPlace) ?? []), b]);
    return [...by].map(([place, items]) => ({ place, items }));
  });
  readonly onePlace = computed(() => (this.groups().length === 1 ? this.groups()[0].place : null));
  readonly sums = computed(() => loadSums([...this.chosen().values()], this.vehicle() ? this.limit(this.vehicle()!) : null));
  readonly stops = computed(() => [...new Set([...this.chosen().values()].map((b) => b.destinationCity))].join(', '));
  readonly biltyCount = computed(() => bilties(this.chosen().size));

  constructor() {
    // Opened from one vehicle (?vehicle=).
    const vehicle = Number(this.opened.get('vehicle')) || undefined;
    this.loadVehicles(vehicle, !!vehicle);
    this.goods$.pipe(
      debounceTime(250), startWith(''),
      switchMap((search) => this.api.bilties({ status: 'Waiting', search: search.trim(), page: 1, pageSize: 100 }).pipe(
        map((page) => ({ page, error: null as string | null })),
        catchError((e) => of({ page: null, error: apiErrorMessage(e, 'The waiting bilties could not be loaded.') })),
      )),
      takeUntilDestroyed(),
    ).subscribe(({ page, error }) => {
      this.goodsError.set(error);
      if (!page) return;
      this.waiting.set(page.items);
      this.waitingTotal.set(page.totalCount);
      const wanted = page.items.find((b) => b.id === this.wanted);
      if (wanted) this.chosen.update((m) => new Map(m).set(wanted.id, wanted));
      this.wanted = null;
    });
  }

  /** Reads the list again and keeps `select` chosen while it is free. `go`: which vehicle is going is already answered. */
  loadVehicles(select = this.vehicle()?.vehicleId, go = false): void {
    this.vehicleError.set(null);
    this.api.vehicles().pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: (list) => {
        this.vehicles.set(list);
        const v = this.allFree().find((x) => x.vehicleId === select) ?? null;
        if (v?.vehicleId !== this.vehicle()?.vehicleId) this.driver.set(null);
        this.vehicle.set(v);
        if (!v) { this.choosing.set(false); this.step.set(1); } else if (go) this.toGoods();
      },
      error: (e) => this.vehicleError.set(apiErrorMessage(e, 'The vehicles could not be loaded.')),
    });
  }

  kind(v: CargoVehicle): string { return v.vehicleType || v.name || 'Vehicle'; }
  place(v: CargoVehicle): string {
    if (!v.position) return 'No position yet';
    const s = vehicleState(v.position, true), at = v.position.address?.split(',')[0].trim();
    return `${at ? `${at}, ` : ''}${s.fresh.toLowerCase()}`;
  }
  busyWith(v: CargoVehicle): string {
    if (!v.busyLoadId) return 'In maintenance';
    if (!this.tracked()) return busyTrip(v);
    return `On the way to ${v.busyTo ?? 'its last stop'}${v.busyExpectedAt ? `, ${whenWords(v.busyExpectedAt)}` : ''}`;
  }

  limit(v: CargoVehicle): number | null { return v.payloadKg ?? this.typedLimits().get(v.vehicleId) ?? null; }
  pickVehicle(v: CargoVehicle): void { if (v.vehicleId !== this.vehicle()?.vehicleId) this.driver.set(null); this.error.set(null); this.vehicle.set(v); }
  /** A vehicle written down here is the one that is going. */
  added(id: number | null): void { this.adding.set(false); this.vehicleText.set(''); this.loadVehicles(id ?? undefined); }
  toGoods(): void {
    const v = this.vehicle();
    if (!v) return;
    if (!v.payloadKg) { this.asking.set(v); return; }
    this.openGoods();
  }
  setLimit(v: CargoVehicle, kgs: number): void {
    this.typedLimits.update((m) => new Map(m).set(v.vehicleId, kgs));
    this.asking.set(null);
    this.openGoods();
  }
  private openGoods(): void { this.error.set(null); this.step.set(2); }
  findGoods(text: string): void { this.goodsText.set(text); this.goods$.next(text); }
  toggle(b: BiltyListItem): void {
    this.error.set(null);
    this.chosen.update((m) => { const next = new Map(m); if (!next.delete(b.id)) next.set(b.id, b); return next; });
  }

  save(): void {
    const v = this.vehicle(), ids = [...this.chosen().keys()];
    if (!v || !ids.length || this.saving() || this.sums().over > 0) return;
    this.saving.set(true);
    this.error.set(null);
    this.api.createLoad(this.requestId, v.vehicleId, ids, v.payloadKg ? null : this.limit(v), this.driver()).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: (r) => {
        const s = this.sums(), driver = this.driver()?.name ?? v.driverName;
        const then = this.tracked() ? ' Each package now follows this vehicle.' : driver ? ` The driver is ${driver}.` : '';
        this.saving.set(false);
        this.done.set({ loadId: r.id, plate: v.plate, text: `${bilties(ids.length)}, ${s.packages === 1 ? '1 package' : `${s.packages} packages`}, ${kg(s.weight)}.${then}` });
      },
      error: (e) => {
        this.saving.set(false);
        this.error.set(apiErrorMessage(e, 'The vehicle could not be loaded.'));
        // Somebody else was faster: show what is free and waiting now.
        if (e instanceof HttpErrorResponse && e.status === 409) { this.loadVehicles(); this.refreshGoods(); }
      },
    });
  }

  /** Reads the waiting bilties again and drops chosen ones that are no longer waiting. */
  private refreshGoods(): void {
    this.api.bilties({ status: 'Waiting', page: 1, pageSize: 100 }).pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: (page) => {
        this.waiting.set(page.items);
        this.waitingTotal.set(page.totalCount);
        this.goodsText.set('');
        if (page.totalCount <= page.items.length) {
          const still = new Set(page.items.map((b) => b.id));
          this.chosen.update((m) => new Map([...m].filter(([id]) => still.has(id))));
        }
      },
      error: () => undefined,
    });
  }
}
