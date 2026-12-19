import { ChangeDetectionStrategy, Component, HostListener, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { FleetApi } from '../core/fleet-api.service';
import { CreateVehicleData, FormChoices, FreeTracker, VehicleDetail } from '../core/models';
import { ToastService } from '../core/toast.service';
import { TRACKER_CATALOG } from '../core/tracker-catalog';

export const VEHICLE_TYPES = ['Car', 'Van', 'Bus', 'Truck', 'Pickup', 'Motorbike'];
/** Only what the ERP's FuelType can store — "Hybrid"/"Electric" used to be saved as Petrol. */
export const VEHICLE_FUELS = ['Petrol', 'Diesel', 'CNG'];
export const MIN_VEHICLE_YEAR = 1980;

/** ERP VehicleStatus values a person may set (On trip and Draft are set by the system). */
export const SETTABLE_VEHICLE_STATUSES: { value: number; label: string }[] = [
  { value: 1, label: 'Available' },
  { value: 3, label: 'Maintenance' },
  { value: 4, label: 'Retired' },
];

/** Field problems for the vehicle form; empty when it can be saved. */
export function vehicleFormProblems(m: CreateVehicleData, opts: { edit: boolean; maxYear: number }): string[] {
  const p: string[] = [];
  if (!m.registrationNo?.trim()) p.push('Registration / plate is required.');
  if (m.year != null && (!Number.isInteger(Number(m.year)) || m.year < MIN_VEHICLE_YEAR || m.year > opts.maxYear)) p.push(`Year must be between ${MIN_VEHICLE_YEAR} and ${opts.maxYear}.`);
  if (m.seats != null && (!Number.isInteger(Number(m.seats)) || m.seats < 1 || m.seats > 100)) p.push('Seats must be a whole number from 1 to 100.');
  if (m.currentMileage != null && m.currentMileage < 0) p.push('Odometer cannot be negative.');
  if (m.fuelAverage != null && m.fuelAverage < 0) p.push('Fuel average cannot be negative.');
  if (m.purchasePrice != null && m.purchasePrice < 0) p.push('Purchase price cannot be negative.');
  // A new tracker is typed only when none is linked and none was picked from GPS → Devices.
  if (!m.trackerLinked && !m.existingDeviceId) {
    if (m.imei && !/^\d{6,17}$/.test(m.imei.trim())) p.push('IMEI must be digits only (usually 15).');
    if (m.sim && !/^\+?[0-9][0-9\s-]{6,19}$/.test(m.sim.trim())) p.push('SIM number must be a phone number.');
  }
  if (!opts.edit) {
    if (!m.fuelType) p.push('Pick a fuel type.');
    if (m.serviceIntervalKm != null && (m.serviceIntervalKm < 0 || m.serviceIntervalKm > 100_000)) p.push('Service interval must be 0–100,000 km.');
  }
  return p;
}

/** "+ Add vehicle" and profile "Edit" share this drawer. It covers every field the old vehicle form had. */
@Component({
  selector: 'sg-vehicle-form-drawer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule],
  template: `
    <div class="scrim" (click)="closed.emit()"></div>
    <section class="drawer narrow" role="dialog" aria-modal="true" [attr.aria-label]="edit() ? 'Edit vehicle' : 'Add vehicle'">
      <div class="d-head">
        <div class="spacer"><div class="muted" style="font-size:12px">Vehicles</div><h2 style="margin:2px 0 0;font-size:20px">{{ edit() ? 'Edit ' + edit()!.live.plate : 'Add vehicle' }}</h2></div>
        <button type="button" class="close-x" aria-label="Close" (click)="closed.emit()">×</button>
      </div>
      @if (loading()) {
        <div class="d-body form"><p class="muted">Loading the vehicle…</p></div>
      } @else {
      <form class="d-body form" (ngSubmit)="save()" id="vehicleForm" novalidate>
        <div class="eyebrow">Vehicle</div>
        <div class="grid">
          <label class="field">Registration / plate *<input name="plate" required maxlength="20" [(ngModel)]="m.registrationNo" placeholder="e.g. LEB-8825" /></label>
          <label class="field">Vehicle name<input name="vname" maxlength="100" [(ngModel)]="m.name" placeholder="Make and model if empty" /></label>
          <label class="field">Vehicle code<input name="code" maxlength="40" [(ngModel)]="m.vehicleCode" placeholder="Auto if empty" /></label>
          <label class="field">Make<input name="make" [(ngModel)]="m.make" placeholder="Toyota" /></label>
          <label class="field">Model<input name="model" [(ngModel)]="m.model" placeholder="Corolla" /></label>
          <label class="field">Year<input name="year" type="number" [min]="minYear" [max]="maxYear" step="1" [(ngModel)]="m.year" /></label>
          <label class="field">Color<input name="color" [(ngModel)]="m.color" /></label>
          <label class="field">Type<select name="type" [(ngModel)]="m.vehicleType"><option [ngValue]="null">Not set</option>@for (t of types(); track t) { <option [ngValue]="t">{{ t }}</option> }</select></label>
          <label class="field">Fuel *<select name="fuel" required [(ngModel)]="m.fuelType">@if (!m.fuelType) { <option [ngValue]="null">{{ edit() ? 'Keep current' : 'Pick one' }}</option> }@for (f of fuels; track f) { <option [ngValue]="f">{{ f }}</option> }</select></label>
          <label class="field">Seats<input name="seats" type="number" min="1" max="100" step="1" [(ngModel)]="m.seats" /></label>
          @if (edit()) {
            <label class="field">Status<select name="status" [(ngModel)]="m.status">
              @for (s of statuses(); track s.value) { <option [ngValue]="s.value">{{ s.label }}</option> }
            </select></label>
          }
        </div>

        <div class="eyebrow">Identity</div>
        <div class="grid">
          <label class="field">VIN<input name="vin" maxlength="17" [(ngModel)]="m.vin" /></label>
          <label class="field">Chassis no.<input name="chassis" maxlength="50" [(ngModel)]="m.chassisNo" /></label>
          <label class="field">Engine no.<input name="engine" maxlength="50" [(ngModel)]="m.engineNo" /></label>
        </div>

        <div class="eyebrow">Usage</div>
        <div class="grid">
          <label class="field">Odometer (km)<input name="odo" type="number" min="0" [(ngModel)]="m.currentMileage" />
            <span class="muted" style="font-size:12px">Goes up by itself with the tracker's distance.</span></label>
          <label class="field">Fuel average (km/l)<input name="avg" type="number" min="0" step="0.1" [(ngModel)]="m.fuelAverage" /></label>
        </div>

        <div class="eyebrow">Expiry dates</div>
        <div class="grid">
          <label class="field">Insurance expires<input name="ins" type="date" [(ngModel)]="m.insuranceExpiryDate" /></label>
          <label class="field">Registration expires<input name="regx" type="date" [(ngModel)]="m.registrationExpiryDate" /></label>
          <label class="field">Road tax expires<input name="taxx" type="date" [(ngModel)]="m.roadTaxExpiryDate" /></label>
          <label class="field">Fitness expires<input name="fitx" type="date" [(ngModel)]="m.fitnessExpiryDate" /></label>
        </div>

        <div class="eyebrow">Purchase</div>
        <div class="grid">
          <label class="field">Purchase date<input name="pdate" type="date" [(ngModel)]="m.purchaseDate" /></label>
          <label class="field">Currency<select name="cur" [(ngModel)]="m.purchaseCurrencyCode">
            <option [ngValue]="null">Not set</option>
            @for (c of choices().currencies; track c.code) { <option [ngValue]="c.code">{{ c.code }} — {{ c.name }}</option> }
          </select></label>
          <label class="field">Purchase price<input name="price" type="number" min="0" step="0.01" [(ngModel)]="m.purchasePrice" [disabled]="!m.purchaseCurrencyCode" /></label>
        </div>

        <div class="eyebrow">Organisation</div>
        <div class="grid">
          <label class="field">Branch<select name="branch" [(ngModel)]="m.branchId">
            <option [ngValue]="null">Not set</option>
            @for (b of choices().branches; track b.id) { <option [ngValue]="b.id">{{ b.name }}</option> }
          </select></label>
          <label class="field">Department<select name="dept" [(ngModel)]="m.fleetGroupId">
            <option [ngValue]="null">Not set</option>
            @for (d of departmentsFor(m.branchId); track d.id) { <option [ngValue]="d.id">{{ d.name }}</option> }
          </select></label>
        </div>

        <div class="eyebrow">Tracker</div>
        <div class="grid">
          @if (!m.trackerLinked && freeTrackers().length) {
            <label class="field">Existing tracker<select name="existing" [(ngModel)]="m.existingDeviceId">
              <option [ngValue]="null">None, register a new one</option>
              @for (t of freeTrackers(); track t.id) { <option [ngValue]="t.id">{{ t.label }}</option> }
            </select></label>
          }
          <label class="field">IMEI<input name="imei" inputmode="numeric" maxlength="17" [(ngModel)]="m.imei" placeholder="15 digits" [disabled]="newTrackerLocked()" /></label>
          <label class="field">SIM number<input name="sim" inputmode="tel" [(ngModel)]="m.sim" [disabled]="newTrackerLocked()" /></label>
          <label class="field">Device model<select name="dev" [(ngModel)]="m.deviceModel" [disabled]="newTrackerLocked()">
            @for (d of devices; track d.key) { <option [ngValue]="d.label">{{ d.label }}</option> }
          </select></label>
          @if (!m.trackerLinked) {
            <label class="field">Device name<input name="devname" maxlength="100" [(ngModel)]="m.deviceName" [disabled]="newTrackerLocked()" placeholder="The plate if empty" /></label>
          }
          @if (!edit()) {
            <label class="field">Service interval (km)<input name="svc" type="number" min="0" step="500" [(ngModel)]="m.serviceIntervalKm" placeholder="10000" /></label>
          }
        </div>
        <p class="muted" style="margin:0;font-size:12px">
          @if (m.trackerLinked) { A tracker is linked. Change it in GPS → Devices. }
          @else if (m.existingDeviceId) { The chosen tracker is linked to this vehicle when you save. }
          @else if (edit()) { An IMEI registers the tracker and links it to this vehicle when you save. }
          @else { An IMEI registers the tracker and links it when you save. Without a tracker the vehicle stays a <b>draft</b> and can't be assigned. }
        </p>
        @if (tried() && problems().length) {
          <ul class="problems" role="alert">@for (p of problems(); track p) { <li>{{ p }}</li> }</ul>
        }
      </form>
      }
      <div class="d-foot">
        <button type="button" class="btn" (click)="closed.emit()">Cancel</button>
        <span class="spacer"></span>
        <button type="submit" form="vehicleForm" class="btn primary" [disabled]="loading() || saving() || !m.registrationNo.trim()">{{ saving() ? 'Saving…' : edit() ? 'Save changes' : 'Save vehicle' }}</button>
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
  readonly devices = TRACKER_CATALOG;
  readonly minYear = MIN_VEHICLE_YEAR;
  readonly maxYear = new Date().getFullYear() + 1;
  types = signal<string[]>(VEHICLE_TYPES);
  saving = signal(false);
  loading = signal(false);
  tried = signal(false);
  problems = signal<string[]>([]);
  choices = signal<FormChoices>({ branches: [], departments: [], currencies: [] });
  freeTrackers = signal<FreeTracker[]>([]);
  private currentStatus = signal<number | null>(null);
  /** The settable statuses, plus the current one when the system set it (On trip, Draft). */
  statuses = computed(() => {
    const cur = this.currentStatus();
    const extra = cur === 2 ? [{ value: 2, label: 'On trip' }] : cur === 5 ? [{ value: 5, label: 'Draft' }] : [];
    return [...SETTABLE_VEHICLE_STATUSES, ...extra];
  });
  m: CreateVehicleData = {
    registrationNo: '', fuelType: 'Petrol', deviceModel: TRACKER_CATALOG[0].label, serviceIntervalKm: 10000,
    vehicleType: null, branchId: null, fleetGroupId: null, purchaseCurrencyCode: null, existingDeviceId: null,
  };

  ngOnInit(): void {
    this.api.formChoices().subscribe((c) => this.choices.set(c));
    const e = this.edit();
    // Types this fleet already uses (e.g. "MOTOR CAR") stay pickable, and so does the vehicle's own.
    this.api.vehicleTypes().subscribe((t) => this.types.set(uniq([...VEHICLE_TYPES, ...t, ...(e?.live.vehicleType ? [e.live.vehicleType] : [])])));
    if (e) {
      this.loading.set(true);
      this.api.vehicleForm(e.live.id).subscribe({
        next: (f) => {
          this.m = { ...f, fuelType: VEHICLE_FUELS.includes(f.fuelType ?? '') ? f.fuelType : null, deviceModel: f.deviceModel ?? TRACKER_CATALOG[0].label };
          this.currentStatus.set(f.status ?? null); this.loading.set(false);
          if (!f.trackerLinked) this.loadFreeTrackers();
        },
        error: () => { this.loading.set(false); this.closed.emit(); },
      });
    } else {
      this.loadFreeTrackers();
    }
  }

  private loadFreeTrackers(): void { this.api.freeTrackers().subscribe((t) => this.freeTrackers.set(t)); }

  /** The new-tracker fields are read-only once a tracker is linked or an existing one is chosen. */
  newTrackerLocked(): boolean { return !!this.m.trackerLinked || !!this.m.existingDeviceId; }

  departmentsFor(branchId?: number | null) {
    const all = this.choices().departments;
    return branchId ? all.filter((d) => !d.branchId || d.branchId === branchId) : all;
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
        const draft = !e && !clean.imei?.trim() && !clean.existingDeviceId;
        this.toast.show(e ? 'Vehicle updated' : `${clean.registrationNo.trim().toUpperCase()} added${draft ? ' as a draft' : ''}`);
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
