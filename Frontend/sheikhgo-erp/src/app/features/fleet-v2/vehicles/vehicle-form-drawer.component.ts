import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, HostListener, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { apiErrorMessage } from '../../../core/utils/api-error.util';
import { normalizePlateNumber } from '../../../core/utils/plate-number.util';
import { FleetApi, defaultVehicleName } from '../core/fleet-api.service';
import { CreateVehicleData, FormChoices, FreeTracker, VehicleDetail } from '../core/models';
import { ToastService } from '../core/toast.service';
import { TRACKER_CATALOG } from '../core/tracker-catalog';

export const VEHICLE_TYPES = ['Car', 'Van', 'Bus', 'Truck', 'Pickup', 'Motorbike'];
/** Only what the ERP's FuelType can store — "Hybrid"/"Electric" used to be saved as Petrol. */
export const VEHICLE_FUELS = ['Petrol', 'Diesel', 'CNG'];
/** The API's VehicleYearRule: 1950 up to next year. */
export const MIN_VEHICLE_YEAR = 1950;

/** ERP VehicleStatus values a person may set (On trip and Draft are set by the system). */
export const SETTABLE_VEHICLE_STATUSES: { value: number; label: string }[] = [
  { value: 1, label: 'Available' },
  { value: 3, label: 'Maintenance' },
  { value: 4, label: 'Retired' },
];

/**
 * Longest value per field. The same numbers as the API (VehicleFieldLimits in the backend's VehicleFieldRules.cs,
 * and the tracker validators for the device name and IMEI), which are at or below the database columns.
 * The form shows the problem on the field; the API is still what decides.
 */
export const VEHICLE_LIMITS = {
  // VEH-05: a modern VIN is exactly 17 characters. Non-standard / local chassis numbers belong
  // in the separate "Chassis no." field, which keeps its wider 80-character limit.
  plate: 20, name: 100, code: 40, make: 100, model: 100, color: 40, vin: 17, chassis: 80, engine: 80,
  deviceName: 100, imei: 15, sim: 21,
} as const;

/** The 17-character VIN alphabet: A–Z and 0–9 minus I, O and Q (ISO 3779). */
const VIN_ALPHABET = /^[A-HJ-NPR-Z0-9]{17}$/i;
/** The odometer column is DECIMAL(12,2). */
export const MAX_ODOMETER_KM = 9_999_999_999.99;
export const MAX_SERVICE_INTERVAL_KM = 100_000;
/** The API's VehicleFieldLimits.MaxPayloadKg. */
export const MAX_PAYLOAD_KG = 200_000;

/** The form's inputs that have a rule, by their `name`, in the order they appear. */
export type VehicleField =
  | 'plate' | 'vname' | 'code' | 'make' | 'model' | 'year' | 'color' | 'fuel' | 'seats'
  | 'vin' | 'chassis' | 'engine' | 'odo' | 'avg' | 'payload' | 'price' | 'imei' | 'sim' | 'devname' | 'svc';
export type VehicleFieldErrors = Partial<Record<VehicleField, string>>;

const MARKUP_OR_CONTROL = /[<>\p{Cc}]/u;
const IDENTITY_NUMBER = /^[\p{L}\p{N} \-/.]*$/u;

/** The API's VehicleDescriptiveTextRules: words, not a run of digits. */
export function isDescriptiveText(value: string): boolean {
  const text = value.trim();
  if (!text) return true;
  const letters = (text.match(/\p{L}/gu) ?? []).length;
  const digits = (text.match(/\p{Nd}/gu) ?? []).length;
  if (letters === 0 || digits > letters * 2) return false;
  return !(digits > 0 && letters < 2 && text.length > 4);
}

/** Free text: a size, and no < > or control characters (the API refuses them; screens still encode on output). */
function textProblem(label: string, value: string | null | undefined, max: number, checkChars = true): string | null {
  const v = value?.trim() ?? '';
  if (v.length > max) return `${label} must be ${max} characters or fewer.`;
  if (checkChars && MARKUP_OR_CONTROL.test(v)) return `${label} cannot contain < or > or control characters.`;
  return null;
}

