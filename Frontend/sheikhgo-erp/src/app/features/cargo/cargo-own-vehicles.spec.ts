import { HttpErrorResponse } from '@angular/common/http';
import { Type, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, EMPTY, NEVER, of, throwError } from 'rxjs';
import { Tenant, tenantOverLimit, tenantUsageLabel, tenantUsagePercent } from '../../core/models/platform.model';
import { AuthService } from '../../core/services/auth.service';
import { GpsRealtimeService } from '../../core/services/gps-realtime.service';
import { EntitlementStore } from '../../core/subscription/entitlement.store';
import { BiltyDetailPage, headline } from './bilties/bilty-detail.page';
import { BiltyListPage } from './bilties/bilty-list.page';
import { CargoApi } from './core/cargo-api.service';
import { busyTrip, journeySteps, lastTrip, vehicleMatches } from './core/cargo-format';
import { BiltyDetail, BiltyListItem, CargoDriver, CargoVehicle } from './core/cargo.models';
import { DriverDialog, driverChoices } from './loads/driver.dialog';
import { LoadVehiclePage } from './loads/load-vehicle.page';
import { VehicleDialog } from './vehicles/vehicle.dialog';
import { VehicleListPage } from './vehicles/vehicle-list.page';

const NOW = new Date('2026-12-24T09:00:00Z');
const vehicle = (vehicleId: number, over: Partial<CargoVehicle> = {}): CargoVehicle => ({
  vehicleId, plate: `TST-${vehicleId}`, name: null, vehicleType: 'Truck', payloadKg: 9000, driverName: null, driverPhone: null, position: null, busyLoadId: null, busyTo: null,
  busyExpectedAt: null, busySince: null, busyBilties: 0, lastTo: null, lastAt: null, inMaintenance: false, ...over,
});
const LIST = [
  vehicle(1, { driverName: 'Driver One', driverPhone: '0300 0000001', lastTo: 'Faisalabad', lastAt: '2026-12-23T08:00:00Z' }),
  vehicle(2, { vehicleType: 'Van', driverName: 'Driver Two', driverPhone: '0300 0000002' }), vehicle(3, { vehicleType: 'Shehzore' }),
  vehicle(4, { driverName: 'Driver Four', busyLoadId: 8, busyTo: 'Karachi', busySince: '2026-12-23T08:00:00Z', busyBilties: 2 }),
];
const waiting = { id: 1, biltyNo: 'BL-1001', status: 'Waiting', destinationCity: 'Karachi', currentPlace: 'Lahore yard', senderName: 'Sender', packing: 'crates', packageCount: 18, weightKg: 2400, currencyCode: 'PKR', paymentTerm: 'OnAccount' } as BiltyListItem;
const onVehicle = (over: Partial<BiltyDetail> = {}): BiltyDetail => ({
  id: 7, biltyNo: 'BL-1007', status: 'OnTheWay', senderName: 'Sender', receiverName: 'Receiver', goods: 'auto parts', originCity: 'Lahore', destinationCity: 'Karachi', currentPlace: 'Lahore yard', packageCount: 18,
  packing: 'crates', weightKg: 2400, freight: 36000, currencyCode: 'PKR', paymentTerm: 'OnAccount', originLatitude: 31.5, originLongitude: 74.3, destinationLatitude: 24.8, destinationLongitude: 67,
  movements: [{ loadId: 3, vehiclePlate: 'TST-1', driverName: 'Driver One', fromPlace: 'Lahore yard', toPlace: null, loadedAt: '2026-12-23T04:40:00Z', unloadedAt: null, isDelivery: false, packages: 18 }],
  events: [{ id: 1, eventType: 'Created', occurredAt: '2026-12-23T03:15:00Z' }, { id: 2, eventType: 'Loaded', vehiclePlate: 'TST-1', packageCount: 18, occurredAt: '2026-12-23T04:40:00Z' }],
  vehicle: { loadId: 3, vehicleId: 1, vehiclePlate: 'TST-1', vehicleType: 'Truck', driverName: 'Driver One', driverPhone: '0300 0000001', hasLeft: false, position: null, kmLeft: null, expectedAt: null }, ...over,
} as unknown as BiltyDetail);

