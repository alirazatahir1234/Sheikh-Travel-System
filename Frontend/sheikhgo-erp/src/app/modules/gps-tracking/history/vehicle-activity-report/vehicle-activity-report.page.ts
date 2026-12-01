import {
  ChangeDetectorRef,
  Component,
  DestroyRef,
  ElementRef,
  HostListener,
  OnInit,
  ViewChild,
  ViewEncapsulation,
  inject
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Title } from '@angular/platform-browser';
import { ActivatedRoute } from '@angular/router';
import { AuthService } from '../../../../core/services/auth.service';
import { GpsTrackingService } from '../../../../core/services/gps-tracking.service';
import { APP_LOGO_PATH } from '../../../../core/constants/app-brand';
import { buildStaticMapUrl } from '../../../../core/google-maps/gmap-static-urls';
import { toDate } from '../../../../core/utils/zoned-time.util';
import {
  ReportIgnitionState,
  ReportOtherEvent,
  ReportOverspeed,
  ReportOverspeedLevel,
  ReportPlace,
  ReportPositionRow,
  ReportPositionStatus,
  ReportStop,
  VehicleActivityReport
} from '../../../../core/models/gps-tracking.model';
import {
  axisDayLabels,
  buildLogRows,
  buildTripRows,
  compassLabel,
  coordsLabel,
  coordsUrl,
  dayBars,
  fitMapView,
  formatNumber,
  MapView,
  PageSlice,
  paginateRows,
  projectToBox,
  REPORT_LAYOUT,
  ReportBar,
  reportDateTime,
  reportDateTimeLong,
  reportDayKey,
  reportDayKeyOf,
  reportDayRange,
  reportDuration,
  reportFileTitle,
  reportHours,
  reportPeriodDays,
  reportTime,
  sectionBodyHeight,
  takeRows,
  trackPath,
  tripDayTotalLabel,
  zoneOffsetLabel
} from '../../utils/vehicle-activity-report.util';

const MONTSERRAT_LINK_ID = 'var-montserrat-font';
const MONTSERRAT_URL = 'https://fonts.googleapis.com/css2?family=Montserrat:wght@700;800&display=swap';

/** Rounding of measured heights must never push a row past the bottom of a page. */
const SAFETY_PX = 2;
/** At or above this, a duration card reads in whole hours ("167 h"); below, "3h 15m". */
const WHOLE_HOURS_FROM_MINUTES = 20 * 60;
const MAX_NO_DATA_LINES = 4;

// ---- what the template shows: strings, already formatted --------------------------------------------

interface PlaceView {
  geofence: string | null;
  address: string | null;
  coords: string;
  url: string;
}

interface CardView {
  label: string;
  value: string;
  unit: string;
  note: string;
  warn?: boolean;
}

interface FactView {
  label: string;
  value: string;
  strong?: boolean;
}

interface TripRowView {
  kind: 'trip';
  date: string;
  number: number;
  start: string;
  end: string;
  from: PlaceView;
  to: PlaceView;
  duration: string;
  distance: string;
  max: string;
  avg: string;
  firstOfDay: boolean;
  /** The date shows on the day's first trip and on the first row of a page. */
  showDate: boolean;
}

interface TripTotalView {
  kind: 'total';
  label: string;
  duration: string;
  distance: string;
}

type TripTableRowView = TripRowView | TripTotalView;

interface StopRowView {
  place: PlaceView;
  arrived: string;
  left: string;
  duration: string;
  overnight: boolean;
  idling: string | null;
}

interface OverspeedRowView {
  time: string;
  speed: string;
  over: string;
  level: ReportOverspeedLevel;
  levelLabel: string;
  place: PlaceView;
}

interface LogDayView {
  kind: 'day';
  label: string;
}

interface LogPositionView {
  kind: 'position';
  time: string;
  status: ReportPositionStatus;
  statusLabel: string;
  address: string | null;
  coords: string;
  url: string;
  note: string | null;
  speed: string;
  direction: string;
  ignition: ReportIgnitionState;
  ignitionLabel: string;
  distance: string;
}

