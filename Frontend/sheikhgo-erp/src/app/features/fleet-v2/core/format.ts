import { Pipe, PipeTransform } from '@angular/core';
import { activeTimeZone, fromZonedDateTimeLocal, toZonedDateTimeLocal } from '../../../core/utils/zoned-time.util';
import { AssignmentType, BarKind, DocumentState, DriverAvailability, LiveStatus, VehicleLive } from './models';

/* ---------- status meta (colours from the design) ---------- */
export interface StatusMeta { label: string; fg: string; bg: string; }
export const STATUS: Record<LiveStatus, StatusMeta> = {
  Moving: { label: 'Moving', fg: '#15803D', bg: '#DCFCE7' },
  Idle: { label: 'Idle', fg: '#B45309', bg: '#FEF3C7' },
  Parked: { label: 'Parked', fg: '#1D4ED8', bg: '#DBEAFE' },
  Offline: { label: 'Offline', fg: '#475569', bg: '#E2E8F0' },
  NoGps: { label: 'No GPS', fg: '#B91C1C', bg: '#FEE2E2' },
};
export const STATUS_ORDER: LiveStatus[] = ['Moving', 'Idle', 'Parked', 'Offline', 'NoGps'];

export const DUTY: Record<DriverAvailability, { label: string; fg: string; bg: string; dot: string }> = {
  OnTrip: { label: 'On trip', fg: '#166534', bg: '#DCFCE7', dot: '#16A34A' },
  Available: { label: 'Available', fg: '#0E3D3A', bg: '#CCFBF1', dot: '#0FAF9F' },
  OffDuty: { label: 'Off duty', fg: '#33433F', bg: '#EEF2F1', dot: '#94A3B8' },
};

export const BAR: Record<BarKind, { bg: string; fg: string; border: string }> = {
  perm: { bg: '#0E3D3A', fg: '#FFFFFF', border: '0' },
  temp: { bg: '#0B7A70', fg: '#FFFFFF', border: '0' },
  trip: { bg: '#1D4ED8', fg: '#FFFFFF', border: '0' },
  rent: { bg: '#6D28D9', fg: '#FFFFFF', border: '0' },
  over: { bg: '#FEE2E2', fg: '#991B1B', border: '2px dashed #B91C1C' },
  ghost: { bg: '#FFFFFF', fg: '#0B7A70', border: '1px dashed #0B7A70' },
  block: { bg: '#F1F5F4', fg: '#5B6B69', border: '1px dashed #9FB7B3' },
};

export const TYPE_LABEL: Record<AssignmentType, string> = {
  Permanent: 'Permanent', Temporary: 'Temporary', Trip: 'Trip', Rental: 'Rental', Transfer: 'Transfer', Manual: 'Manual',
};

export const DOC_STATE: Record<DocumentState, { label: string; cls: string }> = {
  Missing: { label: '+ Upload', cls: '' },
  Valid: { label: 'Valid', cls: 'ok' },
  ExpiringSoon: { label: 'Expiring', cls: 'warn' },
  Expired: { label: 'Expired', cls: 'bad' },
  PendingVerification: { label: 'Pending', cls: 'warn' },
};

/* ---------- time formatting ---------- */
export function minutesBetween(a: string | Date, b: string | Date = new Date()): number {
  return Math.max(0, Math.floor((new Date(b).getTime() - new Date(a).getTime()) / 60000));
}

/** "10 s ago", "1 min ago", "3 h ago" */
export function ago(iso?: string | null, now = Date.now()): string {
  if (!iso) return '—';
  const s = Math.max(0, Math.floor((now - new Date(iso).getTime()) / 1000));
  if (s < 60) return `${s} s ago`;
  if (s < 3600) return `${Math.floor(s / 60)} min ago`;
  if (s < 86400) return `${Math.floor(s / 3600)} h ago`;
  return `${Math.floor(s / 86400)} d ago`;
}

/** "38 min", "1 h 05 min", "3 h" */
export function dur(min: number): string {
  if (min < 60) return `${Math.max(0, Math.floor(min))} min`;
  const h = Math.floor(min / 60), m = Math.floor(min % 60);
  return m === 0 ? `${h} h` : `${h} h ${String(m).padStart(2, '0')} min`;
}