/** The plate: required, sized as typed, and checked as it is stored (the API turns runs of spaces into one hyphen). */
function plateProblem(value: string | null | undefined, checkChars = true): string | null {
  const v = value?.trim() ?? '';
  if (!v) return 'Registration / plate is required.';
  if (v.length > VEHICLE_LIMITS.plate) return `Registration / plate must be ${VEHICLE_LIMITS.plate} characters or fewer.`;
  return textProblem('Registration / plate', normalizePlateNumber(v), VEHICLE_LIMITS.plate, checkChars);
}

/** VIN, chassis and engine numbers: no fixed length (older vehicles have no 17-character VIN), a narrow character set. */
function identityProblem(label: string, value: string | null | undefined, max: number, checkChars = true): string | null {
  const v = value?.trim() ?? '';
  if (v.length > max) return `${label} must be ${max} characters or fewer.`;
  if (checkChars && !IDENTITY_NUMBER.test(v)) return `${label} can only contain letters, digits, spaces and - / .`;
  return null;
}

/**
 * What is wrong with each field; empty when the form can be saved. Mirrors the API's validators.
 * `stored` is the vehicle as the edit form loaded it: like the API, the character rules (and the odometer floor)
 * only check a value the user changed, so a vehicle saved before those rules (an imported chassis number with '#',
 * a model with a pasted line break) can still be edited without retyping it. The sizes always apply.
 */