describe('cargo without GPS & Fleet', () => {
  let api: jasmine.SpyObj<CargoApi>;
  let modules: ReturnType<typeof signal<string[]>>;
  let hub: jasmine.SpyObj<GpsRealtimeService>;

  function setup(params: Record<string, string> = {}, allowed = true): void {
    const query = new BehaviorSubject(convertToParamMap(params));
    modules = signal(['DASHBOARD', 'CARGO_CLEARANCE']);
    api = jasmine.createSpyObj<CargoApi>('CargoApi', ['vehicles', 'createVehicle', 'updateVehicle', 'stopVehicle', 'bilties', 'summary', 'createLoad', 'bilty', 'biltyTrack']);
    api.vehicles.and.returnValue(of(LIST));
    api.bilties.and.returnValue(of({ items: [waiting], totalCount: 1, page: 1, pageSize: 100 }));
    api.summary.and.returnValue(of({ days: 7, all: 1, waiting: 1, onTheWay: 0, delivered: 0, cancelled: 0 }));
    api.createLoad.and.returnValue(EMPTY);
    api.bilty.and.returnValue(of(onVehicle()));
    hub = jasmine.createSpyObj<GpsRealtimeService>('GpsRealtimeService', ['connect', 'releaseDispatcher'], { locationUpdates$: NEVER });
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]), { provide: CargoApi, useValue: api }, { provide: AuthService, useValue: { hasPermission: () => allowed } }, { provide: GpsRealtimeService, useValue: hub },
        { provide: EntitlementStore, useValue: { loaded: () => true, companyHasModule: (code: string) => modules().includes(code) } },
        { provide: ActivatedRoute, useValue: { queryParamMap: query, paramMap: of(convertToParamMap({ id: '7' })), snapshot: { queryParamMap: query.value, paramMap: convertToParamMap({ id: '7' }) } } },
      ],
    });
  }
  function open<T>(type: Type<T>, inputs: Record<string, unknown> = {}): ComponentFixture<T> {
    const f = TestBed.createComponent(type);
    for (const [k, v] of Object.entries(inputs)) f.componentRef.setInput(k, v);
    f.detectChanges();
    return f;
  }
  const text = (f: ComponentFixture<unknown>) => (f.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ');
  const tabs = (f: ComponentFixture<unknown>) => [...f.nativeElement.querySelectorAll('.tabs a')].map((a: Element) => a.textContent!.trim());

  it('has a Vehicles tab instead of the live map, and the live map again with GPS', () => {
    setup();
    const f = open(BiltyListPage);
    expect(tabs(f)).toEqual(['Bilties', 'Vehicles']);
    modules.set(['GPS', 'FLEET', 'CARGO_CLEARANCE']);
    f.detectChanges();
    expect(tabs(f)).toEqual(['Bilties', 'Live map']);
    modules.set(['RENTAL', 'FLEET', 'CARGO_CLEARANCE']);
    f.detectChanges();
    expect(tabs(f)).withContext('Fleet has its own Vehicles page').toEqual(['Bilties']);
  });

  it('lists what each vehicle carries, who drives it and whether it is free', () => {
    setup();
    const f = open(VehicleListPage), rows = [...f.nativeElement.querySelectorAll('tbody tr')].map((r: Element) => r.textContent!.replace(/\s+/g, ' '));
    expect(text(f)).toContain('4 vehicles, 3 free now');
    expect(rows[0]).toContain('Driver One0300 0000001');
    expect(rows[2]).toContain('No driver yetAsk when loading');
    expect(rows[2]).toContain('Not used yet');
    expect(rows[3]).toContain('To Karachi with 2 bilties, since 23 Dec');
    expect(rows.map((r) => [r.includes('Load'), r.includes('Edit')])).toEqual([[true, true], [true, true], [true, true], [false, true]]);
    f.componentInstance.text.set('driver two');
    f.detectChanges();
    expect(f.nativeElement.querySelectorAll('tbody tr').length).toBe(1);
    f.componentInstance.text.set('nobody');
    f.detectChanges();
    expect(text(f)).toContain('No vehicle matches this search.');
  });

  it('starts with one clear step, shows no buttons to someone who may not load, and leaves when the company has Fleet', () => {
    setup();
    api.vehicles.and.returnValue(of([]));
    let f = open(VehicleListPage);
    expect(text(f)).toContain('Add your first vehicle');
    expect(f.nativeElement.querySelectorAll('button').length).toBe(1);

    TestBed.resetTestingModule();
    setup({}, false);
    f = open(VehicleListPage);
    expect(f.nativeElement.querySelectorAll('tbody button, tbody a, .actions button').length).toBe(0);
    const go = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
    modules.set(['FLEET', 'CARGO_CLEARANCE']);
    f.detectChanges();
    expect(go).toHaveBeenCalledOnceWith(['/cargo'], { replaceUrl: true });
  });

  it('adds a vehicle, and says it when the number is in the list', () => {
    setup();
    const f = open(VehicleDialog), c = f.componentInstance, saved: (number | null)[] = [];
    c.saved.subscribe((id) => saved.push(id));
    const go = () => { f.detectChanges(); return (f.nativeElement.querySelector('.go') as HTMLButtonElement).disabled; };
    expect(go()).toBeTrue();
    c.plate.set(' - ');
    c.weight.set('4,500');
    expect(go()).withContext('a number needs a letter or a digit').toBeTrue();
    c.plate.set('own 77 ');
    expect(go()).toBeFalse();
    c.weight.set('200,001');
    expect(go()).toBeTrue();
    c.weight.set('4,500');
    c.phone.set('0300 1');
    c.save();
    expect(c.problem()).toBe('name');
    c.driver.set(' Driver ');
    c.phone.set('call me');
    c.save();
    expect(c.problem()).toBe('phone');
    expect(api.createVehicle).not.toHaveBeenCalled();
    c.phone.set('');
    api.createVehicle.and.returnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { message: 'OWN-77 is already in your list.' } })));
    c.save();
    f.detectChanges();
    expect(text(f)).toContain('OWN-77 is already in your list.');
    api.createVehicle.and.returnValue(of({ id: 12 }));
    c.type.set('Mazda');
    c.save();
    expect(api.createVehicle.calls.mostRecent().args).toEqual([{ plate: 'own 77', vehicleType: 'Mazda', payloadKg: 4500, driver: { name: 'Driver', phone: null } }]);
    expect(saved).toEqual([12]);
  });

  it('changes a vehicle, and asks before it leaves the list', () => {
    setup();
    api.updateVehicle.and.returnValue(of(undefined));
    api.stopVehicle.and.returnValue(of(undefined));
    const f = open(VehicleDialog, { vehicle: { ...LIST[0], vehicleType: 'Tanker' } }), c = f.componentInstance, saved: (number | null)[] = [];
    c.saved.subscribe((id) => saved.push(id));
    expect([c.plate(), c.weight(), c.driver(), c.phone()]).toEqual(['TST-1', '9,000', 'Driver One', '0300 0000001']);
    expect((f.nativeElement.querySelector('select') as HTMLSelectElement).value).withContext('a type from elsewhere is kept').toBe('Tanker');
    c.driver.set('');
    c.phone.set('');
    c.save();
    expect(api.updateVehicle.calls.mostRecent().args).toEqual([1, { plate: 'TST-1', vehicleType: 'Tanker', payloadKg: 9000, driver: null }]);
    c.saving.set(false);
    (f.nativeElement.querySelector('.stop') as HTMLButtonElement).click();
    f.detectChanges();
    expect(text(f)).toContain('Stop using TST-1?');
    expect(api.stopVehicle).not.toHaveBeenCalled();
    c.stop();
    expect(api.stopVehicle).toHaveBeenCalledOnceWith(1);
    expect(saved).toEqual([1, null]);
    expect(open(VehicleDialog, { vehicle: LIST[3] }).nativeElement.querySelector('.stop')).withContext('it is carrying goods').toBeNull();
  });

  it('offers the usual driver first, then the free vehicles\' drivers, then a name', () => {
    setup();
    expect(driverChoices(LIST[0], LIST.slice(0, 3)).map((c) => [c.driver.name, c.sub])).toEqual([['Driver One', 'Usual driver, 0300 0000001'], ['Driver Two', 'Usually on TST-2, 0300 0000002']]);
    const f = open(DriverDialog, { vehicle: LIST[0], free: LIST.slice(0, 3) }), c = f.componentInstance, chosen: (CargoDriver | null)[] = [];
    c.chosen.subscribe((d) => chosen.push(d));
    c.use();
    c.at.set(1);
    c.use();
    c.at.set(null);
    c.name.set(' Spare Driver ');
    c.phone.set('x');
    c.use();
    expect(c.phoneProblem()).toBeTrue();
    c.phone.set('');
    c.use();
    expect(chosen).toEqual([null, { name: 'Driver Two', phone: '0300 0000002' }, { name: 'Spare Driver', phone: null }]);
    const again = open(DriverDialog, { vehicle: LIST[0], free: LIST, current: { name: 'Spare Driver', phone: null } }).componentInstance;
    expect([again.at(), again.name()]).toEqual([null, 'Spare Driver']);
    expect(open(DriverDialog, { vehicle: LIST[2], free: [LIST[2]] }).componentInstance.at()).withContext('nobody to choose from').toBeNull();
  });

  it('loads with another driver, names that driver and offers no live map', () => {
    setup({ vehicle: '1' });
    api.createLoad.and.returnValue(of({ id: 5, isNew: true }));
    const f = open(LoadVehiclePage), page = f.componentInstance;
    expect(page.step()).withContext('opened from a vehicle: which one is answered').toBe(2);
    page.toggle(waiting);
    page.driver.set({ name: 'Spare Driver', phone: null });
    f.detectChanges();
    expect(text(f)).toContain('DriverSpare DriverChange');
    page.save();
    f.detectChanges();
    expect(api.createLoad.calls.mostRecent().args.slice(1)).toEqual([1, [1], null, { name: 'Spare Driver', phone: null }]);
    expect(text(f)).toContain('1 bilty, 18 packages, 2,400 kg. The driver is Spare Driver.');
    expect(text(f)).not.toContain('live map');
    expect(f.nativeElement.querySelector('.btn.primary').textContent).toContain('Print load sheet');
  });

  it('forgets the driver of this trip when another vehicle is chosen, and chooses a vehicle that was just added', () => {
    setup();
    const f = open(LoadVehiclePage), page = f.componentInstance;
    expect(text(f)).toContain('Last trip to Faisalabad, 23 Dec');
    expect(text(f)).toContain('To Karachi with 2 bilties, since 23 Dec');
    page.pickVehicle(LIST[0]);
    page.driver.set({ name: 'Spare Driver', phone: null });
    page.pickVehicle(LIST[0]);
    expect(page.driver()).not.toBeNull();
    page.pickVehicle(LIST[1]);
    expect(page.driver()).toBeNull();
    page.adding.set(true);
    api.vehicles.and.returnValue(of([...LIST, vehicle(9)]));
    page.added(9);
    expect([page.vehicle()?.vehicleId, page.step(), page.adding()]).toEqual([9, 1, false]);
  });

  it('shows the vehicle, the driver and a call button instead of a map, and asks nothing of the tracker', async () => {
    setup();
    const f = open(BiltyDetailPage);
    await new Promise((r) => setTimeout(r, 10));
    f.detectChanges();
    expect(text(f)).toContain('On the way to Karachi with');
    expect(text(f)).toContain('All 18 crates are on board.');
    expect(text(f)).toContain('This vehicle has no tracker, so there is no map. Call the driver to ask where it is.');
    expect(f.nativeElement.querySelector('cg-map, .phone-bar, app-freshness-badge')).toBeNull();
    expect([...f.nativeElement.querySelectorAll('a[href^="tel:"].btn')].length).toBe(1);
    expect(f.nativeElement.querySelectorAll('.todo').length).toBe(1);
    expect(api.biltyTrack).not.toHaveBeenCalled();
    expect(hub.connect).not.toHaveBeenCalled();
  });

  it('puts the same facts into words', () => {
    expect(headline(onVehicle(), NOW, false)).toEqual({ small: 'On the way to Karachi with', big: 'TST-1', line: jasmine.stringMatching(/^Loaded at Lahore yard 23 Dec, .*\. All 18 crates are on board\.$/) as unknown as string });
    expect(headline(onVehicle({ packageCount: 1, packing: 'boxes', movements: [] }), NOW, false).line).toBe('The box is on board.');
    expect(journeySteps(onVehicle(), NOW, false).map((s) => [s.title, s.state, s.sub])).toEqual([
      ['Bilty made', 'done', ''], ['Loaded on TST-1', 'now', '18 of 18 crates loaded'], ['Karachi', 'next', 'On account, nothing to collect'],
    ]);
    expect(lastTrip(LIST[0], NOW)).toBe('Last trip to Faisalabad, 23 Dec');
    expect(busyTrip({ ...LIST[3], busyBilties: 1 }, NOW)).toBe('To Karachi with 1 bilty, since 23 Dec');
    expect(['tst-1', 'driver one', 'truck', ''].every((t) => vehicleMatches(LIST[0], t))).toBeTrue();
  });

  it('does not call a cargo company over its limit for its own vehicles', () => {
    const cargo = { moduleCodes: 'DASHBOARD,ACCESS,CARGO_CLEARANCE', unitsInUse: 7, licensedUnits: 1 } as Tenant, fleet = { ...cargo, moduleCodes: 'GPS,FLEET' };
    expect([tenantOverLimit(cargo), tenantUsagePercent(cargo), tenantUsageLabel(cargo)]).toEqual([false, 0, '7 units']);
    expect([tenantOverLimit(fleet), tenantUsagePercent(fleet), tenantUsageLabel(fleet)]).toEqual([true, 100, '7 / 1 units']);
  });
});
