import { HttpErrorResponse } from '@angular/common/http';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { EntitlementStore } from '../../core/subscription/entitlement.store';
import { PlaceSearchService } from '../../core/services/place-search.service';
import { CancelDialog } from './bilties/cancel.dialog';
import { DeliverDialog } from './bilties/deliver.dialog';
import { NewBiltyPage } from './bilties/new-bilty.page';
import { NewCustomerDialog, placeText } from './bilties/new-customer.dialog';
import { UnloadDialog, unloadPlace } from './bilties/unload.dialog';
import { CargoApi } from './core/cargo-api.service';
import { BiltyDetail, CargoLoad, CargoParty, CargoPosition, LoadBilty } from './core/cargo.models';
import { PayloadDialog } from './loads/payload.dialog';
import { loadSheet } from './print/print-load.page';

const NOW = new Date('2026-12-24T09:00:00Z');
const position = (minutes: number, address: string | null = 'Rohri Bypass, Sukkur, Sindh, Pakistan'): CargoPosition => ({
  latitude: 27.7, longitude: 68.9, speedKmh: 0, heading: null, ignition: false, address, fixAt: new Date(NOW.getTime() - minutes * 60_000).toISOString(), stoppedSince: null,
});
const bilty = (over: Partial<BiltyDetail> = {}, p: CargoPosition | null = position(1)): BiltyDetail => ({
  id: 7, biltyNo: 'BL-1007', status: 'OnTheWay', senderName: 'Sender', receiverName: 'Receiver', originCity: 'Lahore', destinationCity: 'Karachi', packageCount: 40, packing: 'cartons', weightKg: 3200,
  freight: 48000, currencyCode: 'PKR', paymentTerm: 'ToPay', movements: [], events: [],
  vehicle: { loadId: 3, vehicleId: 5, vehiclePlate: 'TST-5', vehicleType: null, driverName: null, driverPhone: null, hasLeft: true, position: p, kmLeft: null, expectedAt: null }, ...over,
} as unknown as BiltyDetail);
const onLoad = (id: number, over: Partial<LoadBilty> = {}): LoadBilty => ({
  id, biltyNo: `BL-100${id}`, packing: 'boxes', packageCount: 25, weightKg: 1850, destinationCity: 'Hyderabad', destinationAddress: null, destinationLatitude: null, destinationLongitude: null,
  receiverName: 'Receiver', receiverPhone: null, freight: 0, currencyCode: 'PKR', paymentTerm: 'Paid', onBoard: true, kmLeft: null, expectedAt: null, ...over,
});
const load = (bilties: LoadBilty[], isOpen = true): CargoLoad => ({ loadId: 3, isOpen, bilties } as unknown as CargoLoad);

