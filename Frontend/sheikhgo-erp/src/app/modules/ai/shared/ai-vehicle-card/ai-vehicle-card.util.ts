import { AiAnswerAction, AiVehicleCardStatus } from '../../../../core/services/ai-platform.service';

export interface CardStatusMeta {
  label: string;
  fg: string;
  bg: string;
}

/** Same colours as the fleet live status (features/fleet-v2/core/format.ts STATUS). */
export const CARD_STATUS: Record<AiVehicleCardStatus, CardStatusMeta> = {
  Moving: { label: 'Moving', fg: '#15803D', bg: '#DCFCE7' },
  Idle: { label: 'Idle', fg: '#B45309', bg: '#FEF3C7' },
  Parked: { label: 'Parked', fg: '#1D4ED8', bg: '#DBEAFE' },
  Offline: { label: 'Offline', fg: '#475569', bg: '#E2E8F0' },
  SOS: { label: 'SOS', fg: '#B91C1C', bg: '#FEE2E2' },
  Unknown: { label: 'Unknown', fg: '#475569', bg: '#E2E8F0' }
};

export function cardStatusMeta(status: string | null | undefined): CardStatusMeta {
  return CARD_STATUS[(status ?? 'Unknown') as AiVehicleCardStatus] ?? CARD_STATUS.Unknown;
}

/** "just now", "12 min ago", "5 h ago", "5 h 20 min ago", "2 days ago"; "" when unknown. */
export function agoLabel(utcIso: string | null | undefined, now: Date = new Date()): string {
  if (!utcIso) return '';
  const iso = /[zZ]|[+-]\d{2}:\d{2}$/.test(utcIso) ? utcIso : `${utcIso}Z`;
  const then = new Date(iso).getTime();
  if (Number.isNaN(then)) return '';
  const min = Math.max(0, Math.floor((now.getTime() - then) / 60_000));
  if (min < 1) return 'just now';
  if (min < 60) return `${min} min ago`;
  const hours = Math.floor(min / 60);
  if (hours < 24) {
    const rest = min % 60;
    return rest ? `${hours} h ${rest} min ago` : `${hours} h ago`;
  }
  const days = Math.floor(hours / 24);
  return `${days} day${days === 1 ? '' : 's'} ago`;
}

export function ignitionLabel(ignition: boolean | null | undefined): string {
  return ignition === true ? 'On' : ignition === false ? 'Off' : '—';
}

export function speedLabel(speedKmh: number | null | undefined): string {
  return typeof speedKmh === 'number' && Number.isFinite(speedKmh) ? `${Math.round(speedKmh)} km/h` : '—';
}

const ACTION_ICONS: Record<string, string> = {
  live_map: 'my_location',
  playback: 'history',
  alerts: 'notifications',
  assign_trip: 'alt_route'
};

/** The buttons the card shows, in this order (the design has three; alerts stay on the live map). */
export const CARD_BUTTONS = ['live_map', 'playback', 'assign_trip'] as const;

/** "32.2614°N, 74.6613°E"; "" without a position. */
export function coordinatesLabel(lat: number | null | undefined, lng: number | null | undefined): string {
  if (typeof lat !== 'number' || typeof lng !== 'number' || !Number.isFinite(lat) || !Number.isFinite(lng)) return '';
  const ns = lat < 0 ? 'S' : 'N';
  const ew = lng < 0 ? 'W' : 'E';
  return `${Math.abs(lat).toFixed(4)}°${ns}, ${Math.abs(lng).toFixed(4)}°${ew}`;
}

/** First `parts` comma-separated pieces of an address: "Pasrur, Punjab, Pakistan" → "Pasrur" / "Pasrur, Punjab". */
export function placeLabel(address: string | null | undefined, parts: number): string {
  if (!address) return '';
  return address
    .split(',')
    .map(p => p.trim())
    .filter(Boolean)
    .slice(0, parts)
    .join(', ');
}

/** "Ahmed Khan" → "AK"; "Ahmed" → "AH"; "" when no name. */
export function initials(name: string | null | undefined): string {
  const words = (name ?? '').trim().split(/\s+/).filter(Boolean);
  if (!words.length) return '';
  if (words.length === 1) return words[0].slice(0, 2).toUpperCase();
  return (words[0][0] + words[words.length - 1][0]).toUpperCase();
}

/** Digits and a leading + only, for a tel: link; "" when nothing dialable is left. */
export function telHref(phone: string | null | undefined): string {
  const clean = (phone ?? '').trim().replace(/(?!^\+)[^\d]/g, '');
  return /\d{5,}/.test(clean) ? `tel:${clean}` : '';
}

/** Google Maps at the vehicle's position, opened in a new tab by the user. */
export function externalMapUrl(lat: number, lng: number): string {
  return `https://www.google.com/maps/search/?api=1&query=${lat.toFixed(6)},${lng.toFixed(6)}`;
}

export function actionIcon(a: AiAnswerAction): string {
  return ACTION_ICONS[a.kind] ?? 'open_in_new';
}

/** Only in-app routes are followed; anything else from the server is dropped. */
export function isSafeRoute(route: string | null | undefined): boolean {
  return typeof route === 'string' && /^\/[a-z0-9\-/]*$/i.test(route) && !route.startsWith('//');
}

export type Freshness = 'Live' | 'Stale' | 'Offline';

/** Telemetry freshness (ERP rule): Live < 5 min, Stale 5–30 min, Offline > 30 min or unknown. */
export function freshness(utcIso: string | null | undefined, now: Date = new Date()): Freshness {
  if (!utcIso) return 'Offline';
  const iso = /[zZ]|[+-]\d{2}:\d{2}$/.test(utcIso) ? utcIso : `${utcIso}Z`;
  const then = new Date(iso).getTime();
  if (Number.isNaN(then)) return 'Offline';
  const min = (now.getTime() - then) / 60_000;
  return min < 5 ? 'Live' : min <= 30 ? 'Stale' : 'Offline';
}
