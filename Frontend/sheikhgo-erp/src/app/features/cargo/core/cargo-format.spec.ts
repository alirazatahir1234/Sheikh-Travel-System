import { activeTimeZone, setActiveTimeZone } from '../../../core/utils/zoned-time.util';
import {
  agoWords, arrivalWords, cityOf, dayMonth, journeySteps, kg, loadRoute, mergePosition, onBoard, packs, parseAmount, shortAddress, vehicleState,
  whenShort, whenWords, whereWords,
} from './cargo-format';
import { BiltyDetail, CargoLoad, CargoPosition, LoadBilty } from './cargo.models';

const NOW = new Date('2026-12-24T12:00:00Z'); // 5:00 pm in Karachi
const at = (minutesAgo: number) => new Date(NOW.getTime() - minutesAgo * 60_000).toISOString();

const position = (over: Partial<CargoPosition> = {}): CargoPosition => ({
  latitude: 27.7, longitude: 68.85, speedKmh: 62, heading: 200, ignition: true, address: 'Rohri Bypass, Sukkur, Sindh, Pakistan', fixAt: at(0.4), stoppedSince: null, ...over,
});

const loadBilty = (over: Partial<LoadBilty>): LoadBilty => ({
  id: 1, biltyNo: 'BL-1001', packing: 'cartons', packageCount: 40, weightKg: 3200, destinationCity: 'Karachi', destinationAddress: null,
  destinationLatitude: null, destinationLongitude: null, receiverName: 'R', receiverPhone: null, freight: 0, currencyCode: 'PKR', paymentTerm: 'ToPay',
  onBoard: true, kmLeft: null, expectedAt: null, ...over,
});

const bilty = (over: Partial<BiltyDetail> = {}): BiltyDetail => ({
  id: 7, biltyNo: 'BL-1048', publicCode: 'abc', status: 'OnTheWay', createdAt: at(1500), senderPartyId: 1, senderName: 'S', senderPhone: null, senderNtn: null,
  originCity: 'Lahore', originAddress: null, originLatitude: null, originLongitude: null, receiverPartyId: 2, receiverName: 'R', receiverPhone: null, receiverNtn: null,
  destinationCity: 'Karachi', destinationAddress: null, destinationLatitude: 24.9, destinationLongitude: 67, currentPlace: 'Shah Alam Market, Lahore', goods: 'cloth',
  packing: 'cartons', packageCount: 40, weightKg: 3200, goodsValue: null, reason: 'Sale', freight: 48000, currencyCode: 'PKR', paymentTerm: 'ToPay', deliveredAt: null,
  receivedBy: null, receivedByPhone: null, deliveryNote: null, cancelledAt: null, cancelReason: null, canEdit: false,
  company: { name: 'Demo Logistics', phone: null, address: null, taxNumber: null },
  events: [
    { id: 1, eventType: 'Created', place: 'Shah Alam Market, Lahore', vehiclePlate: null, packageCount: 40, note: null, occurredAt: at(1500) },
    { id: 2, eventType: 'Loaded', place: 'Shah Alam Market, Lahore', vehiclePlate: 'LES-4821', packageCount: 40, note: null, occurredAt: at(1200) },
    { id: 3, eventType: 'Left', place: 'Shah Alam Market, Lahore', vehiclePlate: 'LES-4821', packageCount: null, note: null, occurredAt: at(1100) },
  ],
  movements: [], vehicle: {
    loadId: 3, vehicleId: 9, vehiclePlate: 'LES-4821', vehicleType: 'Truck', driverName: 'Test Driver', driverPhone: null, hasLeft: true, position: position(),
    kmLeft: 490, expectedAt: '2026-12-24T18:00:00Z',
  }, ...over,
});

describe('cargo words', () => {
  let zone: string;
  beforeEach(() => { zone = activeTimeZone(); setActiveTimeZone('Asia/Karachi'); });
  afterEach(() => setActiveTimeZone(zone));

  it('says the day in the company time zone, not in UTC', () => {
    expect(whenWords('2026-12-24T18:00:00Z', NOW)).toBe('today, 11:00 pm');
    expect(whenWords('2026-12-24T21:00:00Z', NOW)).toBe('25 Dec, 2:00 am');
    expect(whenShort('2026-12-24T14:30:00Z', NOW)).toBe('7:30 pm');
    expect(whenShort('2026-12-24T21:00:00Z', NOW)).toBe('25 Dec, 2:00 am');
    expect(dayMonth('2025-12-31T20:00:00Z', NOW)).toBe('1 Jan');
    expect(dayMonth('2025-11-30T20:00:00Z', NOW)).toBe('1 Dec 2025');
    expect(whenWords(null, NOW)).toBe('');
  });

  it('writes ages, weights and packages in words', () => {
    expect(agoWords(at(20 / 60), NOW)).toBe('20 seconds ago');
    expect(agoWords(at(1), NOW)).toBe('1 minute ago');
    expect(agoWords(at(130), NOW)).toBe('2 hours ago');
    expect(agoWords(at(3000), NOW)).toBe('2 days ago');
    expect(kg(3200)).toBe('3,200 kg');
    expect(packs(40, 'cartons')).toBe('40 cartons');
    expect(packs(1, 'boxes')).toBe('1 box');
    expect(packs(1, 'crates')).toBe('1 crate');
    expect(cityOf('Shah Alam Market, Lahore')).toBe('Lahore');
    expect(cityOf('Lahore yard')).toBe('Lahore yard');
    expect(shortAddress('Rohri Bypass, Sukkur, Sindh, Pakistan')).toBe('Rohri Bypass, Sukkur');
  });

  it('reads typed amounts and never guesses', () => {
    expect(parseAmount('1,250,000')).toBe(1250000);
    expect(parseAmount(' 12.5 ')).toBe(12.5);
    expect(parseAmount('')).toBeNull();
    for (const bad of ['12a', '-5', '1e3', '.']) expect(parseAmount(bad)).withContext(bad).toBeNaN();
  });
});