/** "Parked 12 min" / "No tracker" — pill under the plate. */
export function sinceLabel(v: VehicleLive, now = Date.now()): string {
  if (v.status === 'NoGps') return 'No tracker';
  const label = STATUS[v.status].label;
  return v.statusSinceUtc ? `${label} ${dur(minutesBetween(v.statusSinceUtc, new Date(now)))}` : label;
}

export function speedText(v: VehicleLive): string {
  if (v.status === 'NoGps') return '—';
  return `${Math.round(v.status === 'Moving' ? v.speedKmh ?? 0 : 0)} km/h`;
}

export function km(n?: number | null): string { return n == null ? '—' : `${Math.round(n).toLocaleString('en-US')} km`; }
export function ignitionText(v?: boolean | null): string { return v == null ? '—' : v ? 'On' : 'Off'; }
export function coords(lat?: number | null, lng?: number | null, dp = 4): string {
  return lat == null || lng == null ? '—' : `${lat.toFixed(dp)}, ${lng.toFixed(dp)}`;
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
/** Format in the company time zone (TenantTimeService / zoned-time.util), never the browser zone. */
export function fmtDate(iso?: string | null, opts: 'd MMM' | 'd MMM yyyy' | 'd MMM, h:mm a' | 'h:mm a' | 'HH:mm' | 'MMM yyyy' = 'd MMM yyyy', tz = activeTimeZone()): string {
  if (!iso) return '—';
  const d = new Date(iso);
  const parts = new Intl.DateTimeFormat('en-GB', { timeZone: tz, year: 'numeric', month: 'numeric', day: 'numeric', hour: 'numeric', minute: '2-digit', hour12: false })
    .formatToParts(d).reduce<Record<string, string>>((a, p) => (a[p.type] = p.value, a), {});
  const day = Number(parts['day']), mon = MONTHS[Number(parts['month']) - 1], yr = parts['year'];
  const H = Number(parts['hour']) % 24, mm = parts['minute'];
  const h12 = `${H % 12 === 0 ? 12 : H % 12}:${mm} ${H < 12 ? 'AM' : 'PM'}`;
  switch (opts) {
    case 'd MMM': return `${String(day).padStart(2, '0')} ${mon}`;
    case 'd MMM, h:mm a': return `${day} ${mon}, ${h12}`;
    case 'h:mm a': return h12;
    case 'HH:mm': return `${String(H).padStart(2, '0')}:${mm}`;
    case 'MMM yyyy': return `${mon} ${yr}`;
    default: return `${day} ${mon} ${yr}`;
  }
}

/** Local datetime string for <input type="datetime-local"> in the company zone. */
export function toLocalInput(iso: string, tz = activeTimeZone()): string { return toZonedDateTimeLocal(iso, tz); }

/** Inverse of toLocalInput, DST-safe (company zone → UTC ISO). */
export function fromLocalInput(v: string, tz = activeTimeZone()): string {
  return (fromZonedDateTimeLocal(v, tz) ?? new Date(v)).toISOString();
}

@Pipe({ name: 'ago', pure: false })
export class AgoPipe implements PipeTransform { transform(v?: string | null): string { return ago(v); } }

@Pipe({ name: 'sgDate', pure: false })
export class SgDatePipe implements PipeTransform {
  transform(v?: string | null, fmt: Parameters<typeof fmtDate>[1] = 'd MMM yyyy'): string { return fmtDate(v, fmt); }
}

@Pipe({ name: 'km' })
export class KmPipe implements PipeTransform { transform(v?: number | null): string { return km(v); } }

@Pipe({ name: 'dur' })
export class DurPipe implements PipeTransform { transform(v: number): string { return dur(v); } }

export function initials(name?: string | null): string {
  if (!name) return '?';
  const p = name.split(/\s+/).filter(Boolean);
  return p.length === 1 ? p[0].slice(0, 2).toUpperCase() : (p[0][0] + p[p.length - 1][0]).toUpperCase();
}

export function downloadBlob(blob: Blob, filename: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url; a.download = filename; a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
