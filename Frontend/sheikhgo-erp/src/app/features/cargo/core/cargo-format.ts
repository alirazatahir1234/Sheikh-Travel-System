import { PositionDto } from '../../../core/models/gps-tracking.model';
import { formatMoney } from '../../../core/subscription/subscription.util';
import { resolveFleetStatus } from '../../../core/utils/gps-status.util';
import { toDate, zonedParts } from '../../../core/utils/zoned-time.util';
import { Freshness, freshness } from '../../../modules/ai/shared/ai-vehicle-card/ai-vehicle-card.util';
import { BiltyDetail, CargoLoad, CargoPosition, CargoVehicle, LoadBilty, TERMS } from './cargo.models';

/* Words and small rules shared by the cargo pages. Pure functions: `now` and the zone come in, so they can be tested. */

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "24 Dec", or "24 Dec 2025" for another year, in the company's time zone. */
export function dayMonth(iso: string | null | undefined, now = new Date(), withYear = false): string {
  const p = zonedParts(iso), n = zonedParts(now);
  if (!p || !n) return '';
  return `${p.day} ${MONTHS[p.month - 1]}${withYear || p.year !== n.year ? ` ${p.year}` : ''}`;
}

export function clock(iso: string | null | undefined): string {
  const p = zonedParts(iso);
  if (!p) return '';
  return `${p.hours % 12 === 0 ? 12 : p.hours % 12}:${String(p.minutes).padStart(2, '0')} ${p.hours < 12 ? 'am' : 'pm'}`;
}

function isToday(iso: string | null | undefined, now: Date): boolean {
  const p = zonedParts(iso), n = zonedParts(now);
  return !!p && !!n && p.year === n.year && p.month === n.month && p.day === n.day;
}

/** "today, 11:00 pm" or "25 Dec, 2:00 am". */
export function whenWords(iso: string | null | undefined, now = new Date()): string {
  return !toDate(iso) ? '' : isToday(iso, now) ? `today, ${clock(iso)}` : `${dayMonth(iso, now)}, ${clock(iso)}`;
}

/** "11:00 pm" today, "25 Dec, 2:00 am" on any other day. */
export function whenShort(iso: string | null | undefined, now = new Date()): string {
  return isToday(iso, now) ? clock(iso) : whenWords(iso, now);
}

export function capital(text: string): string { return text.charAt(0).toUpperCase() + text.slice(1); }

const count = (n: number, one: string) => `${n} ${one}${n === 1 ? '' : 's'}`;

/** "20 seconds ago", "1 minute ago", "3 hours ago". */
export function agoWords(iso: string | null | undefined, now = new Date()): string {
  const d = toDate(iso);
  if (!d) return '';
  const s = Math.max(0, Math.floor((now.getTime() - d.getTime()) / 1000));
  if (s < 60) return `${count(s, 'second')} ago`;
  if (s < 3600) return `${count(Math.floor(s / 60), 'minute')} ago`;
  if (s < 86400) return `${count(Math.floor(s / 3600), 'hour')} ago`;
  return `${count(Math.floor(s / 86400), 'day')} ago`;
}

export function kg(n: number | null | undefined): string {
  return n == null ? '' : `${n.toLocaleString('en-US', { maximumFractionDigits: 2 })} kg`;
}

const ONE: Record<string, string> = { boxes: 'box' };
/** "40 cartons", "1 carton", "1 box". */
export function packs(n: number, packing: string): string {
  return `${n.toLocaleString('en-US')} ${n === 1 ? ONE[packing] ?? packing.replace(/s$/, '') : packing}`;
}

export function bilties(n: number): string { return n === 1 ? '1 bilty' : `${n} bilties`; }

/** A typed number: "1,200" is 1200; empty is null; anything else that is not a number is NaN. */
export function parseAmount(text: string | number | null | undefined): number | null {
  const t = String(text ?? '').replace(/[,\s]/g, '');
  return t === '' ? null : /^\d+(\.\d+)?$/.test(t) ? Number(t) : NaN;
}

/** The same rule as the API: digits, spaces, +, - and brackets. */
export function isPhone(text: string): boolean { return /^[0-9+()\-\s]*$/.test(text); }

/** The city of a place written "Shah Alam Market, Lahore"; a name without a comma stays as it is. */
export function cityOf(place: string): string { return place.split(',').pop()!.trim() || place; }

/** The first two parts of a map address: "Rohri Bypass, Sukkur, Sindh, Pakistan" reads "Rohri Bypass, Sukkur". */
export function shortAddress(address: string | null | undefined): string {
  return (address ?? '').split(',').map((x) => x.trim()).filter(Boolean).slice(0, 2).join(', ');
}

