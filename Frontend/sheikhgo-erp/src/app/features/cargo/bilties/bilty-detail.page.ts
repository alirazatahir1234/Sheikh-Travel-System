import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnDestroy, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { Subject, catchError, combineLatest, exhaustMap, filter, interval, map, of, startWith, switchMap, timer } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { GpsRealtimeService } from '../../../core/services/gps-realtime.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { freshness } from '../../../modules/ai/shared/ai-vehicle-card/ai-vehicle-card.util';
import { FreshnessBadgeComponent } from '../../../shared/components/freshness-badge/freshness-badge.component';
import { routeParam } from '../../fleet-v2/core/route-signals';
import { IconComponent } from '../../fleet-v2/shared/icon.component';
import { CargoApi } from '../core/cargo-api.service';
import { agoWords, capital, journeySteps, kg, mergePosition, money, packs, vehicleState, whenWords } from '../core/cargo-format';
import { cargoProducts } from '../core/cargo-products';
import { BiltyDetail, BiltyMovement, CARGO_PERMISSIONS, CargoTrack, TERMS } from '../core/cargo.models';
import { CargoMapComponent, CargoMapStop, CargoMapVehicle } from '../shared/cargo-map.component';
import { BiltyStatusComponent } from '../shared/cargo-ui';
import { CancelDialog } from './cancel.dialog';
import { DeliverDialog } from './deliver.dialog';
import { UnloadDialog } from './unload.dialog';

const POLL_MS = 30_000, TRACK_MS = 120_000;

