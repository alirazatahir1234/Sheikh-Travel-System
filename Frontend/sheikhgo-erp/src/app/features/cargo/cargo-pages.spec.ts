import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, EMPTY, Subject, of, throwError } from 'rxjs';
import { isRouteAllowedForPrimaryRole } from '../../core/navigation/menu-config';
import { AuthService } from '../../core/services/auth.service';
import { EntitlementStore } from '../../core/subscription/entitlement.store';
import { sanitizeCreateVehicleDto } from '../../core/models/vehicle.model';
import { BiltyListPage } from './bilties/bilty-list.page';
import { headline } from './bilties/bilty-detail.page';
import { NewBiltyPage, draftProblems } from './bilties/new-bilty.page';
import { CargoApi } from './core/cargo-api.service';
import { BiltyDetail, BiltyListItem, CargoParty, CargoVehicle } from './core/cargo.models';
import { LoadVehiclePage, loadSums } from './loads/load-vehicle.page';
import { labelRange } from './print/print-labels.page';
import { qrPath, scanUrl } from './print/qr';

const party = (id: number, name: string): CargoParty => ({ id, name, phone: null, city: 'Lahore', address: null, ntn: null, latitude: null, longitude: null });
const item = (id: number, over: Partial<BiltyListItem> = {}): BiltyListItem => ({
  id, biltyNo: `BL-${1000 + id}`, status: 'Waiting', createdAt: '2026-12-24T08:00:00Z', originCity: 'Lahore', destinationCity: 'Karachi', currentPlace: 'Lahore yard',
  senderName: 'Sender', receiverName: 'Receiver', goods: 'cloth', packing: 'cartons', packageCount: 10, weightKg: 1000, freight: 5000, currencyCode: 'PKR', paymentTerm: 'ToPay',
  deliveredAt: null, loadId: null, vehiclePlate: null, hasLeft: false, expectedAt: null, ...over,
});
const vehicle = (vehicleId: number, over: Partial<CargoVehicle> = {}): CargoVehicle => ({
  vehicleId, plate: `TST-${vehicleId}`, name: null, vehicleType: 'Truck', payloadKg: 1500, driverName: null, driverPhone: null, position: null, busyLoadId: null, busyTo: null,
  busyExpectedAt: null, busySince: null, busyBilties: 0, lastTo: null, lastAt: null, inMaintenance: false, ...over,
});