export const money = formatMoney;

/* ---------- where the vehicle is ---------- */

export type VehicleTone = 'moving' | 'stopped' | 'loaded' | 'old';
export interface VehicleState { tone: VehicleTone; label: string; fresh: Freshness; }

const MIN = 60_000;
function longDuration(min: number): string {
  if (min < 60) return `${min} min`;
  const h = Math.floor(min / 60);
  return h < 48 ? `${h} h${min % 60 ? ` ${min % 60} min` : ''}` : `${Math.floor(h / 24)} days`;
}

/** What the goods' vehicle is doing. An old position is never called moving or stopped: only its age is known. */
export function vehicleState(p: CargoPosition | null, hasLeft: boolean, now = new Date()): VehicleState {
  const fresh = freshness(p?.fixAt, now);
  if (!p || fresh !== 'Live') return { tone: 'old', label: p ? fresh : 'No position', fresh };
  if (!hasLeft) return { tone: 'loaded', label: 'Loaded', fresh };
  const status = resolveFleetStatus({ speed: p.speedKmh, ignition: p.ignition ?? undefined, lastUpdated: p.fixAt, hasGps: true }, now.getTime());
  if (status === 'moving' || p.speedKmh >= 5) return { tone: 'moving', label: 'Moving', fresh };
  const since = toDate(p.stoppedSince);
  const min = since ? Math.floor((now.getTime() - since.getTime()) / MIN) : 0;
  return { tone: 'stopped', label: min >= 1 ? `Stopped ${longDuration(min)}` : 'Stopped', fresh };
}

/** One line about the place: "Near Sukkur, 62 km/h, 20 seconds ago". */
export function whereWords(p: CargoPosition | null, hasLeft: boolean, fromPlace: string, now = new Date()): string {
  if (!p) return hasLeft ? 'No position from the tracker yet' : `${fromPlace}, not left yet`;
  const age = agoWords(p.fixAt, now), near = shortAddress(p.address);
  const s = vehicleState(p, hasLeft, now);
  if (s.tone === 'old') return `${near ? `Last seen near ${near}` : 'Last seen'}, ${age}`;
  if (s.tone === 'loaded') return `${fromPlace}, not left yet, ${age}`;
  const what = s.tone === 'moving' ? `${Math.round(p.speedKmh)} km/h` : p.ignition == null ? 'standing' : `engine ${p.ignition ? 'on' : 'off'}`;
  return `${near ? `Near ${near}, ${what}` : capital(what)}, ${age}`;
}

/** A position pushed by the tracking hub, merged over the last one. An older push changes nothing. */
export function mergePosition(prev: CargoPosition | null, p: PositionDto): CargoPosition | null {
  const at = toDate(p.timestamp), before = toDate(prev?.fixAt);
  if (!at || !Number.isFinite(p.latitude) || !Number.isFinite(p.longitude) || (before && at <= before)) return prev;
  const speed = Number(p.speed) || 0;
  return {
    latitude: p.latitude, longitude: p.longitude, speedKmh: speed, heading: p.heading ?? prev?.heading ?? null,
    ignition: p.ignition ?? prev?.ignition ?? null, address: p.address ?? prev?.address ?? null, fixAt: at.toISOString(),
    stoppedSince: speed >= 5 ? null : prev?.stoppedSince ?? at.toISOString(),
  };
}

/* ---------- the list of vehicles ---------- */

/** Finds a vehicle by its number, name, type or driver. */
export function vehicleMatches(v: CargoVehicle, text: string): boolean {
  const t = text.trim().toLowerCase();
  return !t || [v.plate, v.name, v.vehicleType, v.driverName].some((x) => x?.toLowerCase().includes(t));
}

/** "Last trip to Faisalabad, 23 Dec", for a vehicle nobody can see on a map. */
export function lastTrip(v: CargoVehicle, now = new Date()): string {
  return v.lastTo ? `Last trip to ${[v.lastTo, dayMonth(v.lastAt, now)].filter(Boolean).join(', ')}` : 'Not used yet';
}

/** "To Karachi with 2 bilties, since 23 Dec". */
export function busyTrip(v: CargoVehicle, now = new Date()): string {
  const since = dayMonth(v.busySince, now);
  return `To ${v.busyTo ?? 'its last stop'}${v.busyBilties ? ` with ${bilties(v.busyBilties)}` : ''}${since ? `, since ${since}` : ''}`;
}

/* ---------- a loaded vehicle ---------- */