describe('what the vehicle is doing', () => {
  it('names a live vehicle by its movement', () => {
    expect(vehicleState(position(), true, NOW)).toEqual({ tone: 'moving', label: 'Moving', fresh: 'Live' });
    expect(vehicleState(position({ speedKmh: 0, stoppedSince: at(18) }), true, NOW).label).toBe('Stopped 18 min');
    expect(vehicleState(position({ speedKmh: 0, stoppedSince: at(125) }), true, NOW).label).toBe('Stopped 2 h 5 min');
    expect(vehicleState(position({ speedKmh: 0 }), false, NOW)).toEqual({ tone: 'loaded', label: 'Loaded', fresh: 'Live' });
    expect(whereWords(position(), true, 'Lahore yard', NOW)).toBe('Near Rohri Bypass, Sukkur, 62 km/h, 24 seconds ago');
    expect(whereWords(position({ speedKmh: 0 }), true, 'Lahore yard', NOW)).toContain('engine on');
  });

  it('never calls an old position moving, stopped or live', () => {
    const old = position({ fixAt: at(120) });
    expect(vehicleState(old, true, NOW)).toEqual({ tone: 'old', label: 'Offline', fresh: 'Offline' });
    expect(vehicleState(position({ fixAt: at(10) }), true, NOW).label).toBe('Stale');
    expect(whereWords(old, true, 'Lahore yard', NOW)).toBe('Last seen near Rohri Bypass, Sukkur, 2 hours ago');
    expect(whereWords(old, true, 'Lahore yard', NOW)).not.toContain('km/h');
    expect(whereWords(null, true, 'Lahore yard', NOW)).toBe('No position from the tracker yet');
  });

  it('takes a pushed position only when it is newer', () => {
    const now = position({ fixAt: at(5) });
    const push = (minutesAgo: number, speed: number) => ({ id: 1, vehicleId: 9, latitude: 26, longitude: 68, speed, timestamp: at(minutesAgo) });
    expect(mergePosition(now, push(6, 40))).toBe(now);
    const next = mergePosition(now, push(1, 0))!;
    expect([next.latitude, next.speedKmh, next.fixAt, next.stoppedSince]).toEqual([26, 0, at(1), at(1)]);
    expect(next.address).toBe(now.address);
    expect(mergePosition(null, push(1, 30))!.stoppedSince).toBeNull();
  });
});

describe('a load and a journey', () => {
  let zone: string;
  beforeEach(() => { zone = activeTimeZone(); setActiveTimeZone('Asia/Karachi'); });
  afterEach(() => setActiveTimeZone(zone));

  it('lists what is still on board, nearest drop first, and names the route by the last drop', () => {
    const load = { fromPlace: 'Shah Alam Market, Lahore', bilties: [
      loadBilty({ id: 1, kmLeft: 490 }), loadBilty({ id: 2, biltyNo: 'BL-1002', destinationCity: 'Hyderabad', kmLeft: 330 }), loadBilty({ id: 3, destinationCity: 'Multan', onBoard: false }),
    ] } as CargoLoad;
    expect(onBoard(load).map((b) => b.id)).toEqual([2, 1]);
    expect(loadRoute(load)).toBe('Lahore to Karachi');
  });

  it('gives an arrival time only when there is one', () => {
    expect(arrivalWords({ expectedAt: '2026-12-24T14:30:00Z', kmLeft: 300 }, true, NOW)).toBe('7:30 pm');
    expect(arrivalWords({ expectedAt: '2026-12-24T14:30:00Z', kmLeft: 300 }, false, NOW)).toBe('Not left yet');
    expect(arrivalWords({ expectedAt: null, kmLeft: 299.6 }, true, NOW)).toBe('300 km left');
    expect(arrivalWords({ expectedAt: null, kmLeft: null }, true, NOW)).toBe('No time yet');
  });

  it('puts what happened, what happens now and what comes next in order', () => {
    const steps = journeySteps(bilty(), NOW);
    expect(steps.map((s) => s.title)).toEqual(['Bilty made', 'Loaded on LES-4821', 'Left Lahore', 'Near Rohri Bypass, Sukkur now', 'Karachi']);
    expect(steps.map((s) => s.state)).toEqual(['done', 'done', 'done', 'now', 'next']);
    expect(steps[1].sub).toBe('40 of 40 cartons loaded');
    expect(steps[3].sub).toBe('Moving at 62 km/h');
    expect([steps[4].when, steps[4].sub]).toEqual(['Expected 11:00 pm', 'Collect Rs. 48,000 from the receiver']);
  });

  it('does not say Live for an old position', () => {
    const b = bilty();
    const now = journeySteps({ ...b, vehicle: { ...b.vehicle!, position: position({ fixAt: at(200) }) } }, NOW).find((s) => s.key === 'now')!;
    expect(now.state).toBe('old');
    expect([now.title, now.when, now.sub]).toEqual(['Last seen near Rohri Bypass, Sukkur', '3 hours ago', '']);
  });

  it('ends with the delivery', () => {
    const b = bilty({ status: 'Delivered', receivedBy: 'Test Receiver', vehicle: null });
    b.events.push({ id: 4, eventType: 'Delivered', place: 'Karachi', vehiclePlate: null, packageCount: 40, note: null, occurredAt: at(1) });
    const steps = journeySteps(b, NOW);
    expect(steps.at(-1)).toEqual(jasmine.objectContaining({ title: 'Delivered', sub: 'Received by Test Receiver', state: 'done' }));
  });
});