describe('cargo forms', () => {
  let api: jasmine.SpyObj<CargoApi>;
  let search: { available: boolean; search: jasmine.Spy };

  beforeEach(() => {
    api = jasmine.createSpyObj<CargoApi>('CargoApi', ['company', 'parties', 'createParty', 'places', 'load', 'unload', 'deliver', 'cancelBilty']);
    api.company.and.returnValue(of({ country: 'Pakistan', currencyCode: 'PKR' }));
    api.parties.and.returnValue(of([]));
    api.places.and.returnValue(of([{ place: 'Multan depot', latitude: 30.1, longitude: 71.4 }]));
    api.load.and.returnValue(of(load([onLoad(7), onLoad(8), onLoad(9, { onBoard: false })])));
    search = { available: false, search: jasmine.createSpy('search').and.returnValue(of([])) };
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: CargoApi, useValue: api }, { provide: PlaceSearchService, useValue: search }, { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: EntitlementStore, useValue: { loaded: () => true, companyHasModule: () => true } }],
    });
  });

  function open<T>(type: Type<T>, inputs: Record<string, unknown> = {}): ComponentFixture<T> {
    const f = TestBed.createComponent(type);
    for (const [k, v] of Object.entries(inputs)) f.componentRef.setInput(k, v);
    f.detectChanges();
    return f;
  }
  const text = (f: ComponentFixture<unknown>) => (f.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ');
  const go = (f: ComponentFixture<unknown>) => { f.detectChanges(); return f.nativeElement.querySelector('.go') as HTMLButtonElement; };

  it('opens as a modal on its first question, closes with Escape, and not while it is saving', () => {
    const f = open(DeliverDialog, { bilty: bilty() }), box = f.nativeElement.querySelector('dialog') as HTMLDialogElement;
    let closed = 0;
    f.componentInstance.closed.subscribe(() => closed++);
    expect(box.matches(':modal')).toBeTrue();
    expect(document.activeElement).toBe(box.querySelector('input'));
    box.dispatchEvent(new Event('cancel', { cancelable: true }));
    expect(closed).toBe(1);
    f.componentInstance.saving.set(true);
    f.detectChanges();
    box.dispatchEvent(new Event('cancel', { cancelable: true }));
    expect(closed).toBe(1);
  });

  it('asks only for the name of the place when there is no tracker and no earlier place', () => {
    api.places.and.returnValue(of([]));
    const f = open(UnloadDialog, { bilty: bilty({}, null) });
    f.detectChanges();
    expect(f.componentInstance.at()).toBe('other');
    expect(text(f)).toContain('Name of the place');
    api.places.and.returnValue(of([{ place: 'Multan depot', latitude: null, longitude: null }]));
    expect(open(UnloadDialog, { bilty: bilty({}, null) }).componentInstance.at()).withContext('there is a choice').toBeNull();
  });

  it('saves a new customer with a name and a city, and a wrong phone stops it', () => {
    const f = open(NewCustomerDialog, { startName: ' Rehman ' }), c = f.componentInstance;
    const got: CargoParty[] = [];
    c.saved.subscribe((p) => got.push(p));
    expect(c.name()).toBe('Rehman');
    expect(go(f).disabled).toBeTrue();
    c.type('city', 'Multan ');
    c.phone.set('call me');
    expect(go(f).disabled).toBeFalse();
    c.save();
    expect(api.createParty).not.toHaveBeenCalled();
    c.phone.set('0300 0000000');
    api.createParty.and.callFake((p) => of({ id: 5, ...p }));
    c.save();
    expect(api.createParty.calls.mostRecent().args[0]).toEqual({ name: 'Rehman', phone: '0300 0000000', city: 'Multan', address: null, ntn: null, latitude: null, longitude: null });
    expect(got.map((p) => p.id)).toEqual([5]);
    expect(search.search).not.toHaveBeenCalled();
  });

  it('keeps the place on the map only while its text and city stay, and Escape closes the list before the form', () => {
    search.available = true;
    const c = open(NewCustomerDialog).componentInstance, pick = () => c.pick({ label: 'Shah Alam Market, Circular Road, Lahore, Punjab, Pakistan', lat: 31.5, lng: 74.3 });
    c.type('city', 'Lahore');
    c.type('address', 'shah alam');
    pick();
    expect([c.address(), c.city(), c.place()?.lat]).toEqual(['Shah Alam Market, Circular Road', 'Lahore', 31.5]);
    c.type('address', 'Shop 5, Shah Alam Market, Circular Road');
    expect(c.place()).not.toBeNull();
    c.type('address', 'Tariq Road');
    expect(c.place()).toBeNull();
    c.type('address', 'shah alam');
    pick();
    c.type('city', 'Karachi');
    expect(c.place()).toBeNull();
    search.search.and.returnValue(of([]));
    const f = open(NewCustomerDialog), box = f.nativeElement.querySelector('dialog') as HTMLDialogElement;
    let closed = 0;
    f.componentInstance.closed.subscribe(() => closed++);
    f.componentInstance.found.set([{ label: 'Lahore', lat: 1, lng: 1 }]);
    f.detectChanges();
    box.dispatchEvent(new Event('cancel', { cancelable: true }));
    f.detectChanges();
    expect([closed, f.componentInstance.found().length]).toEqual([0, 0]);
    box.dispatchEvent(new Event('cancel', { cancelable: true }));
    expect(closed).toBe(1);
    expect(placeText('Multan, Multan District, Punjab, Pakistan', 'city', '')).toBe('Multan');
    expect(placeText('Lahore, Punjab, Pakistan', 'address', 'Lahore')).toBe('Lahore');
  });

  it('uses the new customer as the answer to the question it was opened from', () => {
    const f = open(NewBiltyPage), page = f.componentInstance;
    page.adding.set(true);
    f.detectChanges();
    expect(f.nativeElement.querySelector('cg-new-customer')).not.toBeNull();
    page.added({ id: 5, name: 'Rehman', phone: null, city: 'Multan', address: null, ntn: null, latitude: null, longitude: null });
    f.detectChanges();
    expect([page.adding(), page.d().sender?.id, page.stepProblem()]).toEqual([false, 5, null]);
    expect(f.nativeElement.querySelector('cg-new-customer')).toBeNull();
  });

  it('takes a weight limit above 0 and up to the API limit', () => {
    const f = open(PayloadDialog, { plate: 'TST-2' }), c = f.componentInstance;
    for (const [typed, ok] of [['', false], ['0', false], ['abc', false], ['1,200', true], ['200000', true], ['200001', false]] as const) {
      c.text.set(typed);
      expect(go(f).disabled).withContext(typed).toBe(!ok);
    }
    c.text.set('1,200');
    expect(c.kg()).toBe(1200);
  });

  it('offers everything still on the vehicle, and takes off only what is chosen, where the vehicle is', () => {
    const f = open(UnloadDialog, { bilty: bilty(), now: NOW }), c = f.componentInstance;
    f.detectChanges();
    expect(c.goods().map((g) => g.id)).toEqual([7, 8]);
    expect([...c.chosen()]).toEqual([7]);
    expect(text(f)).toContain('Where the vehicle is now');
    expect(go(f).textContent).toContain('Take off 1 bilty');
    api.unload.and.returnValue(of(undefined));
    c.save();
    expect(api.unload.calls.mostRecent().args).toEqual([3, { biltyIds: [7], place: 'Rohri Bypass, Sukkur', atVehicle: true, latitude: null, longitude: null }]);
    c.toggle(7);
    expect(go(f).disabled).toBeTrue();
  });

  it('does not call an old position "now", and does not choose it', () => {
    const f = open(UnloadDialog, { bilty: bilty({}, position(45)), now: NOW }), c = f.componentInstance;
    f.detectChanges();
    expect(text(f)).toContain('Where the vehicle was last seen');
    expect(text(f)).not.toContain('Where the vehicle is now');
    expect(c.at()).toBeNull();
    expect(go(f).disabled).toBeTrue();
  });

  it('needs a name for a place without one', () => {
    expect(unloadPlace(null, 'x', null)).toBeNull();
    expect(unloadPlace('other', '  ', position(1))).toBeNull();
    expect(unloadPlace('vehicle', '', position(1, null))).toBeNull();
    expect(unloadPlace('vehicle', 'Khairpur yard', position(1, null))).toEqual({ place: 'Khairpur yard', atVehicle: true, latitude: null, longitude: null });
    expect(unloadPlace('other', ' Hyderabad yard ', null)).toEqual({ place: 'Hyderabad yard', atVehicle: false, latitude: null, longitude: null });
    expect(unloadPlace({ place: 'Multan depot', latitude: 30.1, longitude: 71.4 }, '', null)).toEqual({ place: 'Multan depot', atVehicle: false, latitude: 30.1, longitude: 71.4 });
  });

  it('asks who received the goods, shows the freight only when the receiver pays, and sends a double press once', () => {
    const f = open(DeliverDialog, { bilty: bilty() }), c = f.componentInstance, answer = new Subject<void>();
    expect(text(f)).toContain('48,000');
    expect(go(f).disabled).toBeTrue();
    c.name.set(' Abdul ');
    api.deliver.and.returnValue(answer);
    c.save();
    c.save();
    expect(api.deliver).toHaveBeenCalledOnceWith(7, { receivedBy: 'Abdul', phone: null, note: null });
    answer.error(new HttpErrorResponse({ status: 409, error: { message: 'BL-1007 is already delivered.' } }));
    expect(go(f).disabled).toBeFalse();
    expect(text(f)).toContain('BL-1007 is already delivered.');
    expect(text(open(DeliverDialog, { bilty: bilty({ paymentTerm: 'Paid' }) }))).not.toContain('Collect freight');
  });

  it('needs the reason for a cancelled bilty in words when it is another one', () => {
    const f = open(CancelDialog, { bilty: bilty({ status: 'Waiting', vehicle: null }) }), c = f.componentInstance;
    c.picked.set(c.other);
    expect(go(f).disabled).toBeTrue();
    c.text.set(' Wrong city ');
    expect(go(f).disabled).toBeFalse();
    api.cancelBilty.and.returnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { message: 'BL-1007 is on a vehicle. Take the goods off first.' } })));
    c.save();
    expect(api.cancelBilty).toHaveBeenCalledOnceWith(7, 'Wrong city');
    f.detectChanges();
    expect(text(f)).toContain('Take the goods off first.');
  });

  it('puts only what is still on the vehicle on the load sheet, and its totals fit its rows', () => {
    const rows = [onLoad(1, { freight: 48000, paymentTerm: 'ToPay' }), onLoad(2, { freight: 9000, paymentTerm: 'Paid' }), onLoad(3, { freight: 7000, paymentTerm: 'ToPay', onBoard: false })];
    const s = loadSheet(load(rows));
    expect([s.bilties.length, s.packages, s.weight]).toEqual([2, 50, 3700]);
    expect(s.collect).toContain('48,000');
    expect(loadSheet(load(rows, false)).collect).toContain('55,000');
    expect(loadSheet(load([onLoad(1, { freight: 100, paymentTerm: 'ToPay' }), onLoad(2, { freight: 200, paymentTerm: 'ToPay', currencyCode: 'AED' })])).collect).toContain(' + ');
  });
});