/** The bilties still on it, the nearest drop first. */
export function onBoard(load: CargoLoad): LoadBilty[] {
  return load.bilties.filter((b) => b.onBoard)
    .sort((a, b) => (a.kmLeft ?? Infinity) - (b.kmLeft ?? Infinity) || a.biltyNo.localeCompare(b.biltyNo));
}

/** "Lahore to Karachi": from where it was loaded to its last drop. */
export function loadRoute(load: CargoLoad): string {
  const last = onBoard(load).at(-1) ?? load.bilties.at(-1);
  return last ? `${cityOf(load.fromPlace)} to ${last.destinationCity}` : cityOf(load.fromPlace);
}

/** When one bilty on a vehicle arrives, or why that is not known. */
export function arrivalWords(b: { expectedAt: string | null; kmLeft: number | null }, hasLeft: boolean, now = new Date()): string {
  if (!hasLeft) return 'Not left yet';
  if (b.expectedAt) return whenShort(b.expectedAt, now);
  return b.kmLeft != null ? `${Math.round(b.kmLeft)} km left` : 'No time yet';
}

/* ---------- one bilty's journey ---------- */

export interface JourneyStep { key: string; title: string; sub: string; when: string; state: 'done' | 'now' | 'old' | 'next' | 'stopped'; }

/** What has happened, what is happening now and what comes next, in order. Without GPS, being loaded is the last thing known. */
export function journeySteps(b: BiltyDetail, now = new Date(), tracked = true): JourneyStep[] {
  const all = (n: number | null) => (n == null ? '' : `${n} of ${packs(b.packageCount, b.packing)}`);
  const steps: JourneyStep[] = b.events.map((e) => {
    const step = { key: `e${e.id}`, sub: '', when: capital(whenWords(e.occurredAt, now)), state: 'done' as JourneyStep['state'] };
    switch (e.eventType) {
      case 'Created': return { ...step, title: 'Bilty made' };
      case 'Edited': return { ...step, title: 'Bilty changed' };
      case 'Loaded': return { ...step, title: `Loaded on ${e.vehiclePlate ?? 'a vehicle'}`, sub: `${all(e.packageCount)} loaded` };
      case 'Left': return { ...step, title: `Left ${cityOf(e.place ?? b.originCity)}` };
      case 'Reached': return { ...step, title: `Reached ${cityOf(e.place ?? b.destinationCity)}` };
      case 'Unloaded': return { ...step, title: `Taken off at ${e.place ?? 'a stop'}`, sub: `${all(e.packageCount)} taken off` };
      case 'Delivered': return { ...step, title: 'Delivered', sub: [b.receivedBy ? `Received by ${b.receivedBy}` : '', b.deliveryNote ? `Note: ${b.deliveryNote}` : ''].filter(Boolean).join('. ') };
      default: return { ...step, title: 'Cancelled', sub: b.cancelReason ?? '', state: 'stopped' };
    }
  });
  if (b.status === 'Delivered' || b.status === 'Cancelled') return steps;

  const v = b.vehicle;
  if (!v) steps.push({ key: 'now', title: `Waiting at ${b.currentPlace}`, sub: '', when: '', state: 'now' });
  else if (!tracked) {
    const loaded = b.events.filter((e) => e.eventType === 'Loaded').at(-1), step = steps.find((s) => s.key === `e${loaded?.id}`);
    if (step) step.state = 'now';
  }
  else if (v.hasLeft) {
    const s = vehicleState(v.position, true, now), near = shortAddress(v.position?.address);
    if (s.tone === 'old') steps.push({
      key: 'now', title: near ? `Last seen near ${near}` : v.position ? 'Last seen on the way' : 'On the way',
      sub: v.position ? '' : 'No position from the tracker yet', when: v.position ? capital(agoWords(v.position.fixAt, now)) : '', state: 'old',
    });
    else steps.push({
      key: 'now', title: near ? `Near ${near} now` : 'On the way now',
      sub: s.tone === 'moving' ? `Moving at ${Math.round(v.position!.speedKmh)} km/h` : s.label, when: 'Live', state: 'now',
    });
  }
  steps.push({
    key: 'next', title: b.destinationCity, state: 'next',
    when: tracked && v?.hasLeft && v.expectedAt ? `Expected ${whenShort(v.expectedAt, now)}` : '',
    sub: b.paymentTerm === 'ToPay' && b.freight > 0 ? `Collect ${money(b.freight, b.currencyCode)} from the receiver` : tracked ? '' : `${TERMS[b.paymentTerm].label}, nothing to collect`,
  });
  return steps;
}
