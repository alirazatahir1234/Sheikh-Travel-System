import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { IconComponent } from '../../fleet-v2/shared/icon.component';
import { CargoApi } from '../core/cargo-api.service';
import { busyTrip, kg, lastTrip, vehicleMatches } from '../core/cargo-format';
import { cargoProducts, onlyWhen } from '../core/cargo-products';
import { CARGO_PERMISSIONS, CargoVehicle } from '../core/cargo.models';
import { CargoHeaderComponent } from '../shared/cargo-ui';
import { VehicleDialog } from './vehicle.dialog';

/** The vehicles a company without GPS & Fleet writes down itself: what each can carry, who drives it and whether it is free. */
@Component({
  selector: 'cg-vehicle-list',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, IconComponent, CargoHeaderComponent, VehicleDialog],
  template: `
    <cg-header title="Vehicles" [sub]="sub()" [beside]="true">
      @if (canChange && vehicles()?.length) { <button type="button" class="btn primary" (click)="open(null)"><sg-icon name="plus" [size]="16" />Add a vehicle</button> }
    </cg-header>
    <main class="page-body">
      @if (error(); as e) {
        <div class="card empty" role="alert"><p>{{ e }}</p><button type="button" class="btn" (click)="load()">Try again</button></div>
      } @else if (!vehicles()) {
        <div class="card empty">Loading vehicles…</div>
      } @else if (!vehicles()!.length) {
        <section class="card first">
          <span class="mark"><sg-icon name="truck" [size]="26" /></span>
          @if (canChange) {
            <div><h2>Add your first vehicle</h2><p>Write its number, how much it can carry and who drives it. Then you can load your bilties on it.</p></div>
            <button type="button" class="btn primary" (click)="open(null)"><sg-icon name="plus" [size]="17" />Add a vehicle</button>
          } @else { <div><h2>No vehicles yet</h2><p>Someone who loads vehicles can add the first one.</p></div> }
        </section>
      } @else {
        <label class="search" [class.few]="vehicles()!.length <= 8"><sg-icon name="search" [size]="17" />
          <input type="search" aria-label="Search vehicles" placeholder="Vehicle number or driver" [value]="text()" (input)="text.set($any($event.target).value)" /></label>
        <section class="card list">
          @if (shown().length) {
            <table class="tbl">
              <thead><tr><th scope="col" class="w1">Vehicle</th><th scope="col">Can carry</th><th scope="col" class="w3">Usual driver</th><th scope="col" class="w4">Now</th><th scope="col"><span class="hide">Actions</span></th></tr></thead>
              <tbody>
                @for (v of shown(); track v.vehicleId) {
                  <tr>
                    <th scope="row" class="c-plate"><div class="plate">{{ v.plate }}</div><div class="s wide">{{ v.vehicleType || 'Vehicle' }}</div></th>
                    <td class="c-carry"><span class="phone">{{ v.vehicleType || 'Vehicle' }}, </span><span class="b num">{{ v.payloadKg ? kg(v.payloadKg) : 'Not written' }}</span></td>
                    <td class="c-driver"><div class="b">{{ v.driverName || 'No driver yet' }}</div><div class="s wide">{{ v.driverName ? v.driverPhone : 'Ask when loading' }}</div></td>
                    <td class="c-now"><span class="pill" [class]="now(v).cls"><span class="dot" aria-hidden="true"></span>{{ now(v).label }}</span><div class="s">{{ v.busyLoadId ? busyTrip(v) : lastTrip(v) }}</div></td>
                    <td class="c-do"><div>
                      @if (canChange) {
                        @if (!v.busyLoadId && !v.inMaintenance) { <a routerLink="/cargo/load" [queryParams]="{ vehicle: v.vehicleId }" [attr.aria-label]="'Load ' + v.plate"><sg-icon name="truck" [size]="16" />Load</a> }
                        <button type="button" [attr.aria-label]="'Edit ' + v.plate" (click)="open(v)"><sg-icon name="edit" [size]="16" />Edit</button>
                      }
                    </div></td>
                  </tr>
                }
              </tbody>
            </table>
          } @else { <div class="empty">No vehicle matches this search. Check the number, or add it.</div> }
        </section>
      }
    </main>
    @if (form(); as f) { <cg-vehicle [vehicle]="f.vehicle" (saved)="saved()" (closed)="form.set(null)" /> }`,
  styles: [`
    .first { align-self: center; width: 100%; max-width: 560px; margin-top: 40px; padding: 40px 28px; border-radius: 16px; display: flex; flex-direction: column; align-items: flex-start; gap: 20px; }
    .mark { width: 56px; height: 56px; border-radius: 50%; background: var(--sg-primary-tint); color: var(--sg-primary); display: flex; align-items: center; justify-content: center; }
    .first h2 { font-size: 26px; letter-spacing: -0.01em; line-height: 1.2; } .first p { margin: 6px 0 0; font-size: 15px; color: var(--sg-muted); } .first .btn { height: 50px; padding: 0 24px; font-size: 15px; }
    .search { width: 100%; max-width: 420px; height: 44px; } .search input { font-size: 14px; }
    .list { overflow-x: auto; } .tbl { min-width: 900px; } .w1 { width: 18%; } .w3 { width: 22%; } .w4 { width: 29%; }
    th, td { padding: 14px 16px !important; font-size: 14px !important; } thead th { padding: 10px 16px !important; font-size: 12px !important; text-transform: none; letter-spacing: 0; }
    tbody th { text-transform: none; letter-spacing: 0; background: transparent; border-bottom: 1px solid var(--sg-line-3); font-weight: 400; color: var(--sg-ink); }
    tbody tr:last-child > * { border-bottom: 0; }
    .plate { font-size: 16px; font-weight: 700; } .b { font-weight: 600; } .s { margin-top: 2px; font-size: 13px; color: var(--sg-muted); overflow-wrap: anywhere; } .phone { display: none; }
    .info { background: #DBEAFE; color: #1E40AF; }
    .hide { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
    .c-do div { display: flex; justify-content: flex-end; gap: 6px; }
    .c-do a, .c-do button { min-height: 44px; padding: 0 10px; border: 0; background: transparent; color: var(--sg-primary); font: inherit; font-size: 14px; font-weight: 600; text-decoration: none; display: inline-flex; align-items: center; gap: 8px; cursor: pointer; }
    .c-do a:hover, .c-do button:hover { color: var(--sg-primary-dark); text-decoration: underline; }
    .empty p { margin: 0 0 12px; }
    @media (max-width: 720px) {
      .first { margin-top: 24px; padding: 32px 26px; }
      .search { max-width: none; } .search.few { display: none; }
      .list { overflow: visible; border: 0; background: transparent; } .list > .empty { background: var(--sg-surface); border: 1px solid var(--sg-line); border-radius: 14px; }
      .tbl, tbody { display: block; min-width: 0; } thead { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
      tbody { display: flex; flex-direction: column; gap: 12px; }
      tr { display: grid; grid-template-columns: 1fr auto; padding: 14px 16px 6px; border: 1px solid var(--sg-line); border-radius: 14px; background: var(--sg-surface); }
      tbody th, td { display: block; padding: 0 !important; border: 0 !important; background: transparent !important; }
      .wide { display: none; } .phone { display: inline; } .plate { font-size: 18px; }
      /* The state sits beside the number, its line under the weight: the cell itself takes no box of its own. */
      .c-now { display: contents; } .c-now .pill { grid-area: 1 / 2; place-self: center end; } .c-now .s { grid-area: 3 / 1 / auto / -1; margin: 2px 0 10px; font-size: 14px; }
      .c-plate { grid-area: 1 / 1; } .c-carry { grid-area: 2 / 1 / auto / -1; margin-top: 8px; color: var(--sg-muted); } .c-carry .b { font-weight: 400; }
      .c-driver { grid-area: 4 / 1; padding: 8px 0 !important; border-top: 1px solid var(--sg-line) !important; display: flex; align-items: center; } .c-do { grid-area: 4 / 2; border-top: 1px solid var(--sg-line) !important; padding: 4px 0 !important; }
      .c-do sg-icon { display: none; }
    }
  `],
})
export class VehicleListPage {
  private readonly api = inject(CargoApi);
  private readonly destroy = inject(DestroyRef);
  readonly canChange = inject(AuthService).hasPermission(CARGO_PERMISSIONS.loads);
  readonly kg = kg; readonly lastTrip = lastTrip; readonly busyTrip = busyTrip;

