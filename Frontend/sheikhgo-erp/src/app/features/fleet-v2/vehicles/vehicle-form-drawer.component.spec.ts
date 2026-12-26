import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { FleetApi, defaultVehicleName } from '../core/fleet-api.service';
import { CreateVehicleData, VehicleDetail } from '../core/models';
import { ToastService } from '../core/toast.service';
import { VEHICLE_LIMITS, VehicleFormDrawerComponent, conflictField, isDescriptiveText, vehicleFieldErrors } from './vehicle-form-drawer.component';

const STORED: CreateVehicleData = {
  registrationNo: 'LEB-8825', make: 'Toyota', model: 'Corolla', fuelType: 'Petrol', seats: 5, branchId: 1, fleetGroupId: 10,
  fuelAverage: 11, currentMileage: 50_000, chassisNo: 'CH-1', engineNo: 'EN-1', purchaseDate: '2024-03-01', purchasePrice: null,
  purchaseCurrencyCode: null, insuranceExpiryDate: '2027-01-31', status: 2, imei: '356000000000009', sim: null, deviceModel: 'Teltonika FMB920',
  trackerLinked: true,
};

describe('VehicleFormDrawerComponent (the fields the old vehicle form had)', () => {
  let api: jasmine.SpyObj<FleetApi>;

  beforeEach(() => {
    api = jasmine.createSpyObj<FleetApi>('FleetApi', ['formChoices', 'vehicleForm', 'createVehicle', 'updateVehicle', 'freeTrackers', 'vehicleTypes']);
    api.vehicleTypes.and.returnValue(of(['MOTOR CAR']));
    api.freeTrackers.and.returnValue(of([{ id: 12, label: 'FMB920 · 356000000000012' }]));
    api.formChoices.and.returnValue(of({
      branches: [{ id: 1, name: 'Pasrur' }, { id: 2, name: 'Sialkot' }],
      departments: [{ id: 10, name: 'Rental', branchId: 1 }, { id: 11, name: 'Transport', branchId: 2 }, { id: 12, name: 'Shared', branchId: null }],
      currencies: [{ code: 'PKR', name: 'Pakistani Rupee' }],
    }));
    TestBed.configureTestingModule({
      imports: [VehicleFormDrawerComponent],
      providers: [{ provide: FleetApi, useValue: api }, { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['show', 'error']) }],
    });
  });

  async function open(edit: Partial<VehicleDetail> | null) {
    const f = TestBed.createComponent(VehicleFormDrawerComponent);
    if (edit) f.componentRef.setInput('edit', edit as VehicleDetail);
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    return f;
  }

  it('edits the whole stored vehicle and saves it whole', async () => {
    api.vehicleForm.and.returnValue(of({ ...STORED }));
    api.updateVehicle.and.returnValue(of(undefined));
    const f = await open({ live: { id: 42, plate: 'LEB-8825' } } as Partial<VehicleDetail>);
    const c = f.componentInstance;

    expect(api.vehicleForm).toHaveBeenCalledWith(42);
    expect(c.m).toEqual(STORED);
    expect(c.statuses().map((s) => s.label)).toEqual(['Available', 'Maintenance', 'Retired', 'On trip']);

    c.m.fuelAverage = 12.5;
    c.save();

    expect(api.updateVehicle).toHaveBeenCalledWith(42, jasmine.objectContaining({
      fuelAverage: 12.5, currentMileage: 50_000, chassisNo: 'CH-1', insuranceExpiryDate: '2027-01-31', status: 2, fleetGroupId: 10,
    }));
  });

  it('offers the departments of the chosen branch, and those of no branch', async () => {
    const f = await open(null);
    expect(f.componentInstance.departmentsFor(1).map((d) => d.name)).toEqual(['Rental', 'Shared']);
    expect(f.componentInstance.departmentsFor(null).length).toBe(3);
  });

  it('offers the free trackers on a new vehicle and locks the IMEI once one is chosen', async () => {
    api.createVehicle.and.returnValue(of(50));
    const f = await open(null);
    const el: HTMLElement = f.nativeElement;
    const existing = el.querySelector('select[name=existing]') as HTMLSelectElement;
    expect(existing.options.length).toBe(2);

    existing.selectedIndex = 1;
    existing.dispatchEvent(new Event('change'));
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();

    expect(f.componentInstance.m.existingDeviceId).toBe(12);
    expect((el.querySelector('input[name=imei]') as HTMLInputElement).disabled).toBeTrue();
    f.componentInstance.m.registrationNo = 'LEA-9';
    f.componentInstance.m.roadTaxExpiryDate = '2027-06-30';
    // with a tracker the API saves a full vehicle, which needs seats and a fuel average
    f.componentInstance.m.seats = 5;
    f.componentInstance.m.fuelAverage = 11;
    f.componentInstance.save();
    expect(api.createVehicle).toHaveBeenCalledWith(jasmine.objectContaining({ registrationNo: 'LEA-9', existingDeviceId: 12, roadTaxExpiryDate: '2027-06-30' }));
  });

  it('locks the price until a currency is chosen, and the tracker once one is linked', async () => {
    api.vehicleForm.and.returnValue(of({ ...STORED }));
    const f = await open({ live: { id: 42, plate: 'LEB-8825' } } as Partial<VehicleDetail>);
    const el: HTMLElement = f.nativeElement;

    expect((el.querySelector('input[name=price]') as HTMLInputElement).disabled).toBeTrue();
    expect((el.querySelector('input[name=imei]') as HTMLInputElement).disabled).toBeTrue();
    expect(el.textContent).toContain('Change it in GPS → Devices');
    expect(el.querySelector('select[name=existing]')).toBeNull();
    expect(api.freeTrackers).not.toHaveBeenCalled();

    // Choose the currency the way a person does: in the dropdown (option 0 is "Not set").
    const currency = el.querySelector('select[name=cur]') as HTMLSelectElement;
    currency.selectedIndex = 1;
    currency.dispatchEvent(new Event('change'));
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    expect(f.componentInstance.m.purchaseCurrencyCode).toBe('PKR');
    expect((el.querySelector('input[name=price]') as HTMLInputElement).disabled).toBeFalse();
  });

  // ---- QA round: R5-UX-01 / R5-UX-02 / TC-015 (messages on the fields, first Save, saving state) ----

  const field = (f: ComponentFixture<VehicleFormDrawerComponent>, name: string) =>
    (f.nativeElement as HTMLElement).querySelector(`[name="${name}"]`) as HTMLInputElement;
  const message = (f: ComponentFixture<VehicleFormDrawerComponent>, name: string) =>
    (f.nativeElement as HTMLElement).querySelector(`#vf-err-${name}`)?.textContent?.trim() ?? null;
  const saveButton = (f: ComponentFixture<VehicleFormDrawerComponent>) =>
    (f.nativeElement as HTMLElement).querySelector('button[type=submit]') as HTMLButtonElement;

  async function type(f: ComponentFixture<VehicleFormDrawerComponent>, name: string, value: string, leave = true) {
    const el = field(f, name);
    el.value = value;
    el.dispatchEvent(new Event('input', { bubbles: true }));
    if (leave) el.dispatchEvent(new FocusEvent('focusout', { bubbles: true }));
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
  }

  it('answers the first Save of an empty form on the fields, and puts the cursor in the first one', async () => {
    const f = await open(null);
    const c = f.componentInstance;
    c.m.fuelType = null;
    f.detectChanges();

    // the button used to be disabled while the plate was empty, so the first Save did nothing at all
    expect(saveButton(f).disabled).toBeFalse();
    expect(message(f, 'plate')).toBeNull();

    saveButton(f).click();
    f.detectChanges();

    expect(api.createVehicle).not.toHaveBeenCalled();
    expect(message(f, 'plate')).toBe('Registration / plate is required.');
    expect(message(f, 'fuel')).toBe('Pick a fuel type.');
    expect(field(f, 'plate').getAttribute('aria-invalid')).toBe('true');
    expect(field(f, 'plate').getAttribute('aria-describedby')).toBe('vf-err-plate');
    expect(document.activeElement).toBe(field(f, 'plate'));
    expect((f.nativeElement as HTMLElement).querySelector('.d-foot [role=alert]')?.textContent).toContain('Fix the 2 fields marked in red.');
  });

  it('shows a field its problem when the user leaves it, before any Save, and clears it once fixed', async () => {
    const f = await open(null);

    await type(f, 'imei', '35600000000', false);
    expect(message(f, 'imei')).withContext('not while still typing in the field').toBeNull();

    await type(f, 'imei', '35600000000');
    expect(message(f, 'imei')).toBe('IMEI must be exactly 15 digits.');
    expect(message(f, 'plate')).withContext('a field not visited yet stays quiet').toBeNull();

    await type(f, 'imei', '356000000000009');
    expect(message(f, 'imei')).toBeNull();
    expect(field(f, 'imei').getAttribute('aria-invalid')).toBeNull();
  });

  it('sends one request and shows Saving… while it runs, however often Save is pressed', async () => {
    const pending = new Subject<number>();
    api.createVehicle.and.returnValue(pending);
    const f = await open(null);
    f.componentInstance.m.registrationNo = 'LEA-9';

    f.componentInstance.save();
    f.componentInstance.save();
    f.detectChanges();

    expect(api.createVehicle).toHaveBeenCalledTimes(1);
    expect(saveButton(f).disabled).toBeTrue();
    expect(saveButton(f).textContent).toContain('Saving…');
    expect(saveButton(f).getAttribute('aria-busy')).toBe('true');

    pending.next(50);
    pending.complete();
    f.detectChanges();
    expect(saveButton(f).disabled).toBeFalse();
    expect(saveButton(f).textContent).toContain('Save vehicle');
  });

  it('puts a duplicate plate the API refuses (409) on the plate field', async () => {
    const refusal = new HttpErrorResponse({ status: 409, error: { success: false, message: "Vehicle with registration 'LEA-9' already exists." } });
    api.createVehicle.and.returnValue(throwError(() => refusal));
    const f = await open(null);
    f.componentInstance.m.registrationNo = 'LEA-9';

    f.componentInstance.save();
    f.detectChanges();

    expect(message(f, 'plate')).toBe("Vehicle with registration 'LEA-9' already exists.");
    expect(document.activeElement).toBe(field(f, 'plate'));
    expect(saveButton(f).disabled).withContext('the form can be corrected and saved again').toBeFalse();

    await type(f, 'plate', 'LEA-10');
    expect(message(f, 'plate')).withContext('the refusal was about the old value').toBeNull();
  });

  it('saves a vehicle whose stored values predate the character rules, and still refuses a new odd value', async () => {
    api.vehicleForm.and.returnValue(of({ ...STORED, chassisNo: 'NZE141_123#45' }));
    api.updateVehicle.and.returnValue(of(undefined));
    const f = await open({ live: { id: 42, plate: 'LEB-8825' } } as Partial<VehicleDetail>);

    f.componentInstance.m.fuelAverage = 12.5;
    f.componentInstance.save();
    expect(api.updateVehicle).toHaveBeenCalledWith(42, jasmine.objectContaining({ chassisNo: 'NZE141_123#45', fuelAverage: 12.5 }));

    api.updateVehicle.calls.reset();
    await type(f, 'chassis', 'NZE141_123#46');
    f.componentInstance.save();
    f.detectChanges();
    expect(api.updateVehicle).not.toHaveBeenCalled();
    expect(message(f, 'chassis')).toBe('Chassis no. can only contain letters, digits, spaces and - / .');
  });

  it('reads which field a refused save is about', () => {
    expect(conflictField("Registration 'LEA-9' is already in use.")).toBe('plate');
    expect(conflictField('Vehicle already registered with this engine number.')).toBe('engine');
    expect(conflictField('Vehicle already registered with this chassis number.')).toBe('chassis');
    expect(conflictField('This company has reached its vehicle limit.')).toBeNull();
  });

  // ---- QA round: VEH-01..VEH-14 (the form mirrors the API's rules, so the problem shows before submitting) ----

  describe('field rules (the same as the API)', () => {
    const opts = { edit: false, maxYear: 2027 };
    const ok: CreateVehicleData = { registrationNo: 'QA-1', fuelType: 'Petrol' };
    const errors = (patch: Partial<CreateVehicleData>, o: Parameters<typeof vehicleFieldErrors>[1] = opts) => vehicleFieldErrors({ ...ok, ...patch }, o);

    it('accepts an ordinary vehicle', () => {
      expect(errors({ name: 'Staff van', make: 'Toyota', model: 'Hiace 2.7', color: 'White', year: 2019, seats: 14, vin: 'JTFSX23P000012345',
        chassisNo: 'KDH200-0012345', engineNo: '2KD/1234567', currentMileage: 254_300.5, fuelAverage: 9.5 })).toEqual({});
    });

    it('holds every text field to the size the API accepts, and says the size', () => {
      const long = (n: number) => 'A'.repeat(n + 1);
      const e = errors({ registrationNo: long(VEHICLE_LIMITS.plate), name: long(VEHICLE_LIMITS.name), vehicleCode: long(VEHICLE_LIMITS.code),
        make: long(VEHICLE_LIMITS.make), model: long(VEHICLE_LIMITS.model), color: long(VEHICLE_LIMITS.color), vin: long(VEHICLE_LIMITS.vin),
        chassisNo: long(VEHICLE_LIMITS.chassis), engineNo: long(VEHICLE_LIMITS.engine), deviceName: long(VEHICLE_LIMITS.deviceName) });

      expect(Object.keys(e)).toEqual(['plate', 'vname', 'code', 'make', 'model', 'color', 'vin', 'chassis', 'engine', 'devname']);
      expect(e.plate).toBe('Registration / plate must be 20 characters or fewer.');
      expect(e.color).toBe('Color must be 40 characters or fewer.');
      expect(e.engine).toBe('Engine no. must be 80 characters or fewer.');
      // the numbers the API's VehicleFieldLimits and tracker validators use
      expect(VEHICLE_LIMITS).toEqual({ plate: 20, name: 100, code: 40, make: 100, model: 100, color: 40, vin: 17, chassis: 80, engine: 80, deviceName: 100, imei: 15, sim: 21 });
    });

    it('refuses < and > in free text, and keeps quotes, ampersands and other scripts', () => {
      expect(errors({ make: '<script>alert(1)</script>' }).make).toBe('Make cannot contain < or > or control characters.');
      expect(errors({ deviceName: '<img src=x onerror=alert(1)>' }).devname).toBe('Device name cannot contain < or > or control characters.');
      expect(errors({ registrationNo: 'ABC<217>' }).plate).toContain('cannot contain');
      expect(errors({ make: "O'Brien & Sons", model: "' OR 1=1 --", color: 'سفید', name: 'Hiace (Staff) #2' })).toEqual({});
    });

    it('takes a plate as it will be stored: spaces become one hyphen', () => {
      expect(errors({ registrationNo: ' abc   217 ' })).toEqual({});
    });

    // VEH-05: forces a 17-character ISO 3779 VIN on typed values; older or local numbers go in Chassis no.
    it('forces a 17-character VIN in the ISO alphabet, and keeps Chassis / Engine no. tolerant', () => {
      // A 17-char VIN in the right alphabet passes:
      expect(errors({ vin: 'JTFSX23P000012345', chassisNo: 'CD70 A/123456', engineNo: '2NZ.F123456' })).toEqual({});
      // A shorter legacy number is refused with the "must be 17" message:
      expect(errors({ vin: 'NZE170-4012345' }).vin).toContain('VIN must be exactly 17 characters');
      // Bad character comes back with the identity-chars message, not the 17-char one:
      expect(errors({ vin: 'MR053;DROP' }).vin).toBe('VIN can only contain letters, digits, spaces and - / .');
      // Chassis and engine fields stay free-form:
      expect(errors({ chassisNo: 'CH*1' }).chassis).toContain('Chassis no. can only contain');
    });

    it('asks for exactly 15 IMEI digits, as tracker registration does', () => {
      expect(errors({ imei: '35600000000', seats: 4, fuelAverage: 10 }).imei).toBe('IMEI must be exactly 15 digits.');
      expect(errors({ imei: '3560000000000091', seats: 4, fuelAverage: 10 }).imei).toBe('IMEI must be exactly 15 digits.');
      expect(errors({ imei: '356000000000009', seats: 4, fuelAverage: 10 })).toEqual({});
      // a linked tracker, or one picked from GPS → Devices, is not typed here
      expect(errors({ imei: 'old-id', trackerLinked: true }, { edit: true, maxYear: 2027 }).imei).toBeUndefined();
    });

    it('takes a payload above 0 up to the API limit, or none', () => {
      for (const ok of [null, 0.5, 9000, 200_000]) expect(errors({ payloadKg: ok }).payload).withContext(String(ok)).toBeUndefined();
      for (const bad of [0, -1, 200_001]) expect(errors({ payloadKg: bad }).payload).withContext(String(bad)).toBe('Payload must be more than 0 and at most 200,000 kg.');
    });

    it('uses the API year range (1950 to next year), whole seats 1–100 and an odometer that fits', () => {
      expect(errors({ year: 1965 })).toEqual({});
      expect(errors({ year: 1949 }).year).toBe('Year must be between 1950 and 2027.');
      expect(errors({ year: 2028 }).year).toBeDefined();
      expect(errors({ seats: 0 }).seats).toBeDefined();
      expect(errors({ seats: 2.5 }).seats).toBeDefined();
      expect(errors({ seats: 101 }).seats).toBeDefined();
      expect(errors({ currentMileage: -1 }).odo).toBe('Odometer cannot be negative.');
      expect(errors({ currentMileage: 10_000_000_000 }).odo).toBe('Odometer is too large.');
      expect(errors({ serviceIntervalKm: 100_001 }).svc).toBeDefined();
      expect(errors({ sim: 'not a number' }).sim).toBe('SIM number must be a phone number.');
    });

    it('asks for seats and fuel average when the API will: with a tracker, and on every edit (a draft may leave them empty)', () => {
      expect(errors({})).toEqual({});
      expect(Object.keys(errors({ existingDeviceId: 12 }))).toEqual(['seats', 'avg']);
      expect(Object.keys(errors({ imei: '356000000000009' }))).toEqual(['seats', 'avg']);
      expect(Object.keys(errors({}, { edit: true, maxYear: 2027 }))).toEqual(['seats', 'avg']);
      expect(errors({ seats: 4, fuelAverage: 0 }, { edit: true, maxYear: 2027 }).avg).toBe('Fuel average must be more than 0.');
    });

    it('on edit, checks the characters of a changed value only, as the API does', () => {
      const stored: CreateVehicleData = { ...ok, registrationNo: 'ABC<217>', model: 'Corolla\nAltis', chassisNo: 'NZE141_123#45', currentMileage: -5, seats: 4, fuelAverage: 10 };
      const edit = { edit: true, maxYear: 2027, stored };

      expect(errors({ ...stored }, edit)).withContext('sent back as loaded').toEqual({});
      expect(errors({ ...stored, model: ' Corolla\nAltis ' }, edit)).withContext('the form trims it before sending').toEqual({});
      const changed = errors({ ...stored, registrationNo: 'ABC<218>', model: '<b>Hino</b>', chassisNo: 'CH*1', currentMileage: -6 }, edit);
      expect(Object.keys(changed)).toEqual(['plate', 'model', 'chassis', 'odo']);
      // the sizes are the columns: they hold for a stored value too
      const long = 'A'.repeat(VEHICLE_LIMITS.make + 1);
      expect(errors({ ...stored, make: long }, { ...edit, stored: { ...stored, make: long } }).make).toBe('Make must be 100 characters or fewer.');
    });

    it('checks the name a new vehicle gets from make and model when the name is left empty', () => {
      const make = 'M'.repeat(60), model = 'N'.repeat(50);
      expect(errors({ make, model }).vname).toBe('Make and model together are longer than 100 characters: type a shorter vehicle name.');
      expect(errors({ make, model, name: 'Staff van' })).toEqual({});
      expect(errors({ make: 'M'.repeat(50), model: 'N'.repeat(49) })).withContext('100 with the space').toEqual({});
      expect(defaultVehicleName({ registrationNo: 'QA-1', make: ' Toyota ', model: 'Corolla ' })).toBe('Toyota Corolla');
      expect(defaultVehicleName({ registrationNo: 'QA-1' })).toBe('QA-1');
      // editing: an empty name keeps the stored one (FleetApi.updateVehicle)
      expect(errors({ make, model, seats: 4, fuelAverage: 10 }, { edit: true, maxYear: 2027 }).vname).toBeUndefined();
    });

    it('wants words in name, make, model and color, as the API does', () => {
      expect(isDescriptiveText('Corolla 1.8')).toBeTrue();
      expect(isDescriptiveText('7687346587368')).toBeFalse();
      expect(errors({ make: '7687346587368' }).make).toBe('Make must be a manufacturer name.');
    });

    it('caps typing at the same sizes', async () => {
      const f = await open(null);
      const max = (name: string) => Number(field(f, name).getAttribute('maxlength'));
      expect([max('plate'), max('vname'), max('code'), max('make'), max('model'), max('color'), max('vin'), max('chassis'), max('engine'), max('devname'), max('imei')])
        .toEqual([20, 100, 40, 100, 100, 40, 17, 80, 80, 100, 15]);
      expect(field(f, 'imei').getAttribute('inputmode')).toBe('numeric');
      expect(field(f, 'year').getAttribute('min')).toBe('1950');
      expect(field(f, 'svc').getAttribute('max')).toBe('100000');
    });
  });
});