type LogRowView = LogDayView | LogPositionView;

interface ColumnView {
  kind: 'stops' | 'overspeed';
  continued: boolean;
  /** The list ended on an earlier sheet: the column keeps its place and shows nothing. */
  empty?: boolean;
  stops: StopRowView[];
  overspeeds: OverspeedRowView[];
  /** The "Other events" box sits under the overspeed table where that table ends. */
  showOther: boolean;
}

type PageView =
  | { kind: 'summary' }
  | { kind: 'trips'; first: boolean; rows: TripTableRowView[] }
  | { kind: 'stops'; first: boolean; columns: ColumnView[] }
  | { kind: 'log'; first: boolean; rows: LogRowView[] };

interface MapMarker {
  x: number;
  y: number;
}

interface MapOverview {
  width: number;
  height: number;
  path: string;
  start: MapMarker | null;
  end: MapMarker | null;
  overspeeds: MapMarker[];
  imageUrl: string | null;
}

/** Row heights read once from the hidden copy of every table. */
interface Measurements {
  tripHead: number;
  tripRows: number[];
  stopHead: number;
  stopRows: number[];
  stopEmpty: number;
  overHead: number;
  overRows: number[];
  overEmpty: number;
  other: number;
  logHead: number;
  logRows: number[];
  logDay: number;
}

const STATUS_LABELS: Record<ReportPositionStatus, string> = {
  moving: 'Moving',
  idling: 'Idling',
  parked: 'Parked'
};

const IGNITION_LABELS: Record<ReportIgnitionState, string> = {
  on: 'ON',
  off: 'OFF',
  unknown: 'No data',
  off_moving: 'OFF · check'
};

/**
 * Fleet Tracking → History → Export → Vehicle activity report.
 *
 * A print-ready page: A4 landscape sheets drawn at 1123 × 794 px, each with its own header, footer
 * and page number. "Save as PDF" opens the browser's print dialog. Every figure comes from
 * `GET /api/gps/history/report`; this page formats them and deals the table rows out to sheets.
 *
 * Styles are global on purpose (`@page`, and `html`/`body` need resetting for print); every class is
 * prefixed `var-` and Angular removes the sheet when the page is left.
 */