/** One bilty: where the goods are, when they arrive, and every vehicle and place they have been on. */
@Component({
  selector: 'cg-bilty-detail',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [NgTemplateOutlet, RouterLink, IconComponent, BiltyStatusComponent, FreshnessBadgeComponent, CargoMapComponent, UnloadDialog, DeliverDialog, CancelDialog],
  template: `
    @if (bilty(); as b) {
      <div class="page-head">
        <div class="row">
          <div>
            <div class="crumb"><a routerLink="/cargo">Bilties</a></div>
            <h1>{{ b.biltyNo }} <cg-status [status]="b.status" /></h1>
            <div class="muted">{{ packs(b.packageCount, b.packing) }} of {{ b.goods }}, {{ b.originCity }} to {{ b.destinationCity }}</div>
          </div>
          <div class="actions">
            <a class="btn" [routerLink]="['/cargo/print/bilty', b.id]" target="_blank"><sg-icon name="print" [size]="16" />Print bilty</a>
            <a class="btn" [routerLink]="['/cargo/print/labels', b.id]" target="_blank"><sg-icon name="box" [size]="16" />Print labels</a>
            @if (tracked() && b.vehicle?.driverPhone; as phone) { <a class="btn primary call" [href]="'tel:' + phone"><sg-icon name="phone" [size]="16" />Call driver</a> }
          </div>
        </div>
      </div>
      <main class="body" [class.more]="more()" [class.plain]="!tracked()">
        @if (error(); as e) { <div class="banner warn" role="status">{{ e }}</div> }
        <div class="two">
          @if (hasMap()) {
            <section class="card map" aria-label="Map">
              <cg-map [label]="'Map of ' + b.biltyNo" [vehicles]="pin()" [travelled]="line()" [aheadPolyline]="b.vehicle ? track()?.aheadPolyline ?? null : null" [stops]="stops()" [fitKey]="fitKey()" />
              @if (b.vehicle?.position; as p) { <div class="age"><app-freshness-badge [at]="p.fixAt" [now]="now()" /><span>{{ ago(p.fixAt) }}</span></div> }
            </section>
          }
          @if (!tracked()) {
            <section class="card journey" aria-label="Where it is">
              <ng-container [ngTemplateOutlet]="where" />
              @if (b.vehicle; as v) {
                <div class="driver"><span class="face"><sg-icon name="user" [size]="20" /></span>
                  <div class="who"><div class="t">{{ v.driverName || 'No driver written down' }}</div>@if (v.driverPhone) { <div class="s">{{ v.driverPhone }}</div> }</div>
                  @if (v.driverPhone) { <a class="btn primary" [href]="'tel:' + v.driverPhone"><sg-icon name="phone" [size]="17" />Call driver</a> }</div>
                <p class="note">This vehicle has no tracker, so there is no map.{{ v.driverPhone ? ' Call the driver to ask where it is.' : '' }}</p>
              }
              <ng-container [ngTemplateOutlet]="todo" />
            </section>
          }
          <section class="card journey" aria-label="Journey">
            @if (tracked()) { <ng-container [ngTemplateOutlet]="where" /> }
            <ol>
              @for (s of steps(); track s.key) {
                <li [class]="s.state"><span class="mark"><span class="dot">@if (s.state === 'done') { <sg-icon name="check" [size]="13" [stroke]="3" /> }</span><span class="rail"></span></span>
                  <span class="text"><span><span class="t">{{ s.title }}</span>@if (s.sub) { <span class="s">{{ s.sub }}</span> }</span><span class="w">{{ s.when }}</span></span></li>
              }
            </ol>
            @if (tracked()) { <ng-container [ngTemplateOutlet]="todo" /> }
          </section>
          <ng-template #where><div><div class="muted">{{ head().small }}</div><div class="when">{{ head().big }}</div>@if (head().line) { <div class="muted">{{ head().line }}</div> }</div></ng-template>
          <ng-template #todo>
            <div class="todo">
              @if (b.status === 'Waiting' && canLoad) { <a class="btn primary" [routerLink]="['/cargo/load']" [queryParams]="{ bilty: b.id }"><sg-icon name="truck" />Load it on a vehicle</a> }
              @if (b.vehicle && canLoad) { <button type="button" class="btn" (click)="ask('unload', b)">Take off the vehicle</button> }
              @if (canDeliver(b)) { <button type="button" class="btn" (click)="ask('deliver', b)"><sg-icon name="check" />Mark as delivered</button> }
              @if (b.status === 'Waiting' && canMake) { <button type="button" class="btn" (click)="ask('cancel', b)">Cancel bilty</button> }
            </div>
          </ng-template>
        </div>
        <section class="card extra" aria-label="Package record">
          <h2>Where the packages have been</h2>
          @if (b.movements.length) {
            <div class="tbl-wrap"><table class="tbl moves">
              <thead><tr><th scope="col">From</th><th scope="col">To</th><th scope="col">Vehicle</th><th scope="col">Loaded</th><th scope="col">Unloaded</th><th scope="col">Packages</th></tr></thead>
              <tbody>
                @for (m of b.movements; track $index) {
                  <tr><td>{{ m.fromPlace }}</td><td>{{ to(b, m) }}</td><td>{{ m.vehiclePlate }}{{ m.driverName ? ', ' + m.driverName : '' }}</td><td>{{ when(m.loadedAt) }}</td>
                    <td>@if (m.unloadedAt) { {{ when(m.unloadedAt) }} } @else { <b class="now-on">On board now</b> }</td><td class="num">{{ m.packages }} of {{ b.packageCount }}</td></tr>
                }
              </tbody></table></div>
          } @else { <p class="muted">They have not been on a vehicle yet.</p> }
        </section>
        <section class="card extra facts" aria-label="Bilty details">
          <div><div class="k">Sender</div><div class="v">{{ b.senderName }}</div><div class="muted">{{ place(b.originAddress, b.originCity) }}</div>@if (b.senderPhone) { <a [href]="'tel:' + b.senderPhone">{{ b.senderPhone }}</a> }</div>
          <div><div class="k">Receiver</div><div class="v">{{ b.receiverName }}</div><div class="muted">{{ place(b.destinationAddress, b.destinationCity) }}</div>@if (b.receiverPhone) { <a [href]="'tel:' + b.receiverPhone">{{ b.receiverPhone }}</a> }</div>
          <div><div class="k">Goods</div><div class="v">{{ packs(b.packageCount, b.packing) }}, {{ kg(b.weightKg) }}</div><div class="muted">{{ b.goodsValue != null ? 'Value ' + money(b.goodsValue, b.currencyCode) : 'No value entered' }}</div></div>
          <div><div class="k">Freight</div><div class="v">{{ money(b.freight, b.currencyCode) }}</div><div class="muted">{{ terms[b.paymentTerm].label }}{{ b.paymentTerm === 'ToPay' ? ', collect on delivery' : '' }}</div></div>
        </section>
      </main>
      @if (tracked()) {
        <div class="phone-bar">
          @if (b.vehicle?.driverPhone; as phone) { <a class="btn primary" [href]="'tel:' + phone"><sg-icon name="phone" />Call driver</a> }
          <button type="button" class="btn" [attr.aria-expanded]="more()" (click)="more.set(!more())">{{ more() ? 'Less' : 'Details' }}</button>
        </div>
      }
      @if (asked(); as a) {
        @switch (a.what) {
          @case ('unload') { <cg-unload [bilty]="a.bilty" [now]="now()" (saved)="changed()" (closed)="asked.set(null)" /> }
          @case ('deliver') { <cg-deliver [bilty]="a.bilty" (saved)="changed()" (closed)="asked.set(null)" /> }
          @case ('cancel') { <cg-cancel [bilty]="a.bilty" (saved)="changed()" (closed)="asked.set(null)" /> }
        }
      }
    } @else {
      <main class="page-body"><div class="card empty">
        @if (missing()) { <p>This bilty was not found in the selected company.</p><a class="btn" routerLink="/cargo">All bilties</a> }
        @else if (error(); as e) { <p role="alert">{{ e }}</p><button type="button" class="btn" (click)="retry.next()">Try again</button> }
        @else { Loading the bilty… }
      </div></main>
    }`,
  styles: [`
    h1 { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
    .page-head { padding-bottom: 16px; }
    .body { padding: 20px 24px 28px; display: flex; flex-direction: column; gap: 16px; }
    .two { display: flex; flex-wrap: wrap; gap: 16px; align-items: stretch; }
    .map { flex: 1 1 520px; min-width: 0; min-height: min(540px, 112vw); position: relative; overflow: hidden; }
    .age { position: absolute; z-index: 1; left: 14px; top: 14px; padding: 8px 12px; border-radius: 10px; background: #fff; box-shadow: var(--shadow-card); display: flex; align-items: center; gap: 10px; font-size: 13px; }
    .journey { flex: 1 1 420px; min-width: 0; padding: 24px; display: flex; flex-direction: column; gap: 22px; }
    .when { margin: 2px 0 4px; font-size: 32px; font-weight: 800; letter-spacing: -0.02em; line-height: 1.15; }
    ol { list-style: none; margin: 0; padding: 0; font-size: 15px; }
    li { display: flex; gap: 12px; }
    .mark { display: flex; flex-direction: column; align-items: center; }
    .mark .dot { width: 22px; height: 22px; border-radius: 50%; display: flex; align-items: center; justify-content: center; background: #fff; border: 2px solid #9FB0AD; color: #fff; }
    .done .dot { background: var(--sg-primary); border-color: var(--sg-primary); } .now .dot { border: 6px solid var(--st-moving-fg); } .old .dot { border: 6px solid #6B7F7B; } .stopped .dot { background: var(--bad-fg); border-color: var(--bad-fg); }
    .rail { flex: 1; width: 2px; margin: 4px 0; background: #CBD6D4; } .done .rail { background: var(--sg-primary); } li:last-child .rail { display: none; }
    .text { flex: 1; min-width: 0; padding-bottom: 16px; display: flex; justify-content: space-between; gap: 12px; }
    .t { font-weight: 600; } .now .t, .old .t { font-weight: 700; } .s { display: block; margin-top: 2px; } .s, .w { font-size: 13px; color: var(--sg-muted); } .w { text-align: right; white-space: nowrap; }
    .todo { margin-top: auto; display: flex; flex-wrap: wrap; gap: 10px; } .todo:empty { display: none; } .todo .btn { flex: 1 1 180px; height: 48px; }
    .driver { padding: 14px 16px; border: 1px solid var(--sg-line); border-radius: 12px; background: var(--sg-surface-2); display: flex; flex-wrap: wrap; align-items: center; gap: 12px; } .driver .btn { min-height: 44px; }
    .face { width: 44px; height: 44px; border-radius: 50%; background: var(--sg-primary-tint); color: var(--sg-primary); display: flex; align-items: center; justify-content: center; flex-shrink: 0; } .who { flex: 1 1 140px; min-width: 0; overflow-wrap: anywhere; }
    .note { margin: 0; font-size: 14px; }
    .extra h2 { margin: 0; padding: 18px 20px 14px; font-size: 17px; } .extra > p { margin: 0; padding: 0 20px 20px; }
    .moves { min-width: 860px; } .moves th, .moves td { padding-left: 20px; padding-right: 20px; } .now-on { color: var(--ok-fg); }
    .facts { padding: 20px; display: grid; grid-template-columns: repeat(auto-fit, minmax(200px, 1fr)); gap: 20px 28px; }
    .k { font-size: 12px; color: var(--sg-muted); } .v { margin: 2px 0; font-size: 15px; font-weight: 700; overflow-wrap: anywhere; } .facts .muted, .facts a { font-size: 13px; }
    .empty p { margin: 0 0 12px; }
    .phone-bar { display: none; }
    @media (max-width: 640px) {
      .call { display: none; }
      .body { padding: 0 0 12px; gap: 12px; }
      .two { gap: 0; } .map { flex-basis: 100%; min-height: 340px; border-radius: 0; border-width: 0 0 1px; } .journey { flex-basis: 100%; border-radius: 0; border: 0; padding: 20px; gap: 18px; }
      .when { font-size: 28px; }
      .extra { display: none; border-radius: 0; border-left: 0; border-right: 0; } .more .extra { display: block; } .more .facts { display: grid; }
      /* Without a map there is room for everything, as cards one under the other. */
      .plain { padding: 14px; } .plain .two { gap: 12px; } .plain .journey, .plain .extra { border: 1px solid var(--sg-line); border-radius: 14px; } .plain .extra { display: block; } .plain .facts { display: grid; }
      /* 18px is the bottom padding of the page area (.stb-content), which a sticky bar would otherwise stop above. */
      .phone-bar { position: sticky; bottom: -18px; display: flex; gap: 10px; padding: 12px 20px; background: var(--sg-surface); border-top: 1px solid var(--sg-line); }
      .phone-bar .btn { flex: 1; min-height: 50px; }
    }
  `],
})
export class BiltyDetailPage implements OnDestroy {
  private readonly api = inject(CargoApi);
  private readonly hub = inject(GpsRealtimeService);
  private readonly auth = inject(AuthService);
  readonly canLoad = this.auth.hasPermission(CARGO_PERMISSIONS.loads);
  readonly canMake = this.auth.hasPermission(CARGO_PERMISSIONS.manage);
  /** Without GPS there is no position, so no map, distance or arrival time either. */
  readonly tracked = cargoProducts().tracked;
  readonly terms = TERMS; readonly packs = packs; readonly kg = kg; readonly money = money;

