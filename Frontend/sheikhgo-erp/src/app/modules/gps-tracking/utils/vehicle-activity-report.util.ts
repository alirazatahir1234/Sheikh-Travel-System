import { DateInput, toDate, zonedParts, zoneOffsetMinutes } from '../../../core/utils/zoned-time.util';
import {
  ReportDay,
  ReportPositionRow,
  ReportRoutePoint,
  ReportTrip,
  ReportTripDay
} from '../../../core/models/gps-tracking.model';

/**
 * Pure helpers for the Vehicle Activity Report page: the report's own date and number formats
 * (24-hour, "28 Oct 2026, 16:09", as the design shows them), dealing table rows out to fixed-size
 * pages, and fitting the route into the overview map. No figure is worked out here: totals,
 * averages and counts come from the API.
 */

// ---- page geometry: A4 landscape at 96 dpi, the size the design is drawn at ------------------------

export const REPORT_LAYOUT = {
  pageWidth: 1123,
  pageHeight: 794,
  padTop: 36,
  padBottom: 28,
  padX: 48,
  /** Vertical gap between the blocks of a page. */
  gap: 14,
  /** Header of pages 2 and later: eyebrow + title (44) over the 10px gap and the 3px rule. */
  sectionHeader: 57,
  footer: 17,
  /** The pill line under the header on the first page of a section. */
  pill: 25,
  /** A one-line legend under a table. */
  legend: 17,
  /** The two-line legend under the position log. */
  logLegend: 36,
  /** Heading above each table on the Stops & events page, with the gap under it. */
  columnHeading: 21,
  columnGap: 8,
  /** Space between the two columns of the Stops & events page. */
  columnsGap: 20
} as const;

/** Height left on a section page between its header and its footer. */
export function sectionBodyHeight(): number {
  const l = REPORT_LAYOUT;
  return l.pageHeight - l.padTop - l.padBottom - l.sectionHeader - l.gap - l.gap - l.footer;
}

/** Width of a page's content, and of one column of the Stops & events page. */
export function contentWidth(): number {
  return REPORT_LAYOUT.pageWidth - 2 * REPORT_LAYOUT.padX;
}

export function columnWidth(): number {
  return (contentWidth() - REPORT_LAYOUT.columnsGap) / 2;
}

// ---- dates and numbers ---------------------------------------------------------------------------

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
const pad = (n: number) => String(n).padStart(2, '0');

/** "07:01" */
export function reportTime(value: DateInput, zone?: string | null): string {
  const p = zonedParts(value, zone);
  return p ? `${pad(p.hours)}:${pad(p.minutes)}` : '—';
}

/** "26 Nov" */
export function reportDate(value: DateInput, zone?: string | null): string {
  const p = zonedParts(value, zone);
  return p ? `${pad(p.day)} ${MONTHS[p.month - 1]}` : '—';
}

/** "26 Nov 08:42" */
export function reportDateTime(value: DateInput, zone?: string | null): string {
  const p = zonedParts(value, zone);
  return p ? `${pad(p.day)} ${MONTHS[p.month - 1]} ${pad(p.hours)}:${pad(p.minutes)}` : '—';
}

/** "28 Oct 2026, 16:09" */
export function reportDateTimeLong(value: DateInput, zone?: string | null): string {
  const p = zonedParts(value, zone);
  return p ? `${pad(p.day)} ${MONTHS[p.month - 1]} ${p.year}, ${pad(p.hours)}:${pad(p.minutes)}` : '—';
}

/** Local day key (yyyy-MM-dd) of an instant in a zone. */
export function reportDayKeyOf(value: DateInput, zone?: string | null): string {
  const p = zonedParts(value, zone);
  return p ? `${p.year}-${pad(p.month)}-${pad(p.day)}` : '';
}

interface DayKeyParts {
  year: number;
  month: number;
  day: number;
}

function parseDayKey(dateKey: string): DayKeyParts | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec((dateKey ?? '').trim());
  return m ? { year: +m[1], month: +m[2], day: +m[3] } : null;
}

/** A local day key as "26 Nov", or "Thu, 30 Oct 2026". A calendar date: never shifted by a zone. */
export function reportDayKey(dateKey: string, style: 'short' | 'long' = 'short'): string {
  const d = parseDayKey(dateKey);
  if (!d) return dateKey;
  const short = `${pad(d.day)} ${MONTHS[d.month - 1]}`;
  if (style === 'short') return short;
  const weekday = WEEKDAYS[new Date(Date.UTC(d.year, d.month - 1, d.day)).getUTCDay()];
  return `${weekday}, ${short} ${d.year}`;
}