export function vehicleFieldErrors(m: CreateVehicleData, opts: { edit: boolean; maxYear: number; stored?: CreateVehicleData | null }): VehicleFieldErrors {
  const e: VehicleFieldErrors = {};
  const put = (field: VehicleField, problem: string | null | false | undefined) => { if (problem && !e[field]) e[field] = problem; };
  const whole = (n: number) => Number.isInteger(Number(n));
  const s = opts.stored;
  // The form sends the value trimmed; the API lets the stored value, as it is or trimmed, through.
  const changed = (value: string | null | undefined, before: string | null | undefined) => !s || (value ?? '').trim() !== (before ?? '').trim();
  // A new tracker is typed only when none is linked and none was picked from GPS → Devices.
  const typesTracker = !m.trackerLinked && !m.existingDeviceId;
  // The API takes a vehicle without a tracker as a draft, and only a draft may leave seats and fuel average empty.
  const complete = opts.edit || !!m.existingDeviceId || (typesTracker && !!m.imei?.trim());

  // A new vehicle left without a name is saved as "Make Model" (FleetApi.createVehicle): that has to fit as well.
  const builtName = !opts.edit && !m.name?.trim() ? defaultVehicleName(m) ?? '' : '';

  put('plate', plateProblem(m.registrationNo, !s || normalizePlateNumber(m.registrationNo) !== normalizePlateNumber(s.registrationNo)));
  put('vname', textProblem('Vehicle name', m.name, VEHICLE_LIMITS.name, changed(m.name, s?.name)) ?? (!isDescriptiveText(m.name ?? '') && 'Vehicle name must be words, not numbers only.'));
  put('vname', builtName.length > VEHICLE_LIMITS.name && `Make and model together are longer than ${VEHICLE_LIMITS.name} characters: type a shorter vehicle name.`);
  put('code', textProblem('Vehicle code', m.vehicleCode, VEHICLE_LIMITS.code, changed(m.vehicleCode, s?.vehicleCode)));
  put('make', textProblem('Make', m.make, VEHICLE_LIMITS.make, changed(m.make, s?.make)) ?? (!isDescriptiveText(m.make ?? '') && 'Make must be a manufacturer name.'));
  put('model', textProblem('Model', m.model, VEHICLE_LIMITS.model, changed(m.model, s?.model)) ?? (!isDescriptiveText(m.model ?? '') && 'Model must be a model name.'));
  put('year', m.year != null && (!whole(m.year) || m.year < MIN_VEHICLE_YEAR || m.year > opts.maxYear) && `Year must be between ${MIN_VEHICLE_YEAR} and ${opts.maxYear}.`);
  put('color', textProblem('Color', m.color, VEHICLE_LIMITS.color, changed(m.color, s?.color)) ?? (!isDescriptiveText(m.color ?? '') && 'Color must be a color name.'));
  if (!opts.edit) put('fuel', !m.fuelType && 'Pick a fuel type.');
  put('seats', m.seats != null
    ? (!whole(m.seats) || m.seats < 1 || m.seats > 100) && 'Seats must be a whole number from 1 to 100.'
    : complete && 'Seats is required (1 to 100).');
  // VEH-05: a typed VIN must be 17 characters in the ISO 3779 alphabet. Only checks a value
  // the user changed, so a pre-existing older vehicle stays editable without retyping its VIN.
  {
    const vinChanged = changed(m.vin, s?.vin);
    put('vin', identityProblem('VIN', m.vin, VEHICLE_LIMITS.vin, vinChanged));
    const vinValue = m.vin?.trim() ?? '';
    if (vinChanged && vinValue && !VIN_ALPHABET.test(vinValue)) {
      put('vin', 'VIN must be exactly 17 characters (A–Z and 0–9, no I, O or Q). Put non-standard or local chassis numbers in Chassis no. instead.');
    }
  }
  put('chassis', identityProblem('Chassis no.', m.chassisNo, VEHICLE_LIMITS.chassis, changed(m.chassisNo, s?.chassisNo)));
  put('engine', identityProblem('Engine no.', m.engineNo, VEHICLE_LIMITS.engine, changed(m.engineNo, s?.engineNo)));
  const odometerKept = !!s && m.currentMileage === s.currentMileage;
  put('odo', m.currentMileage != null && (m.currentMileage < 0 ? !odometerKept && 'Odometer cannot be negative.' : m.currentMileage > MAX_ODOMETER_KM && 'Odometer is too large.'));
  put('avg', m.fuelAverage != null
    ? (m.fuelAverage < 0 ? 'Fuel average cannot be negative.' : complete && m.fuelAverage === 0 && 'Fuel average must be more than 0.')
    : complete && 'Fuel average is required (km per litre).');
  put('payload', m.payloadKg != null && (m.payloadKg <= 0 || m.payloadKg > MAX_PAYLOAD_KG) && 'Payload must be more than 0 and at most 200,000 kg.');
  put('price', m.purchasePrice != null && m.purchasePrice < 0 && 'Purchase price cannot be negative.');
  if (typesTracker) {
    put('imei', !!m.imei && !/^\d{15}$/.test(m.imei.trim()) && 'IMEI must be exactly 15 digits.');
    put('sim', !!m.sim && !/^\+?[0-9][0-9\s-]{6,19}$/.test(m.sim.trim()) && 'SIM number must be a phone number.');
    put('devname', textProblem('Device name', m.deviceName, VEHICLE_LIMITS.deviceName));
  }
  if (!opts.edit) {
    put('svc', m.serviceIntervalKm != null && (m.serviceIntervalKm < 0 || m.serviceIntervalKm > MAX_SERVICE_INTERVAL_KM) && 'Service interval must be 0–100,000 km.');
  }
  return e;
}

/** Field problems for the vehicle form as a list; empty when it can be saved. */
export function vehicleFormProblems(m: CreateVehicleData, opts: { edit: boolean; maxYear: number }): string[] {
  return Object.values(vehicleFieldErrors(m, opts));
}