@Component({
  selector: 'app-vehicle-activity-report',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './vehicle-activity-report.page.html',
  styleUrls: ['./vehicle-activity-report.page.scss'],
  encapsulation: ViewEncapsulation.None
})
export class VehicleActivityReportPage implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly gps = inject(GpsTrackingService);
  private readonly auth = inject(AuthService);
  private readonly title = inject(Title);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly destroyRef = inject(DestroyRef);

  @ViewChild('measure') private measureRef?: ElementRef<HTMLElement>;
  @ViewChild('mapBox') private mapBoxRef?: ElementRef<HTMLElement>;

  readonly logoPath = APP_LOGO_PATH;
  readonly layout = REPORT_LAYOUT;

  loading = true;
  error = '';
  report: VehicleActivityReport | null = null;
  /** True while the hidden copy of the tables is in the page to be measured. */
  measuring = false;
  includeLog = false;
  hasLog = false;
  pages: PageView[] = [];
  screenZoom = 1;

  // ---- header, strip and cards ------------------------------------------------------------------
  plate = '';
  periodLong = '';
  periodDays = '';
  zoneLabel = '';
  generatedLabel = '';
  sectionRight = '';
  facts: FactView[] = [];
  cards: CardView[] = [];

  // ---- summary page -----------------------------------------------------------------------------
  bars: ReportBar[] = [];
  axisLabels: string[] = [];
  busiest = '';
  quietest = '';
  qualityLines: string[] = [];
  map: MapOverview | null = null;
  mapImageFailed = false;
  routeCaption = '';

  // ---- tables -----------------------------------------------------------------------------------
  tripRows: TripTableRowView[] = [];
  stopRows: StopRowView[] = [];
  overspeedRows: OverspeedRowView[] = [];
  logRows: LogRowView[] = [];
  otherLines: string[] = [];
  tripsPill = '';
  tripsNote = '';
  stopsHeadingNote = '';
  overspeedHeadingNote = '';
  logPill = '';
  logNote = '';
  logLegend = '';

  private measured: Measurements | null = null;

  ngOnInit(): void {
    this.loadHeadingFont();
    this.fitScreen();
    this.includeLog = this.route.snapshot.queryParamMap.get('log') === '1';

    const query = this.route.snapshot.queryParamMap;
    const vehicleId = Number(query.get('vehicleId'));
    const from = toDate(query.get('from'));
    const to = toDate(query.get('to'));
    if (!Number.isInteger(vehicleId) || vehicleId <= 0 || !from || !to) {
      this.loading = false;
      this.error = 'This report link is incomplete. Open the report again from History → Export.';
      return;
    }

    // The position log comes with the first load, so switching it on does not rebuild the report
    // (a second load could show different figures when the period ends "now").
    this.gps.getVehicleActivityReport(vehicleId, from, to, { includePositionLog: true })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: report => {
          this.loading = false;
          this.show(report);
        },
        error: err => {
          this.loading = false;
          const status = (err as { status?: number })?.status;
          this.error = status === 0
            ? 'The report request was interrupted or timed out. A long period can take up to a minute. Reload the page to try again.'
            : err?.error?.message ?? 'The report could not be loaded.';
        }
      });
  }

  @HostListener('window:resize')
  fitScreen(): void {
    // Screen only: a narrow window shows the sheets smaller. Print always uses full size.
    const available = (typeof window !== 'undefined' ? window.innerWidth : REPORT_LAYOUT.pageWidth) - 48;
    this.screenZoom = Math.min(1, Math.max(0.4, available / REPORT_LAYOUT.pageWidth));
  }

  toggleLog(include: boolean): void {
    this.includeLog = include;
    this.rebuildPages();
    this.cdr.detectChanges();
    void this.nextFrame().then(() => this.layoutMap());
  }

  saveAsPdf(): void {
    window.print();
  }

  pageNumber(index: number): string {
    return `${this.plate} · Page ${index + 1} of ${this.pages.length}`;
  }

  trackByIndex(index: number): number {
    return index;
  }

  // ---- building the view ------------------------------------------------------------------------

  private show(report: VehicleActivityReport): void {
    this.report = report;
    const zone = report.timeZoneId;
    const s = report.summary;
    const v = report.vehicle;

    this.plate = v.plateNumber?.trim() || v.name?.trim() || `Vehicle #${v.vehicleId}`;
    this.title.setTitle(reportFileTitle(this.plate, report.from, report.to, zone));

    this.periodLong = `${reportDateTimeLong(report.from, zone)} → ${reportDateTimeLong(report.to, zone)}`;
    this.periodDays = reportPeriodDays(report.from, report.to, zone);
    this.zoneLabel = `${zone} (${zoneOffsetLabel(zone, report.to)})`;
    const user = this.auth.getCurrentUser()?.fullName?.trim();
    this.generatedLabel = `${reportDateTimeLong(report.generatedAt, zone)}${user ? ` · by ${user}` : ''}`;
    this.sectionRight = `${this.periodDays} · ${this.zoneLabel}`;

    this.facts = this.buildFacts(report);
    this.cards = this.buildCards(report);

    this.bars = dayBars(report.days, s.avgKmPerDay);
    this.axisLabels = axisDayLabels(report.days);
    const dayKm = (date?: string | null) => report.days.find(d => d.date === date);
    const busiest = dayKm(s.busiestDate);
    const quietest = dayKm(s.quietestDate);
    this.busiest = busiest ? `${reportDayKey(busiest.date)} · ${formatNumber(busiest.distanceKm)} km` : '';
    this.quietest = quietest ? `${reportDayKey(quietest.date)} · ${formatNumber(quietest.distanceKm)} km` : '';
    this.qualityLines = this.buildQualityLines(report);
    this.routeCaption = s.pointCount > 0
      ? `GPS track of the whole period · ${formatNumber(s.pointCount, 0)} points`
      : 'No GPS points in this period.';

    this.tripRows = this.buildTripRowViews(report);
    this.stopRows = report.stops.map(stop => this.stopView(stop, zone));
    this.overspeedRows = report.overspeeds.map(o => this.overspeedView(o, zone));
    this.otherLines = this.buildOtherLines(report);
    this.logRows = this.buildLogRowViews(report);
    this.hasLog = (report.positionLog?.rows.length ?? 0) > 0;
    if (!this.hasLog) this.includeLog = false;

    const listed = report.trips.length;
    this.tripsPill = listed === s.tripCount
      ? `All ${formatNumber(listed, 0)} ${listed === 1 ? 'trip' : 'trips'} · ${this.periodDays}`
      : `${formatNumber(listed, 0)} of ${formatNumber(s.tripCount, 0)} trips listed · ${this.periodDays}`;
    this.tripsNote = `Trips shorter than ${formatNumber(s.minListedTripKm)} km are hidden as GPS drift.`;
    this.stopsHeadingNote = `· ${this.periodDays}, stops ≥ ${s.minStopMinutes} min`;
    this.overspeedHeadingNote = `· limit ${formatNumber(s.speedLimitKmh, 0)} km/h · whole period`;

    const log = report.positionLog;
    this.logPill = log?.truncated
      ? `Appendix · first ${formatNumber(log.rows.length, 0)} of ${formatNumber(log.totalRows, 0)} rows`
      : 'Appendix · optional, off by default';
    this.logNote = log?.truncated
      ? 'The log is cut short here. Use Export → Excel or CSV in History for every point.'
      : 'Same data as the old GPS points export: repeated points are merged, so this log is far shorter.';
    this.logLegend =
      `Status: Moving = speed ≥ ${formatNumber(s.movingSpeedKmh, 0)} km/h · Idling = engine ON, not moving · `
      + 'Parked = engine OFF. “OFF · check” = the vehicle moved while ignition read OFF, '
      + 'usually a loose ignition wire or a towed vehicle.';

    void this.measureAndPaginate();
  }

  private buildFacts(report: VehicleActivityReport): FactView[] {
    const zone = report.timeZoneId;
    const s = report.summary;
    const v = report.vehicle;
    const facts: FactView[] = [{ label: 'Vehicle', value: this.plate, strong: true }];

    if (v.driverName?.trim()) facts.push({ label: 'Driver', value: v.driverName.trim() });

    const device = [v.deviceModel?.trim(), v.imeiLast4 ? `IMEI •••• ${v.imeiLast4}` : '']
      .filter(Boolean)
      .join(' · ');
    if (device) facts.push({ label: 'Device', value: device });

    if (v.groupName?.trim()) facts.push({ label: 'Group', value: v.groupName.trim() });

    if (s.odometerStartKm != null && s.odometerEndKm != null) {
      facts.push({
        label: 'Odometer',
        value: `${formatNumber(s.odometerStartKm)} → ${formatNumber(s.odometerEndKm)} km`
      });
    }

    if (s.firstFixAt && s.lastFixAt) {
      const first = reportDayKeyOf(s.firstFixAt, zone);
      const last = reportDayKeyOf(s.lastFixAt, zone);
      facts.push({
        label: 'Data received',
        value: `${reportDayRange(first, last)} · ${formatNumber(s.pointCount, 0)} points`
      });
    }

    return facts;
  }

  private buildCards(report: VehicleActivityReport): CardView[] {
    const zone = report.timeZoneId;
    const s = report.summary;
    const duration = (minutes: number): { value: string; unit: string } =>
      minutes >= WHOLE_HOURS_FROM_MINUTES
        ? { value: reportHours(minutes), unit: 'h' }
        : { value: reportDuration(minutes), unit: '' };
    const driving = duration(s.drivingMinutes);
    const parked = duration(s.parkedMinutes);

    return [
      {
        label: 'Total distance',
        value: formatNumber(s.distanceKm),
        unit: 'km',
        note: `Avg ${formatNumber(s.avgKmPerDay)} km / day`
      },
      { label: 'Driving time', value: driving.value, unit: driving.unit, note: 'Ignition ON + moving' },
      { label: 'Parked time', value: parked.value, unit: parked.unit, note: `Stationary ≥ ${s.minStopMinutes} min` },
      {
        label: 'Trips',
        value: formatNumber(s.tripCount, 0),
        unit: '',
        note: `${formatNumber(s.tripsPerDay)} trips / day`
      },
      {
        label: 'Max speed',
        value: formatNumber(s.maxSpeedKmh, 0),
        unit: 'km/h',
        note: s.maxSpeedAt ? reportDateTime(s.maxSpeedAt, zone).replace(/ (\d{2}:\d{2})$/, ', $1') : '—'
      },
      {
        label: 'Overspeed events',
        value: formatNumber(s.overspeedCount, 0),
        unit: '',
        note: `Limit ${formatNumber(s.speedLimitKmh, 0)} km/h`,
        warn: true
      }
    ];
  }

  private buildQualityLines(report: VehicleActivityReport): string[] {
    const q = report.dataQuality;
    const lines: string[] = [];

    const ranges = q.noDataDays ?? [];
    ranges.slice(0, MAX_NO_DATA_LINES).forEach(r =>
      lines.push(`No GPS data received ${reportDayRange(r.fromDate, r.toDate)}.`));
    if (ranges.length > MAX_NO_DATA_LINES) {
      lines.push(`No GPS data on ${ranges.length - MAX_NO_DATA_LINES} more stretches of days.`);
    }

    if (q.noIgnitionPoints > 0) {
      lines.push(
        `${formatNumber(q.noIgnitionPoints, 0)} points (${formatNumber(q.noIgnitionPercent)}%) have no ignition status.`);
    }
    if (q.movingWithIgnitionOffPoints > 0) {
      lines.push(
        `${formatNumber(q.movingWithIgnitionOffPoints, 0)} points show movement with ignition OFF — check ignition wiring.`);
    }

    return lines.length ? lines : ['No data problems found in this period.'];
  }

  private placeView(place: ReportPlace): PlaceView {
    return {
      geofence: place.geofenceName?.trim() || null,
      address: place.address?.trim() || null,
      coords: coordsLabel(place.latitude, place.longitude),
      url: coordsUrl(place.latitude, place.longitude)
    };
  }

  private buildTripRowViews(report: VehicleActivityReport): TripTableRowView[] {
    const zone = report.timeZoneId;
    return buildTripRows(report.trips, report.tripDays).map((row): TripTableRowView => {
      if (row.kind === 'total') {
        return {
          kind: 'total',
          label: tripDayTotalLabel(row.day, report.summary.minListedTripKm),
          duration: reportDuration(row.day.drivingMinutes),
          distance: formatNumber(row.day.distanceKm)
        };
      }
      const t = row.trip;
      return {
        kind: 'trip',
        date: reportDayKey(t.date),
        number: t.number,
        start: reportTime(t.startTime, zone),
        end: reportTime(t.endTime, zone),
        from: this.placeView(t.from),
        to: this.placeView(t.to),
        duration: reportDuration(t.durationMinutes),
        distance: formatNumber(t.distanceKm),
        max: formatNumber(t.maxSpeedKmh, 0),
        avg: formatNumber(t.avgSpeedKmh, 0),
        firstOfDay: row.firstOfDay,
        showDate: row.firstOfDay
      };
    });
  }

  private stopView(stop: ReportStop, zone: string): StopRowView {
    const sameDay = reportDayKeyOf(stop.arrived, zone) === reportDayKeyOf(stop.left, zone);
    const idling = stop.idling
      ? `Idling ${this.spokenDuration(stop.idling.minutes)} (engine ON, `
        + `${reportTime(stop.idling.from, zone)}–${reportTime(stop.idling.to, zone)})`
      : null;
    return {
      place: this.placeView(stop.place),
      arrived: reportDateTime(stop.arrived, zone),
      left: stop.ongoing
        ? 'Still parked'
        : sameDay ? reportTime(stop.left, zone) : reportDateTime(stop.left, zone),
      duration: `${reportDuration(stop.durationMinutes)}${stop.ongoing ? '+' : ''}`,
      overnight: stop.overnight,
      idling
    };
  }

  private overspeedView(event: ReportOverspeed, zone: string): OverspeedRowView {
    return {
      time: reportDateTime(event.time, zone),
      speed: formatNumber(event.speedKmh, 0),
      over: `+${formatNumber(event.overKmh, 0)}`,
      level: event.level,
      levelLabel: event.level === 'high' ? 'High' : 'Low',
      place: this.placeView(event.place)
    };
  }

  private buildOtherLines(report: VehicleActivityReport): string[] {
    const zone = report.timeZoneId;
    const line = (e: ReportOtherEvent): string => {
      if (e.kind === 'data_gap') {
        const hours = reportHours(e.durationMinutes ?? 0);
        return `${e.label} · ${reportDateTime(e.from, zone)} → ${reportDateTime(e.to, zone)} `
          + `(${hours} h, no signal from device)`;
      }
      return `${e.label} · ${reportDateTime(e.from, zone)}`;
    };

    const lines = report.otherEvents.map(line);
    if (report.otherEventsNotShown > 0) {
      lines.push(`${formatNumber(report.otherEventsNotShown, 0)} more not shown.`);
    }
    return lines.length ? lines : ['None in this period.'];
  }

  private mergedNote(row: ReportPositionRow): string | null {
    if (row.mergedPoints <= 1 || !row.endTime) return null;
    const minutes = Math.round(((toDate(row.endTime)?.getTime() ?? 0) - (toDate(row.time)?.getTime() ?? 0)) / 60000);
    const overnight = row.overnight ? ' (overnight)' : '';
    return row.status === 'idling'
      ? `${row.mergedPoints} points merged · engine ON ${this.spokenDuration(minutes)}${overnight}`
      : `${row.mergedPoints} identical points merged · ${reportDuration(minutes)}${overnight}`;
  }

  /** "36 min" under an hour, as the design writes idling; "1h 05m" from there. */
  private spokenDuration(minutes: number): string {
    return minutes < 60 ? `${Math.max(0, Math.round(minutes))} min` : reportDuration(minutes);
  }

  private buildLogRowViews(report: VehicleActivityReport): LogRowView[] {
    const zone = report.timeZoneId;
    return buildLogRows(report.positionLog?.rows ?? []).map((row): LogRowView => {
      if (row.kind === 'day') return { kind: 'day', label: reportDayKey(row.date, 'long') };
      const r = row.row;
      return {
        kind: 'position',
        time: r.endTime ? `${reportTime(r.time, zone)} – ${reportTime(r.endTime, zone)}` : reportTime(r.time, zone),
        status: r.status,
        statusLabel: STATUS_LABELS[r.status] ?? r.status,
        address: r.address?.trim() || null,
        coords: coordsLabel(r.latitude, r.longitude),
        url: coordsUrl(r.latitude, r.longitude),
        note: this.mergedNote(r),
        speed: formatNumber(r.speedKmh, 0),
        direction: compassLabel(r.heading),
        ignition: r.ignition,
        ignitionLabel: IGNITION_LABELS[r.ignition] ?? r.ignition,
        distance: formatNumber(r.distanceSoFarKm)
      };
    });
  }

  // ---- measuring and dealing rows out to sheets --------------------------------------------------

  private nextFrame(): Promise<void> {
    return new Promise(resolve => requestAnimationFrame(() => resolve()));
  }

  private async measureAndPaginate(): Promise<void> {
    this.measuring = true;
    this.cdr.detectChanges();

    // Row heights depend on the real fonts: measure only once they are in.
    try {
      await document.fonts?.ready;
    } catch {
      /* no FontFaceSet (old browser): measure with what is loaded */
    }
    await this.nextFrame();

    const host = this.measureRef?.nativeElement;
    if (!host) return;
    const height = (el: Element | null) => el?.getBoundingClientRect().height ?? 0;
    const heights = (selector: string) => Array.from(host.querySelectorAll(selector)).map(height);

    this.measured = {
      tripHead: height(host.querySelector('.var-m-trips thead')),
      tripRows: heights('.var-m-trips tbody > tr'),
      stopHead: height(host.querySelector('.var-m-stops thead')),
      stopRows: heights('.var-m-stops tbody > tr.var-m-row'),
      stopEmpty: height(host.querySelector('.var-m-stops tbody > tr.var-m-empty')),
      overHead: height(host.querySelector('.var-m-over thead')),
      overRows: heights('.var-m-over tbody > tr.var-m-row'),
      overEmpty: height(host.querySelector('.var-m-over tbody > tr.var-m-empty')),
      other: height(host.querySelector('.var-m-other')),
      logHead: height(host.querySelector('.var-m-log thead')),
      logRows: heights('.var-m-log tbody > tr'),
      logDay: height(host.querySelector('.var-m-log tbody > tr.var-m-day'))
    };

    this.measuring = false;
    this.rebuildPages();
    this.cdr.detectChanges();
    await this.nextFrame();
    this.layoutMap();
  }

  private rebuildPages(): void {
    const m = this.measured;
    if (!m || !this.report) return;

    const pages: PageView[] = [{ kind: 'summary' }];
    pages.push(...this.tripPages(m));
    pages.push(...this.stopPages(m));
    if (this.includeLog && this.hasLog) pages.push(...this.logPages(m));
    this.pages = pages;
  }

  private tripPages(m: Measurements): PageView[] {
    const l = REPORT_LAYOUT;
    const body = sectionBodyHeight();
    const rows = this.tripRows;
    // The last trip of a day stays with the day's total row.
    const keepWithNext = rows.map((row, i) => row.kind === 'trip' && rows[i + 1]?.kind === 'total');
    const slices = paginateRows(m.tripRows, {
      firstCapacity: body - (l.pill + l.gap) - (l.legend + l.gap) - m.tripHead - SAFETY_PX,
      nextCapacity: body - m.tripHead - SAFETY_PX,
      keepWithNext
    });

    return slices.map((slice: PageSlice, index): PageView => ({
      kind: 'trips',
      first: index === 0,
      rows: rows.slice(slice.start, slice.end).map((row, i) =>
        row.kind === 'trip' ? { ...row, showDate: row.firstOfDay || i === 0 } : row)
    }));
  }

  /**
   * Stops on the left, overspeed and other events on the right, on every sheet. When one of the
   * two lists ends, its column stays empty on the later sheets.
   */
  private stopPages(m: Measurements): PageView[] {
    const l = REPORT_LAYOUT;
    const capacity = (head: number) => sectionBodyHeight() - l.columnHeading - l.columnGap - head - SAFETY_PX;
    const stopCapacity = capacity(m.stopHead);
    const overCapacity = capacity(m.overHead);

    const pages: PageView[] = [];
    let stopAt = 0;
    let overAt = 0;
    let otherPlaced = false;

    const takeStops = (): ColumnView => {
      const count = takeRows(m.stopRows, stopAt, stopCapacity);
      const column: ColumnView = {
        kind: 'stops',
        continued: stopAt > 0,
        stops: this.stopRows.slice(stopAt, stopAt + count),
        overspeeds: [],
        showOther: false
      };
      stopAt += count;
      return column;
    };

    const takeOverspeeds = (): ColumnView => {
      const count = takeRows(m.overRows, overAt, overCapacity);
      const used = count > 0
        ? m.overRows.slice(overAt, overAt + count).reduce((a, b) => a + b, 0)
        : overAt === 0 ? m.overEmpty : 0;
      const column: ColumnView = {
        kind: 'overspeed',
        continued: overAt > 0,
        stops: [],
        overspeeds: this.overspeedRows.slice(overAt, overAt + count),
        showOther: false
      };
      overAt += count;

      // The box follows the table once the table is finished, here if it fits (or if this column
      // would otherwise be empty), else at the top of the next column.
      if (overAt >= m.overRows.length && !otherPlaced
          && (count === 0 || used + l.columnGap + m.other <= overCapacity)) {
        column.showOther = true;
        otherPlaced = true;
      }
      return column;
    };

    // A finished list keeps its place: an empty column, no heading.
    const emptyColumn = (kind: 'stops' | 'overspeed'): ColumnView =>
      ({ kind, continued: true, empty: true, stops: [], overspeeds: [], showOther: false });

    const stopsLeft = () => stopAt < m.stopRows.length;
    const eventsLeft = () => overAt < m.overRows.length || !otherPlaced;

    do {
      const first = pages.length === 0;
      const columns: ColumnView[] = [
        first || stopsLeft() ? takeStops() : emptyColumn('stops'),
        first || eventsLeft() ? takeOverspeeds() : emptyColumn('overspeed')
      ];
      pages.push({ kind: 'stops', first, columns });
    } while (stopsLeft() || eventsLeft());

    return pages;
  }

  private logPages(m: Measurements): PageView[] {
    const l = REPORT_LAYOUT;
    const body = sectionBodyHeight();
    const rows = this.logRows;
    const slices = paginateRows(m.logRows, {
      firstCapacity: body - (l.pill + l.gap) - (l.logLegend + l.gap) - m.logHead - SAFETY_PX,
      nextCapacity: body - m.logHead - SAFETY_PX,
      // A day heading stays with its first row; a sheet that starts mid-day repeats the heading.
      keepWithNext: rows.map(row => row.kind === 'day'),
      leadHeight: index => (rows[index]?.kind === 'day' ? 0 : m.logDay)
    });

    return slices.map((slice: PageSlice, index): PageView => {
      const pageRows = rows.slice(slice.start, slice.end);
      if (pageRows.length && pageRows[0].kind !== 'day') {
        let day = '';
        for (let i = slice.start; i >= 0; i--) {
          const row = rows[i];
          if (row.kind === 'day') {
            day = row.label;
            break;
          }
        }
        pageRows.unshift({ kind: 'day', label: `${day} (continued)` });
      }
      return { kind: 'log', first: index === 0, rows: pageRows };
    });
  }

  // ---- route overview ---------------------------------------------------------------------------

  /** Fits the track to the map box as drawn, and asks for the base map of exactly that view. */
  private layoutMap(): void {
    const box = this.mapBoxRef?.nativeElement;
    const report = this.report;
    if (!box || !report) return;

    const width = Math.round(box.clientWidth);
    const height = Math.round(box.clientHeight);
    if (width <= 0 || height <= 0) return;

    const points = report.route.points ?? [];
    const view: MapView | null = fitMapView(points, width, height);
    if (!view) {
      this.map = { width, height, path: '', start: null, end: null, overspeeds: [], imageUrl: null };
      this.cdr.detectChanges();
      return;
    }

    const at = (p: { latitude: number; longitude: number }): MapMarker => projectToBox(p, view, width, height);
    this.mapImageFailed = false;
    this.map = {
      width,
      height,
      path: trackPath(points, view, width, height),
      start: report.route.start ? at(report.route.start) : null,
      end: report.route.end ? at(report.route.end) : null,
      overspeeds: report.overspeeds.map(o => at(o.place)),
      // Same centre, zoom and size as the drawing, so the track lies on its roads.
      imageUrl: buildStaticMapUrl({
        width,
        height,
        zoom: view.zoom,
        center: { lat: view.centerLat, lng: view.centerLng },
        scale: 2
      })
    };
    this.cdr.detectChanges();
  }

  private loadHeadingFont(): void {
    if (typeof document === 'undefined' || document.getElementById(MONTSERRAT_LINK_ID)) return;
    const link = document.createElement('link');
    link.id = MONTSERRAT_LINK_ID;
    link.rel = 'stylesheet';
    link.href = MONTSERRAT_URL;
    document.head.appendChild(link);
  }
}