/** "28 Oct" · "28–29 Oct" · "30 Oct – 02 Nov" */
export function reportDayRange(fromKey: string, toKey: string): string {
  const a = parseDayKey(fromKey);
  const b = parseDayKey(toKey);
  if (!a || !b) return fromKey;
  if (fromKey === toKey) return reportDayKey(fromKey);
  if (a.year === b.year && a.month === b.month) return `${pad(a.day)}–${pad(b.day)} ${MONTHS[a.month - 1]}`;
  return `${reportDayKey(fromKey)} – ${reportDayKey(toKey)}`;
}

/** The period as days: "28 Oct – 27 Nov 2026", or "28 Dec 2026 – 03 Jan 2027". */
export function reportPeriodDays(from: DateInput, to: DateInput, zone?: string | null): string {
  const a = zonedParts(from, zone);
  const b = zonedParts(to, zone);
  if (!a || !b) return '—';
  const start = `${pad(a.day)} ${MONTHS[a.month - 1]}`;
  const end = `${pad(b.day)} ${MONTHS[b.month - 1]} ${b.year}`;
  if (a.year === b.year && a.month === b.month && a.day === b.day) return end;
  return a.year === b.year ? `${start} – ${end}` : `${start} ${a.year} – ${end}`;
}

/** "52m" · "1h 41m" · "2h 04m" · "15h" */
export function reportDuration(totalMinutes: number): string {
  const minutes = Math.max(0, Math.round(Number(totalMinutes) || 0));
  if (minutes < 60) return `${minutes}m`;
  const hours = Math.floor(minutes / 60);
  const rest = minutes % 60;
  return rest ? `${hours}h ${pad(rest)}m` : `${hours}h`;
}

/** Whole hours of a duration, for the summary cards and data gaps: 10,020 min → "167". */
export function reportHours(totalMinutes: number): string {
  return formatNumber(Math.round((Number(totalMinutes) || 0) / 60), 0);
}

/** "2,248.8" */
export function formatNumber(value: number | null | undefined, digits = 1): string {
  // A missing figure is a dash, never "0.0" (Number(null) is 0).
  const n = value == null ? NaN : Number(value);
  if (!Number.isFinite(n)) return '—';
  return n.toLocaleString('en-US', { minimumFractionDigits: digits, maximumFractionDigits: digits });
}

/** "UTC+05:00" for the zone at that instant. */
export function zoneOffsetLabel(zone: string | null | undefined, at: DateInput = new Date()): string {
  const minutes = zoneOffsetMinutes(toDate(at) ?? new Date(), zone);
  const sign = minutes < 0 ? '−' : '+';
  const abs = Math.abs(minutes);
  return `UTC${sign}${pad(Math.floor(abs / 60))}:${pad(abs % 60)}`;
}

const COMPASS = ['N', 'NNE', 'NE', 'ENE', 'E', 'ESE', 'SE', 'SSE', 'S', 'SSW', 'SW', 'WSW', 'W', 'WNW', 'NW', 'NNW'];

/** "NNW 341°"; "—" without a heading. */
export function compassLabel(heading: number | null | undefined): string {
  if (heading == null || !Number.isFinite(Number(heading))) return '—';
  const degrees = ((Math.round(Number(heading)) % 360) + 360) % 360;
  return `${COMPASS[Math.round(degrees / 22.5) % 16]} ${degrees}°`;
}

/** "32.23140, 74.66178": five decimals, about a metre. */
export function coordsLabel(latitude: number, longitude: number): string {
  return `${Number(latitude).toFixed(5)}, ${Number(longitude).toFixed(5)}`;
}

/** Opens the exact point in Google Maps. */
export function coordsUrl(latitude: number, longitude: number): string {
  return `https://maps.google.com/?q=${Number(latitude).toFixed(5)},${Number(longitude).toFixed(5)}`;
}

