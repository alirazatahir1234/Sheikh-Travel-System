import { ChangeDetectionStrategy, Component, HostListener, OnInit, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { TRACKER_CATALOG_OPTIONS } from '../../../modules/vehicles/vehicle-register-wizard/models/vehicle-wizard.model';
import { FleetApi } from '../core/fleet-api.service';
import { CreateVehicleData, VehicleDetail } from '../core/models';
import { ToastService } from '../core/toast.service';

export const VEHICLE_TYPES = ['Car', 'Van', 'Bus', 'Truck', 'Pickup', 'Motorbike'];
/** Only what the ERP's FuelType can store — "Hybrid"/"Electric" used to be saved as Petrol. */
export const VEHICLE_FUELS = ['Petrol', 'Diesel', 'CNG'];
export const MIN_VEHICLE_YEAR = 1980;

/** Field problems for the vehicle form; empty when it can be saved. */
export function vehicleFormProblems(m: CreateVehicleData, opts: { edit: boolean; maxYear: number }): string[] {
  const p: string[] = [];
  if (!m.registrationNo?.trim()) p.push('Registration / plate is required.');
  if (m.year != null && (!Number.isInteger(Number(m.year)) || m.year < MIN_VEHICLE_YEAR || m.year > opts.maxYear)) p.push(`Year must be between ${MIN_VEHICLE_YEAR} and ${opts.maxYear}.`);
  if (m.seats != null && (!Number.isInteger(Number(m.seats)) || m.seats < 1 || m.seats > 100)) p.push('Seats must be a whole number from 1 to 100.');
  if (!opts.edit) {
    if (!m.fuelType) p.push('Pick a fuel type.');
    if (m.imei && !/^\d{6,17}$/.test(m.imei.trim())) p.push('IMEI must be digits only (usually 15).');
    if (m.sim && !/^\+?[0-9][0-9\s-]{6,19}$/.test(m.sim.trim())) p.push('SIM number must be a phone number.');
    if (m.serviceIntervalKm != null && (m.serviceIntervalKm < 0 || m.serviceIntervalKm > 100_000)) p.push('Service interval must be 0–100,000 km.');
  }
  return p;
}

/** "+ Add vehicle" and profile "Edit" share this drawer. */
@Component({
  selector: 'sg-vehicle-form-drawer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink],
  template: `
    <div class="scrim" (click)="closed.emit()"></div>
    <section class="drawer narrow" role="dialog" aria-modal="true" [attr.aria-label]="edit() ? 'Edit vehicle' : 'Add vehicle'">
      <div class="d-head">
        <div class="spacer"><div class="muted" style="font-size:12px">Vehicles</div><h2 style="margin:2px 0 0;font-size:20px">{{ edit() ? 'Edit ' + edit()!.live.plate : 'Add vehicle' }}</h2></div>
        <button type="button" class="close-x" aria-label="Close" (click)="closed.emit()">×</button>
      </div>
      <form class="d-body form" (ngSubmit)="save()" id="vehicleForm" novalidate>
        <div class="eyebrow">Vehicle</div>
        <div class="grid">
          <label class="field">Registration / plate *<input name="plate" required maxlength="20" [(ngModel)]="m.registrationNo" placeholder="e.g. LEB-8825" /></label>
          <label class="field">Vehicle code<input name="code" maxlength="40" [(ngModel)]="m.vehicleCode" placeholder="Auto if empty" /></label>
          <label class="field">Make<input name="make" [(ngModel)]="m.make" placeholder="Toyota" /></label>
          <label class="field">Model<input name="model" [(ngModel)]="m.model" placeholder="Corolla" /></label>
          <label class="field">Year<input name="year" type="number" [min]="minYear" [max]="maxYear" step="1" [(ngModel)]="m.year" /></label>
          <label class="field">Color<input name="color" [(ngModel)]="m.color" /></label>
          <label class="field">Type<select name="type" [(ngModel)]="m.vehicleType"><option [ngValue]="null">Not set</option>@for (t of types(); track t) { <option [ngValue]="t">{{ t }}</option> }</select></label>
          <label class="field">Fuel *<select name="fuel" required [(ngModel)]="m.fuelType">@if (!m.fuelType) { <option [ngValue]="null">Keep current</option> }@for (f of fuels; track f) { <option [ngValue]="f">{{ f }}</option> }</select></label>
          <label class="field">Seats<input name="seats" type="number" min="1" max="100" step="1" [(ngModel)]="m.seats" /></label>
          <label class="field">VIN / chassis<input name="vin" maxlength="17" [(ngModel)]="m.vin" /></label>
        </div>
        <div class="eyebrow">Tracker</div>
        @if (edit(); as e) {
          <p class="muted" style="margin:0;font-size:13px">
            {{ e.tracker.imei ? 'IMEI ' + e.tracker.imei + (e.tracker.model ? ' · ' + e.tracker.model : '') + (e.tracker.sim ? ' · SIM ' + e.tracker.sim : '') : 'No tracker linked.' }}
            <a [routerLink]="['/vehicles', e.live.id]">Change the tracker in Vehicles (classic)</a>
          </p>
        } @else {
          <div class="grid">
            <label class="field">IMEI<input name="imei" inputmode="numeric" maxlength="17" [(ngModel)]="m.imei" placeholder="15 digits" /></label>
            <label class="field">SIM number<input name="sim" inputmode="tel" [(ngModel)]="m.sim" /></label>
            <label class="field">Device model<select name="dev" [(ngModel)]="m.deviceModel">@for (d of devices(); track d) { <option [ngValue]="d">{{ d }}</option> }</select></label>
            <label class="field">Service interval (km)<input name="svc" type="number" min="0" step="500" [(ngModel)]="m.serviceIntervalKm" placeholder="10000" /></label>
          </div>
          <p class="muted" style="margin:0;font-size:12px">Without an IMEI the vehicle stays a <b>draft</b> and can't be assigned.</p>
        }
        @if (tried() && problems().length) {
          <ul class="problems" role="alert">@for (p of problems(); track p) { <li>{{ p }}</li> }</ul>
        }
      </form>
      <div class="d-foot">
        <button type="button" class="btn" (click)="closed.emit()">Cancel</button>
        <span class="spacer"></span>
        <button type="submit" form="vehicleForm" class="btn primary" [disabled]="saving() || !m.registrationNo.trim()">{{ saving() ? 'Saving…' : edit() ? 'Save changes' : 'Save vehicle' }}</button>
      </div>
    </section>`,
  styles: ['.form{padding:20px 24px;display:flex;flex-direction:column;gap:14px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px}.problems{margin:0;padding-left:18px;color:var(--bad-fg);font-size:13px}'],
})
export class VehicleFormDrawerComponent implements OnInit {
  private api = inject(FleetApi);
  private toast = inject(ToastService);
  edit = input<VehicleDetail | null>(null);
  closed = output<void>();
  saved = output<number>();

  readonly fuels = VEHICLE_FUELS;
  readonly minYear = MIN_VEHICLE_YEAR;
  readonly maxYear = new Date().getFullYear() + 1;
  types = signal<string[]>(VEHICLE_TYPES);
  devices = signal<string[]>(TRACKER_CATALOG_OPTIONS.map((o) => o.label));
  saving = signal(false);
  tried = signal(false);
  problems = signal<string[]>([]);
  m: CreateVehicleData = { registrationNo: '', fuelType: 'Petrol', deviceModel: TRACKER_CATALOG_OPTIONS[0].label, serviceIntervalKm: 10000 };

  ngOnInit(): void {
    const e = this.edit();
    if (e) {
      this.m = {
        registrationNo: e.live.plate, vehicleCode: e.live.vehicleCode, vin: e.vin, make: e.make, model: e.modelName, year: e.live.year,
        color: e.color, vehicleType: e.live.vehicleType, fuelType: VEHICLE_FUELS.includes(e.fuelType ?? '') ? e.fuelType : null, seats: e.seats,
      };
    }
    // Types this fleet already uses (e.g. "MOTOR CAR") stay pickable, and so does the vehicle's own.
    this.api.vehicleTypes().subscribe((t) => this.types.set(uniq([...VEHICLE_TYPES, ...t, ...(e?.live.vehicleType ? [e.live.vehicleType] : [])])));
  }

  @HostListener('document:keydown.escape') esc(): void { this.closed.emit(); }

  save(): void {
    const e = this.edit();
    const clean = Object.fromEntries(Object.entries(this.m).map(([k, v]) => [k, v === '' ? null : v])) as unknown as CreateVehicleData;
    const problems = vehicleFormProblems(clean, { edit: !!e, maxYear: this.maxYear });
    this.tried.set(true);
    this.problems.set(problems);
    if (problems.length) return;
    this.saving.set(true);
    const req: Observable<unknown> = e ? this.api.updateVehicle(e.live.id, clean) : this.api.createVehicle(clean);
    req.subscribe({
      next: (id: unknown) => {
        this.saving.set(false);
        const draft = !e && !clean.imei;
        this.toast.show(e ? 'Vehicle updated' : `${clean.registrationNo.toUpperCase()} added${draft ? ' as a draft' : ''}`);
        this.saved.emit(e ? e.live.id : (id as number));
      },
      error: () => this.saving.set(false),
    });
  }
}

function uniq(list: string[]): string[] {
  const seen = new Set<string>();
  return list.filter((t) => { const k = t.trim().toLowerCase(); if (!k || seen.has(k)) return false; seen.add(k); return true; });
}