  readonly vehicles = signal<CargoVehicle[] | null>(null);
  readonly error = signal<string | null>(null);
  readonly text = signal('');
  /** The open form: a new vehicle, or the one being changed. */
  readonly form = signal<{ vehicle: CargoVehicle | null } | null>(null);
  readonly shown = computed(() => (this.vehicles() ?? []).filter((v) => vehicleMatches(v, this.text())));
  readonly sub = computed(() => {
    const list = this.vehicles();
    if (!list) return ' ';
    return !list.length ? 'No vehicles yet' : `${list.length === 1 ? '1 vehicle' : `${list.length} vehicles`}, ${list.filter((v) => !v.busyLoadId && !v.inMaintenance).length} free now`;
  });

  constructor() {
    onlyWhen(cargoProducts().ownVehicles);
    this.load();
  }

  load(): void {
    this.error.set(null);
    this.api.vehicles().pipe(takeUntilDestroyed(this.destroy)).subscribe({
      next: (list) => this.vehicles.set(list),
      error: (e) => this.error.set(apiErrorMessage(e, 'The vehicles could not be loaded.')),
    });
  }
  now(v: CargoVehicle): { label: string; cls: string } {
    return v.busyLoadId ? { label: 'On the way', cls: 'ok' } : v.inMaintenance ? { label: 'In maintenance', cls: 'warn' } : { label: 'Free', cls: 'info' };
  }
  open(vehicle: CargoVehicle | null): void { this.form.set({ vehicle }); }
  saved(): void { this.form.set(null); this.text.set(''); this.load(); }
}