/** File-name-safe title: "Vehicle activity report - BWY 217 - 28 Oct to 27 Nov 2026". */
export function reportFileTitle(plate: string, from: DateInput, to: DateInput, zone?: string | null): string {
  const period = reportPeriodDays(from, to, zone).replace(' – ', ' to ');
  const name = (plate || 'vehicle').replace(/[\\/:*?"<>|]+/g, ' ').trim();
  return `Vehicle activity report - ${name} - ${period}`;
}

// ---- distance per day ----------------------------------------------------------------------------

export interface ReportBar {
  date: string;
  heightPx: number;
  /** A day well above the average, drawn in the darker colour. */
  strong: boolean;
  title: string;
}

/**
 * Bar heights for the per-day chart, the tallest day filling `maxHeightPx`. A day stands out when
 * it is more than twice the period's average per day (the API's figure).
 */
export function dayBars(days: ReportDay[], avgKmPerDay: number, maxHeightPx = 146): ReportBar[] {
  const tallest = days.reduce((max, d) => Math.max(max, Number(d.distanceKm) || 0), 0);
  return days.map(d => {
    const km = Number(d.distanceKm) || 0;
    return {
      date: d.date,
      heightPx: tallest > 0 ? Math.max(2, Math.round((km / tallest) * maxHeightPx)) : 2,
      strong: avgKmPerDay > 0 && km > 2 * avgKmPerDay,
      title: `${reportDayKey(d.date)} · ${formatNumber(km)} km`
    };
  });
}

/** Up to `count` evenly spread day labels for the chart's axis, first and last day included. */
export function axisDayLabels(days: ReportDay[], count = 5): string[] {
  if (days.length <= count) return days.map(d => reportDayKey(d.date));
  const labels: string[] = [];
  for (let k = 0; k < count; k++) {
    labels.push(reportDayKey(days[Math.round((k * (days.length - 1)) / (count - 1))].date));
  }
  return labels;
}

// ---- table rows ----------------------------------------------------------------------------------

export type TripTableRow =
  | { kind: 'trip'; trip: ReportTrip; firstOfDay: boolean }
  | { kind: 'total'; day: ReportTripDay; listed: number };

/**
 * The Trips table: each day's listed trips, then the day's total row. The total row carries the
 * API's figures for every trip of the day, so a day whose trips are all too short to list still
 * gets its total row.
 */
export function buildTripRows(trips: ReportTrip[], tripDays: ReportTripDay[]): TripTableRow[] {
  const rows: TripTableRow[] = [];
  for (const day of tripDays) {
    const listed = trips.filter(t => t.date === day.date);
    listed.forEach((trip, i) => rows.push({ kind: 'trip', trip, firstOfDay: i === 0 }));
    rows.push({ kind: 'total', day, listed: listed.length });
  }
  return rows;
}

/** "26 Nov total · 3 trips" · "26 Nov total · 5 trips (2 under 0.5 km not listed)" */
export function tripDayTotalLabel(day: ReportTripDay, minListedTripKm: number): string {
  const trips = `${day.tripCount} ${day.tripCount === 1 ? 'trip' : 'trips'}`;
  const hidden = day.notListedTripCount > 0
    ? ` (${day.notListedTripCount} under ${formatNumber(minListedTripKm)} km not listed)`
    : '';
  return `${reportDayKey(day.date)} total · ${trips}${hidden}`;
}

export type LogTableRow =
  | { kind: 'day'; date: string }
  | { kind: 'position'; row: ReportPositionRow };

/** The position log with a heading row in front of each local day. */
export function buildLogRows(rows: ReportPositionRow[]): LogTableRow[] {
  const result: LogTableRow[] = [];
  let day = '';
  for (const row of rows) {
    if (row.date !== day) {
      day = row.date;
      result.push({ kind: 'day', date: day });
    }
    result.push({ kind: 'position', row });
  }
  return result;
}

// ---- pages ---------------------------------------------------------------------------------------

/** Rows `[start, end)` of a table that go on one page. */
export interface PageSlice {
  start: number;
  end: number;
}

export interface PaginateOptions {
  /** Height available for rows on the first page. */
  firstCapacity: number;
  /** Height available for rows on every later page. */
  nextCapacity: number;
  /** `keepWithNext[i]`: row i must share a page with row i + 1 (a day heading and its first row). */
  keepWithNext?: boolean[];
  /** Extra height used when a page starts at row i (a repeated day heading). */
  leadHeight?: (index: number) => number;
}

/**
 * Deals rows out to pages by their measured heights. A row is never split; a row taller than a
 * page gets a page to itself. Always returns at least one (possibly empty) page.
 */
export function paginateRows(heights: number[], options: PaginateOptions): PageSlice[] {
  const pages: PageSlice[] = [];
  let start = 0;
  let used = 0;
  let capacity = options.firstCapacity;

  for (let i = 0; i < heights.length; i++) {
    const lead = i === start ? options.leadHeight?.(i) ?? 0 : 0;
    if (i === start) used = lead;

    const next = options.keepWithNext?.[i] && i + 1 < heights.length ? heights[i + 1] : 0;
    if (i > start && used + heights[i] + next > capacity) {
      pages.push({ start, end: i });
      start = i;
      capacity = options.nextCapacity;
      used = options.leadHeight?.(i) ?? 0;
    }
    used += heights[i];
  }

  pages.push({ start, end: heights.length });
  return pages;
}

/**
 * How many rows from `from` fit in `capacity`, at least one when any are left (a row taller than
 * the column still has to go somewhere).
 */
export function takeRows(heights: number[], from: number, capacity: number): number {
  let used = 0;
  let count = 0;
  for (let i = from; i < heights.length; i++) {
    if (count > 0 && used + heights[i] > capacity) break;
    used += heights[i];
    count++;
  }
  return count;
}

// ---- route overview ------------------------------------------------------------------------------

export interface MapView {
  centerLat: number;
  centerLng: number;
  /** Whole zoom level, as static map images need. */
  zoom: number;
}

const TILE = 256;

/** Web Mercator, as a fraction of the world's width and height (0–1, north at 0). */
function mercator(latitude: number, longitude: number): { x: number; y: number } {
  const clamped = Math.max(-85.0511, Math.min(85.0511, latitude));
  const sin = Math.sin((clamped * Math.PI) / 180);
  return {
    x: (longitude + 180) / 360,
    y: 0.5 - Math.log((1 + sin) / (1 - sin)) / (4 * Math.PI)
  };
}

function inverseMercatorLat(y: number): number {
  return (Math.atan(Math.sinh(Math.PI * (1 - 2 * y))) * 180) / Math.PI;
}

/**
 * The centre and the highest whole zoom at which every point fits in a `width` × `height` box with
 * `padding` to spare. Null without points.
 */
export function fitMapView(
  points: ReportRoutePoint[],
  width: number,
  height: number,
  padding = 24,
  maxZoom = 16
): MapView | null {
  const usable = points.filter(p => Number.isFinite(p.latitude) && Number.isFinite(p.longitude));
  if (!usable.length || width <= 0 || height <= 0) return null;

  let minX = Infinity;
  let maxX = -Infinity;
  let minY = Infinity;
  let maxY = -Infinity;
  for (const p of usable) {
    const m = mercator(p.latitude, p.longitude);
    minX = Math.min(minX, m.x);
    maxX = Math.max(maxX, m.x);
    minY = Math.min(minY, m.y);
    maxY = Math.max(maxY, m.y);
  }

  const innerWidth = Math.max(1, width - 2 * padding);
  const innerHeight = Math.max(1, height - 2 * padding);
  const zoomFor = (span: number, pixels: number) => (span > 0 ? Math.log2(pixels / (TILE * span)) : maxZoom);
  const zoom = Math.max(1, Math.min(maxZoom, Math.floor(Math.min(zoomFor(maxX - minX, innerWidth), zoomFor(maxY - minY, innerHeight)))));

  return {
    centerLat: inverseMercatorLat((minY + maxY) / 2),
    centerLng: ((minX + maxX) / 2) * 360 - 180,
    zoom
  };
}

/** Where a point falls in the box when the map is centred on the view. */
export function projectToBox(
  point: ReportRoutePoint,
  view: MapView,
  width: number,
  height: number
): { x: number; y: number } {
  const world = TILE * Math.pow(2, view.zoom);
  const center = mercator(view.centerLat, view.centerLng);
  const m = mercator(point.latitude, point.longitude);
  return {
    x: width / 2 + (m.x - center.x) * world,
    y: height / 2 + (m.y - center.y) * world
  };
}

/** SVG path of the track in the box: "M12.3 45.6 L…". Empty with fewer than two points. */
export function trackPath(points: ReportRoutePoint[], view: MapView, width: number, height: number): string {
  if (points.length < 2) return '';
  return points
    .map((p, i) => {
      const { x, y } = projectToBox(p, view, width, height);
      return `${i === 0 ? 'M' : 'L'}${x.toFixed(1)} ${y.toFixed(1)}`;
    })
    .join(' ');
}