/** The field a refused save (409) is about, read from the API's message; null when it names none. */
export function conflictField(message: string): VehicleField | null {
  if (/registration/i.test(message)) return 'plate';
  if (/engine number/i.test(message)) return 'engine';
  if (/chassis number/i.test(message)) return 'chassis';
  return null;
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
      <form class="d-body form" (ngSubmit)="save()" (input)="recheck()" (change)="recheck()" (focusout)="visited($event)" id="vehicleForm" novalidate>
        <div class="eyebrow">Vehicle</div>
        <div class="grid">
          <label class="field">Registration / plate *<input name="plate" required [attr.maxlength]="limits.plate" [(ngModel)]="m.registrationNo" placeholder="e.g. LEB-8825" [attr.aria-invalid]="shown('plate') ? 'true' : null" [attr.aria-describedby]="shown('plate') ? 'vf-err-plate' : null" />@if (shown('plate'); as e) { <span class="err" id="vf-err-plate">{{ e }}</span> }</label>
          <label class="field">Vehicle name<input name="vname" [attr.maxlength]="limits.name" [(ngModel)]="m.name" placeholder="Make and model if empty" [attr.aria-invalid]="shown('vname') ? 'true' : null" [attr.aria-describedby]="shown('vname') ? 'vf-err-vname' : null" />@if (shown('vname'); as e) { <span class="err" id="vf-err-vname">{{ e }}</span> }</label>
          <label class="field">Vehicle code<input name="code" [attr.maxlength]="limits.code" [(ngModel)]="m.vehicleCode" placeholder="Auto if empty" [attr.aria-invalid]="shown('code') ? 'true' : null" [attr.aria-describedby]="shown('code') ? 'vf-err-code' : null" />@if (shown('code'); as e) { <span class="err" id="vf-err-code">{{ e }}</span> }</label>
          <label class="field">Make<input name="make" [attr.maxlength]="limits.make" [(ngModel)]="m.make" placeholder="Toyota" [attr.aria-invalid]="shown('make') ? 'true' : null" [attr.aria-describedby]="shown('make') ? 'vf-err-make' : null" />@if (shown('make'); as e) { <span class="err" id="vf-err-make">{{ e }}</span> }</label>
          <label class="field">Model<input name="model" [attr.maxlength]="limits.model" [(ngModel)]="m.model" placeholder="Corolla" [attr.aria-invalid]="shown('model') ? 'true' : null" [attr.aria-describedby]="shown('model') ? 'vf-err-model' : null" />@if (shown('model'); as e) { <span class="err" id="vf-err-model">{{ e }}</span> }</label>
          <label class="field">Year<input name="year" type="number" inputmode="numeric" [min]="minYear" [max]="maxYear" step="1" [(ngModel)]="m.year" [attr.aria-invalid]="shown('year') ? 'true' : null" [attr.aria-describedby]="shown('year') ? 'vf-err-year' : null" />@if (shown('year'); as e) { <span class="err" id="vf-err-year">{{ e }}</span> }</label>
          <label class="field">Color<input name="color" [attr.maxlength]="limits.color" [(ngModel)]="m.color" [attr.aria-invalid]="shown('color') ? 'true' : null" [attr.aria-describedby]="shown('color') ? 'vf-err-color' : null" />@if (shown('color'); as e) { <span class="err" id="vf-err-color">{{ e }}</span> }</label>
          <label class="field">Type<select name="type" [(ngModel)]="m.vehicleType"><option [ngValue]="null">Not set</option>@for (t of types(); track t) { <option [ngValue]="t">{{ t }}</option> }</select></label>
          <label class="field">Fuel *<select name="fuel" required [(ngModel)]="m.fuelType" [attr.aria-invalid]="shown('fuel') ? 'true' : null" [attr.aria-describedby]="shown('fuel') ? 'vf-err-fuel' : null">@if (!m.fuelType) { <option [ngValue]="null">{{ edit() ? 'Keep current' : 'Pick one' }}</option> }@for (f of fuels; track f) { <option [ngValue]="f">{{ f }}</option> }</select>@if (shown('fuel'); as e) { <span class="err" id="vf-err-fuel">{{ e }}</span> }</label>
          <label class="field">Seats<input name="seats" type="number" inputmode="numeric" min="1" max="100" step="1" [(ngModel)]="m.seats" [attr.aria-invalid]="shown('seats') ? 'true' : null" [attr.aria-describedby]="shown('seats') ? 'vf-err-seats' : null" />@if (shown('seats'); as e) { <span class="err" id="vf-err-seats">{{ e }}</span> }</label>
          @if (edit()) {
            <label class="field">Status<select name="status" [(ngModel)]="m.status">
              @for (s of statuses(); track s.value) { <option [ngValue]="s.value">{{ s.label }}</option> }
            </select></label>
          }
        </div>

        <div class="eyebrow">Identity</div>
        <div class="grid">
          <label class="field">VIN<input name="vin" [attr.maxlength]="limits.vin" [(ngModel)]="m.vin" [attr.aria-invalid]="shown('vin') ? 'true' : null" [attr.aria-describedby]="shown('vin') ? 'vf-err-vin' : null" />@if (shown('vin'); as e) { <span class="err" id="vf-err-vin">{{ e }}</span> }</label>
          <label class="field">Chassis no.<input name="chassis" [attr.maxlength]="limits.chassis" [(ngModel)]="m.chassisNo" [attr.aria-invalid]="shown('chassis') ? 'true' : null" [attr.aria-describedby]="shown('chassis') ? 'vf-err-chassis' : null" />@if (shown('chassis'); as e) { <span class="err" id="vf-err-chassis">{{ e }}</span> }</label>
          <label class="field">Engine no.<input name="engine" [attr.maxlength]="limits.engine" [(ngModel)]="m.engineNo" [attr.aria-invalid]="shown('engine') ? 'true' : null" [attr.aria-describedby]="shown('engine') ? 'vf-err-engine' : null" />@if (shown('engine'); as e) { <span class="err" id="vf-err-engine">{{ e }}</span> }</label>
        </div>

        <div class="eyebrow">Usage</div>
        <div class="grid">
          <label class="field">Odometer (km)<input name="odo" type="number" inputmode="decimal" min="0" [max]="maxOdometer" step="any" [(ngModel)]="m.currentMileage" [attr.aria-invalid]="shown('odo') ? 'true' : null" [attr.aria-describedby]="shown('odo') ? 'vf-err-odo' : null" />
            @if (shown('odo'); as e) { <span class="err" id="vf-err-odo">{{ e }}</span> }
            <span class="muted" style="font-size:12px">Goes up by itself with the tracker's distance.</span></label>
          <label class="field">Fuel average (km/l)<input name="avg" type="number" inputmode="decimal" min="0" step="0.1" [(ngModel)]="m.fuelAverage" [attr.aria-invalid]="shown('avg') ? 'true' : null" [attr.aria-describedby]="shown('avg') ? 'vf-err-avg' : null" />@if (shown('avg'); as e) { <span class="err" id="vf-err-avg">{{ e }}</span> }</label>
          <label class="field">Payload (kg)<input name="payload" type="number" inputmode="decimal" min="0" [max]="maxPayload" step="any" [(ngModel)]="m.payloadKg" [attr.aria-invalid]="shown('payload') ? 'true' : null" [attr.aria-describedby]="shown('payload') ? 'vf-err-payload' : null" />
            @if (shown('payload'); as e) { <span class="err" id="vf-err-payload">{{ e }}</span> }
            <span class="muted" style="font-size:12px">Most weight it may carry. Used when loading cargo.</span></label>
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
          <label class="field">Purchase price<input name="price" type="number" inputmode="decimal" min="0" step="0.01" [(ngModel)]="m.purchasePrice" [disabled]="!m.purchaseCurrencyCode" [attr.aria-invalid]="shown('price') ? 'true' : null" [attr.aria-describedby]="shown('price') ? 'vf-err-price' : null" />@if (shown('price'); as e) { <span class="err" id="vf-err-price">{{ e }}</span> }</label>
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
          <label class="field">IMEI<input name="imei" inputmode="numeric" pattern="[0-9]{15}" [attr.maxlength]="limits.imei" [(ngModel)]="m.imei" placeholder="15 digits" [disabled]="newTrackerLocked()" [attr.aria-invalid]="shown('imei') ? 'true' : null" [attr.aria-describedby]="shown('imei') ? 'vf-err-imei' : null" />@if (shown('imei'); as e) { <span class="err" id="vf-err-imei">{{ e }}</span> }</label>
          <label class="field">SIM number<input name="sim" type="tel" inputmode="tel" [attr.maxlength]="limits.sim" [(ngModel)]="m.sim" [disabled]="newTrackerLocked()" [attr.aria-invalid]="shown('sim') ? 'true' : null" [attr.aria-describedby]="shown('sim') ? 'vf-err-sim' : null" />@if (shown('sim'); as e) { <span class="err" id="vf-err-sim">{{ e }}</span> }</label>
          <label class="field">Device model<select name="dev" [(ngModel)]="m.deviceModel" [disabled]="newTrackerLocked()">
            @for (d of devices; track d.key) { <option [ngValue]="d.label">{{ d.label }}</option> }
          </select></label>
          @if (!m.trackerLinked) {
            <label class="field">Device name<input name="devname" [attr.maxlength]="limits.deviceName" [(ngModel)]="m.deviceName" [disabled]="newTrackerLocked()" placeholder="The plate if empty" [attr.aria-invalid]="shown('devname') ? 'true' : null" [attr.aria-describedby]="shown('devname') ? 'vf-err-devname' : null" />@if (shown('devname'); as e) { <span class="err" id="vf-err-devname">{{ e }}</span> }</label>
          }
          @if (!edit()) {
            <label class="field">Service interval (km)<input name="svc" type="number" inputmode="numeric" min="0" [max]="maxServiceInterval" step="500" [(ngModel)]="m.serviceIntervalKm" placeholder="10000" [attr.aria-invalid]="shown('svc') ? 'true' : null" [attr.aria-describedby]="shown('svc') ? 'vf-err-svc' : null" />@if (shown('svc'); as e) { <span class="err" id="vf-err-svc">{{ e }}</span> }</label>
          }
        </div>
        <p class="muted" style="margin:0;font-size:12px">
          @if (m.trackerLinked) { A tracker is linked. Change it in GPS → Devices. }
          @else if (m.existingDeviceId) { The chosen tracker is linked to this vehicle when you save. }
          @else if (edit()) { An IMEI registers the tracker and links it to this vehicle when you save. }
          @else { An IMEI registers the tracker and links it when you save. Without a tracker the vehicle stays a <b>draft</b> and can't be assigned. }
        </p>
      </form>
      }
      <div class="d-foot">
        <button type="button" class="btn" (click)="closed.emit()">Cancel</button>
        <span class="spacer problems" role="alert">@if (tried() && problemCount() > 0) { {{ problemCount() === 1 ? 'Fix the field marked in red.' : 'Fix the ' + problemCount() + ' fields marked in red.' }} }</span>
        <button type="submit" form="vehicleForm" class="btn primary" [disabled]="loading() || saving()" [attr.aria-busy]="saving() ? 'true' : null">{{ saving() ? 'Saving…' : edit() ? 'Save changes' : 'Save vehicle' }}</button>
      </div>
    </section>`,
  styles: ['.form{padding:20px 24px;display:flex;flex-direction:column;gap:14px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px}.problems{color:var(--bad-fg);font-size:13px;font-weight:600;text-align:right}input[aria-invalid=true],select[aria-invalid=true]{border-color:var(--bad-fg)}'],
})
export class VehicleFormDrawerComponent implements OnInit {
  private api = inject(FleetApi);
  private toast = inject(ToastService);
  private host: ElementRef<HTMLElement> = inject(ElementRef);
  edit = input<VehicleDetail | null>(null);
  closed = output<void>();
  saved = output<number>();

  readonly fuels = VEHICLE_FUELS;
  readonly devices = TRACKER_CATALOG;
  readonly minYear = MIN_VEHICLE_YEAR;
  readonly maxYear = new Date().getFullYear() + 1;
  readonly limits = VEHICLE_LIMITS;
  readonly maxOdometer = MAX_ODOMETER_KM;
  readonly maxPayload = MAX_PAYLOAD_KG;
  readonly maxServiceInterval = MAX_SERVICE_INTERVAL_KM;
  types = signal<string[]>(VEHICLE_TYPES);
  saving = signal(false);
  loading = signal(false);
  /** Save was pressed: from then on every field shows its problem. Before that, only the fields the user has left. */
  tried = signal(false);
  private left = signal<ReadonlySet<string>>(new Set());
  /** What the form's own rules say, kept current as the user edits. */
  private errors = signal<VehicleFieldErrors>({});
  /** What the API said about one field on the last save (a duplicate plate, engine or chassis number). */
  private refused = signal<VehicleFieldErrors>({});
  problemCount = computed(() => Object.keys(this.errors()).length);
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
  /** The vehicle as it was loaded for editing: a value still equal to it is not re-checked for characters. */
  private stored: CreateVehicleData | null = null;

  ngOnInit(): void {
    this.api.formChoices().subscribe((c) => this.choices.set(c));
    const e = this.edit();
    // Types this fleet already uses (e.g. "MOTOR CAR") stay pickable, and so does the vehicle's own.
    this.api.vehicleTypes().subscribe((t) => this.types.set(uniq([...VEHICLE_TYPES, ...t, ...(e?.live.vehicleType ? [e.live.vehicleType] : [])])));
    if (e) {
      this.loading.set(true);
      this.api.vehicleForm(e.live.id).subscribe({
        next: (f) => {
          this.stored = { ...f };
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

  /** The message under a field: after a Save attempt, or once the user has left that field. */
  shown(field: VehicleField): string | undefined {
    const own = this.tried() || this.left().has(field) ? this.errors()[field] : undefined;
    return own ?? this.refused()[field];
  }

  /** Re-reads the rules after an edit; what the API refused last time no longer applies to a changed form. */
  recheck(): void {
    this.errors.set(vehicleFieldErrors(this.cleaned(), { edit: !!this.edit(), maxYear: this.maxYear, stored: this.stored }));
    if (Object.keys(this.refused()).length) this.refused.set({});
  }

  visited(event: FocusEvent): void {
    const name = (event.target as HTMLInputElement | null)?.name;
    if (!name || this.left().has(name)) return;
    this.left.update((s) => new Set(s).add(name));
    this.recheck();
  }

  /** The form's values as they are saved: an emptied input is "not set". */
  private cleaned(): CreateVehicleData {
    return Object.fromEntries(Object.entries(this.m).map(([k, v]) => [k, v === '' ? null : v])) as unknown as CreateVehicleData;
  }

  /** Brings the field into view and puts the cursor in it. */
  private focusField(field: VehicleField): void {
    const el = this.host.nativeElement.querySelector<HTMLElement>(`[name="${field}"]`);
    el?.scrollIntoView?.({ block: 'center' });
    el?.focus({ preventScroll: true });
  }

  /** The new-tracker fields are read-only once a tracker is linked or an existing one is chosen. */
  newTrackerLocked(): boolean { return !!this.m.trackerLinked || !!this.m.existingDeviceId; }

  departmentsFor(branchId?: number | null) {
    const all = this.choices().departments;
    return branchId ? all.filter((d) => !d.branchId || d.branchId === branchId) : all;
  }

  @HostListener('document:keydown.escape') esc(): void { this.closed.emit(); }

  save(): void {
    // One save at a time: Enter in a field and a click on the button can arrive together.
    if (this.saving() || this.loading()) return;
    const e = this.edit();
    const clean = this.cleaned();
    const errors = vehicleFieldErrors(clean, { edit: !!e, maxYear: this.maxYear, stored: this.stored });
    this.tried.set(true);
    this.errors.set(errors);
    this.refused.set({});
    const first = Object.keys(errors)[0] as VehicleField | undefined;
    if (first) { this.focusField(first); return; }
    this.saving.set(true);
    const req: Observable<unknown> = e ? this.api.updateVehicle(e.live.id, clean) : this.api.createVehicle(clean);
    req.subscribe({
      next: (id: unknown) => {
        this.saving.set(false);
        const draft = !e && !clean.imei?.trim() && !clean.existingDeviceId;
        this.toast.show(e ? 'Vehicle updated' : `${clean.registrationNo.trim().toUpperCase()} added${draft ? ' as a draft' : ''}`);
        this.saved.emit(e ? e.live.id : (id as number));
      },
      error: (err: unknown) => {
        this.saving.set(false);
        // FleetApi already showed the API's message; a duplicate (409) is also put on the field it is about.
        if (!(err instanceof HttpErrorResponse) || err.status !== 409) return;
        const message = apiErrorMessage(err);
        const field = conflictField(message);
        if (!field) return;
        this.refused.set({ [field]: message });
        this.focusField(field);
      },
    });
  }
}

function uniq(list: string[]): string[] {
  const seen = new Set<string>();
  return list.filter((t) => { const k = t.trim().toLowerCase(); if (!k || seen.has(k)) return false; seen.add(k); return true; });
}