  private readonly id = routeParam('id');
  readonly retry = new Subject<void>();
  readonly bilty = signal<BiltyDetail | null>(null);
  readonly track = signal<CargoTrack | null>(null);
  readonly error = signal<string | null>(null);
  readonly missing = signal(false);
  readonly now = signal(new Date());
  /** Phone: the record and the parties open under "Details". */
  readonly more = signal(false);
  /** The open form, with the bilty as it was when the form opened, so a refresh behind it cannot change what is being answered. */
  readonly asked = signal<{ what: 'unload' | 'deliver' | 'cancel'; bilty: BiltyDetail } | null>(null);

  readonly steps = computed(() => (this.bilty() ? journeySteps(this.bilty()!, this.now(), this.tracked()) : []));
  readonly head = computed(() => headline(this.bilty()!, this.now(), this.tracked()));
  readonly pin = computed<CargoMapVehicle[]>(() => {
    const v = this.bilty()?.vehicle, p = v?.position;
    return v && p ? [{ id: v.vehicleId, plate: v.vehiclePlate, lat: p.latitude, lng: p.longitude, heading: p.heading, tone: vehicleState(p, v.hasLeft, this.now()).tone }] : [];
  });
  readonly stops = computed<CargoMapStop[]>(() => {
    const b = this.bilty();
    return !b ? [] : [
      { name: b.originCity, lat: b.originLatitude, lng: b.originLongitude }, { name: b.destinationCity, lat: b.destinationLatitude, lng: b.destinationLongitude },
    ].filter((s): s is CargoMapStop => s.lat != null && s.lng != null);
  });
  readonly line = computed(() => {
    const path = (this.track()?.travelled ?? []).map((t) => ({ lat: t.latitude, lng: t.longitude })), p = this.pin()[0];
    return p && path.length ? [...path, { lat: p.lat, lng: p.lng }] : path;
  });
  readonly hasMap = computed(() => this.tracked() && (this.pin().length > 0 || this.stops().length > 0 || this.line().length > 0));
  readonly fitKey = computed(() => `${this.bilty()?.id}:${!!this.track()}`);
  /** This page listens to the tracking hub, and lets go of it at the end. */
  private followed = false;
  private readonly moving = computed(() => this.bilty()?.status === 'OnTheWay');