describe('cargo pages', () => {
  let api: jasmine.SpyObj<CargoApi>;
  let query: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

  function setup(params: Record<string, string> = {}, allowed = true): void {
    query = new BehaviorSubject(convertToParamMap(params));
    api = jasmine.createSpyObj<CargoApi>('CargoApi', ['company', 'parties', 'bilties', 'summary', 'createBilty', 'vehicles', 'createLoad']);
    api.company.and.returnValue(of({ country: 'Pakistan', currencyCode: 'PKR' }));
    api.parties.and.returnValue(of([party(1, 'Sender'), party(2, 'Receiver')]));
    api.bilties.and.returnValue(of({ items: [item(1), item(2)], totalCount: 2, page: 1, pageSize: 25 }));
    api.summary.and.returnValue(of({ days: 7, all: 9, waiting: 2, onTheWay: 3, delivered: 4, cancelled: 0 }));
    api.vehicles.and.returnValue(of([vehicle(1), vehicle(2, { payloadKg: null }), vehicle(3, { busyLoadId: 8, busyTo: 'Karachi' }), vehicle(4, { inMaintenance: true })]));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]), { provide: CargoApi, useValue: api }, { provide: AuthService, useValue: { hasPermission: () => allowed } },
        { provide: EntitlementStore, useValue: { loaded: () => true, companyHasModule: () => true } },
        { provide: ActivatedRoute, useValue: { queryParamMap: query, snapshot: { queryParamMap: query.value, paramMap: convertToParamMap({}) } } },
      ],
    });
  }

  it('takes the list counters from the summary, not from the loaded page, and the parts make the total', () => {
    setup();
    const page = TestBed.createComponent(BiltyListPage);
    page.detectChanges();
    const chips = [...page.nativeElement.querySelectorAll('.chip')].map((c: Element) => c.textContent!.replace(/\s+/g, ' ').trim());
    expect(chips).toEqual(['All 9', 'Waiting 2', 'On the way 3', 'Delivered 4']);
    const [all, ...parts] = page.componentInstance.filters().map((f) => f.n!);
    expect(parts.reduce((a, b) => a + b, 0)).toBe(all);
    expect(page.nativeElement.textContent).toContain('Last 7 days');
  });

  it('shows cancelled bilties in the counters only when there are some, so they still make the total', () => {
    setup();
    api.summary.and.returnValue(of({ days: 7, all: 10, waiting: 2, onTheWay: 3, delivered: 4, cancelled: 1 }));
    const page = TestBed.createComponent(BiltyListPage);
    page.detectChanges();
    const [all, ...parts] = page.componentInstance.filters().map((f) => f.n!);
    expect(parts.reduce((a, b) => a + b, 0)).toBe(all);
  });

  it('asks the API for the filter in the address and hides what the user may not do', () => {
    setup({ status: 'Waiting', search: 'oil', page: '2' }, false);
    const page = TestBed.createComponent(BiltyListPage);
    page.detectChanges();
    expect(api.bilties).toHaveBeenCalledOnceWith({ status: 'Waiting', search: 'oil', page: 2, pageSize: 25 });
    expect(page.nativeElement.textContent).not.toContain('New bilty');
    expect(page.nativeElement.querySelector('.load')).toBeNull();
    expect(page.componentInstance.filters().every((f) => f.n === null)).toBeTrue();
  });

  it('says why the list is empty when the API refuses, and tries again', () => {
    setup();
    api.bilties.and.returnValue(throwError(() => new HttpErrorResponse({ status: 500, error: { message: 'Server problem.' } })));
    const page = TestBed.createComponent(BiltyListPage);
    page.detectChanges();
    expect(page.nativeElement.querySelector('[role=alert]').textContent).toContain('Server problem.');
    api.bilties.and.returnValue(of({ items: [item(1)], totalCount: 1, page: 1, pageSize: 25 }));
    page.componentInstance.retry.next();
    page.detectChanges();
    expect(page.nativeElement.textContent).toContain('BL-1001');
  });

  it('stops each question until it is answered', () => {
    const empty = { sender: null, receiver: null, goods: ' ', count: '', packing: 'cartons', weight: '', value: '', reason: 'Sale', freight: '', term: 'ToPay' as const };
    expect(Object.keys(draftProblems(empty)).sort()).toEqual(['count', 'freight', 'goods', 'receiver', 'sender', 'weight']);
    const full = { ...empty, sender: party(1, 'A'), receiver: party(2, 'B'), goods: 'cloth', count: '40', weight: '3,200', freight: '0' };
    expect(draftProblems(full)).toEqual({});
    expect(draftProblems({ ...full, count: '5001' }).count).toBeDefined();
    expect(draftProblems({ ...full, count: '2.5' }).count).toBeDefined();
    expect(draftProblems({ ...full, weight: '0' }).weight).toBeDefined();
    expect(draftProblems({ ...full, value: 'abc' }).value).toBeDefined();
  });

  it('never offers the sender as the receiver, and sends a double press as one request with one id', () => {
    setup();
    const page = TestBed.createComponent(NewBiltyPage).componentInstance;
    const answer = new Subject<{ id: number; biltyNo: string; isNew: boolean }>();
    api.createBilty.and.returnValue(answer);
    page.next();
    expect([page.step(), page.stepProblem()]).toEqual([1, 'Choose the sender.']);
    page.choose(party(1, 'Sender'));
    page.next();
    expect(page.shownParties().map((p) => p.id)).toEqual([2]);
    page.choose(party(2, 'Receiver'));
    page.next();
    page.set({ goods: ' cloth ', count: '40', weight: '3,200', value: '' });
    page.next();
    page.set({ freight: '48,000' });
    page.next();
    expect(page.step()).toBe(5);
    page.next();
    page.next();
    expect(api.createBilty).toHaveBeenCalledTimes(1);
    const [requestId, body] = api.createBilty.calls.mostRecent().args;
    expect(body).toEqual({ senderId: 1, receiverId: 2, goods: 'cloth', packing: 'cartons', packageCount: 40, weightKg: 3200, goodsValue: null, reason: 'Sale', freight: 48000, paymentTerm: 'ToPay' });
    answer.error(new HttpErrorResponse({ status: 0 }));
    page.next();
    expect(api.createBilty.calls.mostRecent().args[0]).toBe(requestId);
  });

  it('counts the weight against the vehicle', () => {
    expect(loadSums([{ weightKg: 2400, packageCount: 18 }, { weightKg: 2750, packageCount: 55 }], 9000)).toEqual({ weight: 5150, packages: 73, over: 0, percent: 57 });
    expect(loadSums([{ weightKg: 1450, packageCount: 1 }], 1200)).toEqual({ weight: 1450, packages: 1, over: 250, percent: 100 });
  });

  it('offers only free vehicles, and does not load too much weight', () => {
    setup({ bilty: '1' });
    api.createLoad.and.returnValue(EMPTY);
    const f = TestBed.createComponent(LoadVehiclePage), page = f.componentInstance;
    f.detectChanges();
    expect(page.free().map((v) => v.vehicleId)).toEqual([1, 2]);
    expect(page.busy().map((v) => page.busyWith(v))).toEqual(['On the way to Karachi', 'In maintenance']);
    page.pickVehicle(page.free()[1]);
    page.toGoods();
    expect([page.step(), page.asking()?.vehicleId]).toEqual([1, 2]);
    page.asking.set(null);
    page.pickVehicle(page.free()[0]);
    page.toGoods();
    expect([...page.chosen().keys()]).toEqual([1]);
    page.toggle(item(2));
    f.detectChanges();
    expect(f.nativeElement.textContent).toContain('500 kg too heavy');
    page.save();
    expect(api.createLoad).not.toHaveBeenCalled();
    page.toggle(item(2));
    page.save();
    expect(api.createLoad.calls.mostRecent().args.slice(1)).toEqual([1, [1], null, null]);
  });

  it('asks the weight limit once, checks the goods against it, lets it be corrected, and sends it with the load', () => {
    setup({ bilty: '1' });
    api.createLoad.and.returnValue(EMPTY);
    const f = TestBed.createComponent(LoadVehiclePage), page = f.componentInstance;
    const v = page.free()[1];
    page.pickVehicle(v);
    page.toGoods();
    page.setLimit(v, 800);
    expect([page.step(), page.asking(), page.sums().over]).toEqual([2, null, 200]);
    page.save();
    expect(api.createLoad).not.toHaveBeenCalled();
    page.step.set(1);
    page.toGoods();
    f.detectChanges();
    expect((f.nativeElement.querySelector('dialog input') as HTMLInputElement).value).toBe('800');
    page.setLimit(v, 8000);
    page.save();
    expect(api.createLoad.calls.mostRecent().args.slice(1)).toEqual([2, [1], 8000, null]);
  });

  it('shows what is free now after somebody else was faster', () => {
    setup({ bilty: '1' });
    api.createLoad.and.returnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'bilty_not_waiting', message: 'BL-1001 is already on a vehicle.' } })));
    const page = TestBed.createComponent(LoadVehiclePage).componentInstance;
    page.pickVehicle(page.free()[0]);
    page.toGoods();
    api.bilties.and.returnValue(of({ items: [item(2)], totalCount: 1, page: 1, pageSize: 100 }));
    page.save();
    expect(page.error()).toBe('BL-1001 is already on a vehicle.');
    expect(page.chosen().size).toBe(0);
    expect(api.vehicles).toHaveBeenCalledTimes(2);
  });

  it('asks for another vehicle when this one was loaded by somebody else, and says why', () => {
    setup({ bilty: '1' });
    api.createLoad.and.returnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'vehicle_busy', message: 'TST-1 is already carrying goods.' } })));
    const f = TestBed.createComponent(LoadVehiclePage), page = f.componentInstance;
    page.pickVehicle(page.free()[0]);
    page.toGoods();
    f.detectChanges();
    api.vehicles.and.returnValue(of([vehicle(1, { busyLoadId: 9 }), vehicle(2)]));
    page.save();
    f.detectChanges();
    expect([page.step(), page.vehicle()]).toEqual([1, null]);
    expect(f.nativeElement.querySelector('[role=alert]').textContent).toContain('TST-1 is already carrying goods.');
  });

  it('gives the reason when there is no arrival time', () => {
    const b = { status: 'OnTheWay', destinationCity: 'Karachi', destinationLatitude: null, packageCount: 1, packing: 'boxes', vehicle: { vehiclePlate: 'TST-1', driverName: null, hasLeft: true, kmLeft: null, expectedAt: null } } as unknown as BiltyDetail;
    expect(headline(b)).toEqual({ small: 'On the way to Karachi', big: 'No arrival time', line: 'The receiver has no place on the map. 1 box is on TST-1.' });
    expect(headline({ ...b, destinationLatitude: 24.8 }).line).toBe('No position from the tracker yet. 1 box is on TST-1.');
  });

  it('prints labels inside the bilty, and not more than one print run', () => {
    expect(labelRange(1, 0, 40)).toEqual({ from: 1, to: 40 });
    expect(labelRange(5, 9, 40)).toEqual({ from: 5, to: 9 });
    expect(labelRange(30, 99, 40)).toEqual({ from: 30, to: 40 });
    expect(labelRange(1, 5000, 5000)).toEqual({ from: 1, to: 300 });
  });

  it('puts the ERP address and the random code in the QR, never the bilty number', () => {
    expect(scanUrl('Ab12', 3)).toBe(`${location.origin}/cargo/q/Ab12?p=3`);
    const q = qrPath(scanUrl('Ab12'));
    expect(q.size).toBeGreaterThan(28);
    expect(q.path).toMatch(/^M4 4h7v1h-7z/);
  });

  it('lets any role with the permission open the bilties', () => {
    for (const role of ['DISPATCHER', 'OWNER', 'ACCOUNTANT', 'GPS_OPERATOR'])
      for (const url of ['/cargo', '/cargo/new', '/cargo/12', '/cargo?status=Waiting']) expect(isRouteAllowedForPrimaryRole(url, role)).withContext(role + url).toBeTrue();
  });

  it('sends an empty payload as empty, so the API keeps the stored one', () => {
    const dto = { name: 'x', registrationNumber: 'TST-1', seatingCapacity: 1, fuelAverage: 1, fuelType: 1, currentMileage: 0 } as Parameters<typeof sanitizeCreateVehicleDto>[0];
    expect(sanitizeCreateVehicleDto(dto).payloadKg).toBeNull();
    expect(sanitizeCreateVehicleDto({ ...dto, payloadKg: 9000 }).payloadKg).toBe(9000);
  });
});