  constructor() {
    interval(10_000).pipe(takeUntilDestroyed()).subscribe(() => this.now.set(new Date()));

    const id$ = toObservable(this.id).pipe(map(Number), filter((id) => id > 0));
    combineLatest([id$, this.retry.pipe(startWith(undefined))]).pipe(
      switchMap(([id]) => {
        if (this.bilty()?.id !== id) { this.bilty.set(null); this.track.set(null); }
        this.missing.set(false);
        this.error.set(null);
        // A bilty on its way is read again every 30 seconds; the others only change when someone works on them.
        return timer(0, POLL_MS).pipe(
          filter((n) => n === 0 || this.moving()),
          exhaustMap(() => this.api.bilty(id).pipe(map((bilty) => ({ bilty, error: null as unknown })), catchError((error: unknown) => of({ bilty: null, error })))),
        );
      }),
      takeUntilDestroyed(),
    ).subscribe(({ bilty, error }) => {
      this.now.set(new Date());
      if (bilty) { this.bilty.set(!this.tracked() && bilty.vehicle ? { ...bilty, vehicle: { ...bilty.vehicle, position: null } } : bilty); this.error.set(null); return; }
      if (error instanceof HttpErrorResponse && error.status === 404) { this.bilty.set(null); this.missing.set(true); return; }
      this.error.set(this.bilty() ? `No answer from the server. This is ${this.tracked() ? 'the last known position' : 'what was known last'}.` : apiErrorMessage(error, 'The bilty could not be loaded.'));
    });

    // The way travelled exists once the goods have been on a vehicle.
    toObservable(computed(() => { const b = this.bilty(); return this.tracked() && b?.movements.length ? `${b.id}:${b.movements.length}` : null; })).pipe(
      switchMap((key) => (key ? timer(0, TRACK_MS).pipe(
        filter((n) => n === 0 || this.moving()),
        exhaustMap(() => this.api.biltyTrack(Number(key.split(':')[0])).pipe(catchError(() => of(null)))),
      ) : of(null))),
      takeUntilDestroyed(),
    ).subscribe((t) => { if (t) this.track.set(t); });

    this.followed = this.tracked();
    if (!this.followed) return;
    this.hub.locationUpdates$.pipe(filter((p) => p.vehicleId === this.bilty()?.vehicle?.vehicleId), takeUntilDestroyed()).subscribe((p) => {
      this.now.set(new Date());
      this.bilty.update((b) => (b?.vehicle ? { ...b, vehicle: { ...b.vehicle, position: mergePosition(b.vehicle.position, p) } } : b));
    });
    void this.hub.connect({ asDispatcher: true }).catch(() => undefined);
  }

  ngOnDestroy(): void { if (this.followed) void this.hub.releaseDispatcher(); }

  ask(what: 'unload' | 'deliver' | 'cancel', bilty: BiltyDetail): void { this.asked.set({ what, bilty }); }
  changed(): void { this.asked.set(null); this.retry.next(); }
  /** On a vehicle, or waiting somewhere after a ride, where the receiver can fetch the goods as well. */
  canDeliver(b: BiltyDetail): boolean { return this.canLoad && (b.status === 'OnTheWay' || (b.status === 'Waiting' && b.movements.length > 0)); }

  ago(iso: string): string { return agoWords(iso, this.now()); }
  when(iso: string): string { return capital(whenWords(iso, this.now())); }
  place(address: string | null, city: string): string { return address ? `${address}, ${city}` : city; }
  to(b: BiltyDetail, m: BiltyMovement): string { return m.toPlace ?? (m.unloadedAt ? '' : this.place(b.destinationAddress, b.destinationCity)); }
}

/** The one thing people open a bilty for, in big letters. */
export function headline(b: BiltyDetail, now = new Date(), tracked = true): { small: string; big: string; line: string } {
  const goods = packs(b.packageCount, b.packing), v = b.vehicle;
  if (b.status === 'Cancelled') return { small: 'Cancelled', big: capital(whenWords(b.cancelledAt, now)), line: b.cancelReason ?? '' };
  if (b.status === 'Delivered') return { small: `Delivered to ${b.destinationCity}`, big: capital(whenWords(b.deliveredAt, now)), line: b.receivedBy ? `Received by ${b.receivedBy}.` : '' };
  if (!v) return { small: 'Waiting at', big: b.currentPlace, line: `${goods}, ${kg(b.weightKg)}. Not on a vehicle now.` };
  if (!tracked) {
    const ride = b.movements.find((m) => !m.unloadedAt), all = b.packageCount === 1 ? `The ${goods.slice(2)} is` : `All ${goods} are`;
    return { small: `On the way to ${b.destinationCity} with`, big: v.vehiclePlate, line: `${ride ? `Loaded at ${ride.fromPlace} ${whenWords(ride.loadedAt, now)}. ` : ''}${all} on board.` };
  }
  const on = `${b.packageCount === 1 ? goods : `All ${goods}`} ${b.packageCount === 1 ? 'is' : 'are'} on ${v.vehiclePlate}${v.driverName ? ` with ${v.driverName}` : ''}.`;
  if (!v.hasLeft) return { small: `On ${v.vehiclePlate}`, big: 'Not left yet', line: on };
  const left = v.kmLeft != null ? `${Math.round(v.kmLeft)} km left. ` : '';
  if (v.expectedAt) return { small: `Reaches ${b.destinationCity}`, big: capital(whenWords(v.expectedAt, now)), line: left + on };
  const why = b.destinationLatitude == null ? 'The receiver has no place on the map. '
    : !v.position ? 'No position from the tracker yet. ' : freshness(v.position.fixAt, now) !== 'Live' ? 'The tracker has not answered lately. ' : '';
  return { small: `On the way to ${b.destinationCity}`, big: 'No arrival time', line: why + on };
}
