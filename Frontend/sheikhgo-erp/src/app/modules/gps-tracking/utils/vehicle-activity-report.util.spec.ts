import {
  axisDayLabels,
  buildLogRows,
  buildTripRows,
  columnWidth,
  compassLabel,
  contentWidth,
  coordsLabel,
  coordsUrl,
  dayBars,
  fitMapView,
  formatNumber,
  paginateRows,
  projectToBox,
  REPORT_LAYOUT,
  reportDate,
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
} from './vehicle-activity-report.util';
import {
  ReportDay,
  ReportPositionRow,
  ReportRoutePoint,
  ReportTrip,
  ReportTripDay
} from '../../../core/models/gps-tracking.model';

const KARACHI = 'Asia/Karachi';

describe('vehicle activity report — dates and numbers', () => {
  // 26 Nov 2026, 07:01 in Karachi (UTC+5)
  const instant = '2026-11-26T02:01:00Z';

  it('shows times on the 24-hour clock in the report zone, not the browser zone', () => {
    expect(reportTime(instant, KARACHI)).toBe('07:01');
    expect(reportTime('2026-11-26T11:09:00Z', KARACHI)).toBe('16:09');
    expect(reportDate(instant, KARACHI)).toBe('26 Nov');
    expect(reportDateTime(instant, KARACHI)).toBe('26 Nov 07:01');
    expect(reportDateTimeLong(instant, KARACHI)).toBe('26 Nov 2026, 07:01');
  });

  it('puts an instant just before local midnight on the local day, not the UTC day', () => {
    // 21:30 UTC on the 25th is 02:30 on the 26th in Karachi.
    expect(reportDayKeyOf('2026-11-25T21:30:00Z', KARACHI)).toBe('2026-11-26');
    expect(reportDate('2026-11-25T21:30:00Z', KARACHI)).toBe('26 Nov');
  });

  it('formats a day key as a calendar date', () => {
    expect(reportDayKey('2026-11-26')).toBe('26 Nov');
    expect(reportDayKey('2026-10-30', 'long')).toBe('Fri, 30 Oct 2026');
    expect(reportDayKey('not-a-date')).toBe('not-a-date');
  });

  it('joins a range of days', () => {
    expect(reportDayRange('2026-10-28', '2026-10-28')).toBe('28 Oct');
    expect(reportDayRange('2026-10-28', '2026-10-29')).toBe('28–29 Oct');
    expect(reportDayRange('2026-10-30', '2026-11-02')).toBe('30 Oct – 02 Nov');
  });

  it('writes the period as days, with both years only when they differ', () => {
    expect(reportPeriodDays('2026-10-28T11:09:00Z', '2026-11-27T11:09:00Z', KARACHI)).toBe('28 Oct – 27 Nov 2026');
    expect(reportPeriodDays('2026-12-28T11:09:00Z', '2027-01-03T11:09:00Z', KARACHI)).toBe('28 Dec 2026 – 03 Jan 2027');
    expect(reportPeriodDays('2026-11-27T02:00:00Z', '2026-11-27T11:09:00Z', KARACHI)).toBe('27 Nov 2026');
  });

  it('formats durations as the design does', () => {
    expect(reportDuration(52)).toBe('52m');
    expect(reportDuration(101)).toBe('1h 41m');
    expect(reportDuration(124)).toBe('2h 04m');
    expect(reportDuration(900)).toBe('15h');
    expect(reportDuration(0)).toBe('0m');
    expect(reportHours(10020)).toBe('167');
    expect(reportHours(41 * 60)).toBe('41');
  });

  it('formats numbers with thousands separators', () => {
    expect(formatNumber(2248.8)).toBe('2,248.8');
    expect(formatNumber(1501, 0)).toBe('1,501');
    expect(formatNumber(48)).toBe('48.0');
    expect(formatNumber(null)).toBe('—');
  });

  it('labels the zone offset', () => {
    expect(zoneOffsetLabel(KARACHI, instant)).toBe('UTC+05:00');
    expect(zoneOffsetLabel('UTC', instant)).toBe('UTC+00:00');
    expect(zoneOffsetLabel('Asia/Kolkata', instant)).toBe('UTC+05:30');
  });

  it('names a heading by compass point and degrees', () => {
    expect(compassLabel(341)).toBe('NNW 341°');
    expect(compassLabel(215)).toBe('SW 215°');
    expect(compassLabel(272)).toBe('W 272°');
    expect(compassLabel(87)).toBe('E 87°');
    expect(compassLabel(0)).toBe('N 0°');
    expect(compassLabel(359.6)).toBe('N 0°');
    expect(compassLabel(null)).toBe('—');
  });

  it('writes coordinates to five decimals and links the same point', () => {
    expect(coordsLabel(32.2314, 74.661782)).toBe('32.23140, 74.66178');
    expect(coordsUrl(32.2314, 74.661782)).toBe('https://maps.google.com/?q=32.23140,74.66178');
  });

  it('builds a file-name-safe title', () => {
    expect(reportFileTitle('BWY 217', '2026-10-28T11:09:00Z', '2026-11-27T11:09:00Z', KARACHI))
      .toBe('Vehicle activity report - BWY 217 - 28 Oct to 27 Nov 2026');
    expect(reportFileTitle('LE/12:34', '2026-11-27T02:00:00Z', '2026-11-27T11:09:00Z', KARACHI))
      .toBe('Vehicle activity report - LE 12 34 - 27 Nov 2026');
  });
});

describe('vehicle activity report — distance per day', () => {
  const day = (date: string, distanceKm: number): ReportDay => ({ date, distanceKm, drivingMinutes: 0, tripCount: 0 });

  it('fills the chart height with the tallest day and keeps a sliver for a quiet one', () => {
    const bars = dayBars([day('2026-11-06', 337.8), day('2026-11-07', 1), day('2026-11-08', 168.9)], 77.5);

    expect(bars.map(b => b.heightPx)).toEqual([146, 2, 73]);
    expect(bars[0].title).toBe('06 Nov · 337.8 km');
  });

  it('marks a day strong only when it is more than twice the average per day', () => {
    const bars = dayBars([day('2026-11-06', 337.8), day('2026-11-15', 143.7), day('2026-11-21', 167.7)], 77.5);

    expect(bars.map(b => b.strong)).toEqual([true, false, true]);
  });

  it('draws slivers, none strong, when nothing was driven', () => {
    const bars = dayBars([day('2026-11-06', 0), day('2026-11-07', 0)], 0);

    expect(bars.map(b => b.heightPx)).toEqual([2, 2]);
    expect(bars.some(b => b.strong)).toBeFalse();
  });

  it('spreads five axis labels over the days, first and last included', () => {
    const days: ReportDay[] = [];
    for (let i = 0; i < 29; i++) {
      const d = new Date(Date.UTC(2026, 9, 30 + i));
      days.push(day(d.toISOString().slice(0, 10), 10));
    }

    expect(axisDayLabels(days)).toEqual(['30 Oct', '06 Nov', '13 Nov', '20 Nov', '27 Nov']);
    expect(axisDayLabels(days.slice(0, 3))).toEqual(['30 Oct', '31 Oct', '01 Nov']);
  });
});

describe('vehicle activity report — table rows', () => {
  const trip = (number: number, date: string): ReportTrip => ({
    number,
    date,
    startTime: `${date}T02:00:00Z`,
    endTime: `${date}T03:00:00Z`,
    durationMinutes: 60,
    distanceKm: 20,
    maxSpeedKmh: 50,
    avgSpeedKmh: 20,
    from: { latitude: 1, longitude: 2 },
    to: { latitude: 3, longitude: 4 }
  });
  const tripDay = (date: string, tripCount: number, notListedTripCount: number): ReportTripDay => ({
    date,
    tripCount,
    notListedTripCount,
    drivingMinutes: 60 * tripCount,
    distanceKm: 20 * tripCount
  });

  it('lists each day\'s trips and then its total row', () => {
    const rows = buildTripRows(
      [trip(1, '2026-11-26'), trip(2, '2026-11-26'), trip(3, '2026-11-27')],
      [tripDay('2026-11-26', 2, 0), tripDay('2026-11-27', 1, 0)]
    );

    expect(rows.map(r => r.kind)).toEqual(['trip', 'trip', 'total', 'trip', 'total']);
    expect(rows.filter(r => r.kind === 'trip').map(r => (r.kind === 'trip' ? r.firstOfDay : null)))
      .toEqual([true, false, true]);
  });

  it('accounts for every trip of a day: listed rows plus not listed equals the day\'s trip count', () => {
    const days = [tripDay('2026-11-26', 5, 2), tripDay('2026-11-27', 1, 1), tripDay('2026-11-28', 2, 0)];
    const rows = buildTripRows(
      [trip(1, '2026-11-26'), trip(2, '2026-11-26'), trip(3, '2026-11-26'), trip(4, '2026-11-28'), trip(5, '2026-11-28')],
      days
    );

    for (const row of rows) {
      if (row.kind !== 'total') continue;
      expect(row.listed + row.day.notListedTripCount).withContext(row.day.date).toBe(row.day.tripCount);
    }
    // A day whose only trip is too short to list still gets its total row.
    expect(rows.some(r => r.kind === 'total' && r.day.date === '2026-11-27' && r.listed === 0)).toBeTrue();
  });

  it('says in the total row how many trips are not listed', () => {
    expect(tripDayTotalLabel(tripDay('2026-11-26', 3, 0), 0.5)).toBe('26 Nov total · 3 trips');
    expect(tripDayTotalLabel(tripDay('2026-11-26', 5, 2), 0.5)).toBe('26 Nov total · 5 trips (2 under 0.5 km not listed)');
    expect(tripDayTotalLabel(tripDay('2026-11-27', 1, 0), 0.5)).toBe('27 Nov total · 1 trip');
  });

  it('puts a heading row in front of each day of the position log', () => {
    const position = (date: string): ReportPositionRow => ({
      time: `${date}T02:00:00Z`,
      date,
      status: 'parked',
      latitude: 1,
      longitude: 2,
      speedKmh: 0,
      ignition: 'off',
      distanceSoFarKm: 0,
      mergedPoints: 1,
      overnight: false
    });

    const rows = buildLogRows([position('2026-10-30'), position('2026-10-30'), position('2026-10-31')]);

    expect(rows.map(r => (r.kind === 'day' ? r.date : 'row')))
      .toEqual(['2026-10-30', 'row', 'row', '2026-10-31', 'row']);
  });
});

describe('vehicle activity report — pages', () => {
  it('keeps the section geometry inside the A4 landscape page', () => {
    expect(REPORT_LAYOUT.pageWidth).toBe(1123);
    expect(REPORT_LAYOUT.pageHeight).toBe(794);
    expect(sectionBodyHeight()).toBe(628);
    expect(contentWidth()).toBe(1027);
    expect(columnWidth()).toBe(503.5);
  });

  it('never splits a row and covers every row exactly once', () => {
    const heights = [60, 60, 40, 60, 60, 40, 60, 60, 60, 40];
    const pages = paginateRows(heights, { firstCapacity: 150, nextCapacity: 200 });

    expect(pages[0].start).toBe(0);
    expect(pages[pages.length - 1].end).toBe(heights.length);
    for (let i = 1; i < pages.length; i++) expect(pages[i].start).toBe(pages[i - 1].end);

    pages.forEach((page, i) => {
      const used = heights.slice(page.start, page.end).reduce((a, b) => a + b, 0);
      expect(used).withContext(`page ${i}`).toBeLessThanOrEqual(i === 0 ? 150 : 200);
      expect(page.end).toBeGreaterThan(page.start);
    });
  });

  it('moves a day heading to the next page rather than leave it alone at the bottom', () => {
    // Rows: 60, 60, [heading 30], 60. Capacity 160: the heading would fit, its first row would not.
    const pages = paginateRows([60, 60, 30, 60], {
      firstCapacity: 160,
      nextCapacity: 160,
      keepWithNext: [false, false, true, false]
    });

    expect(pages).toEqual([{ start: 0, end: 2 }, { start: 2, end: 4 }]);
  });

  it('keeps the last trip of a day with the day total row', () => {
    // trip, trip, total. Capacity fits two trips but not the total: the second trip moves with it.
    const pages = paginateRows([60, 60, 30], {
      firstCapacity: 130,
      nextCapacity: 130,
      keepWithNext: [false, true, false]
    });

    expect(pages).toEqual([{ start: 0, end: 1 }, { start: 1, end: 3 }]);
  });

  it('counts the repeated day heading against a page that starts mid-day', () => {
    const heights = [30, 50, 50, 50, 50];
    const pages = paginateRows(heights, {
      firstCapacity: 130,
      nextCapacity: 130,
      keepWithNext: [true, false, false, false, false],
      leadHeight: i => (i === 0 ? 0 : 30)
    });

    // Page 1: heading + 2 rows (130). Page 2: repeated heading (30) + 2 rows (100).
    expect(pages).toEqual([{ start: 0, end: 3 }, { start: 3, end: 5 }]);
  });

  it('gives a row taller than a page a page to itself', () => {
    const pages = paginateRows([50, 500, 50], { firstCapacity: 100, nextCapacity: 100 });

    expect(pages).toEqual([{ start: 0, end: 1 }, { start: 1, end: 2 }, { start: 2, end: 3 }]);
  });

  it('returns one empty page for an empty table', () => {
    expect(paginateRows([], { firstCapacity: 100, nextCapacity: 100 })).toEqual([{ start: 0, end: 0 }]);
  });

  it('takes as many rows as fit a column, and at least one when any are left', () => {
    expect(takeRows([40, 40, 40, 40], 0, 100)).toBe(2);
    expect(takeRows([40, 40, 40, 40], 2, 100)).toBe(2);
    expect(takeRows([40, 40, 40, 40], 4, 100)).toBe(0);
    expect(takeRows([300, 40], 0, 100)).toBe(1);
  });
});

describe('vehicle activity report — route overview', () => {
  const width = 512;
  const height = 353;
  // Pasrur / Sialkot towards Islamabad: the kind of spread the mockup shows.
  const points: ReportRoutePoint[] = [
    { latitude: 32.2314, longitude: 74.66178 },
    { latitude: 32.61294, longitude: 74.02841 },
    { latitude: 33.23295, longitude: 73.32537 },
    { latitude: 33.45525, longitude: 73.21728 },
    { latitude: 32.17677, longitude: 74.34524 }
  ];

  it('fits every point inside the map box with the padding to spare', () => {
    const view = fitMapView(points, width, height, 24)!;

    expect(Number.isInteger(view.zoom)).toBeTrue();
    for (const p of points) {
      const { x, y } = projectToBox(p, view, width, height);
      expect(x).toBeGreaterThanOrEqual(24 - 0.5);
      expect(x).toBeLessThanOrEqual(width - 24 + 0.5);
      expect(y).toBeGreaterThanOrEqual(24 - 0.5);
      expect(y).toBeLessThanOrEqual(height - 24 + 0.5);
    }
  });

  it('picks the highest zoom that still fits: one level more would not', () => {
    const view = fitMapView(points, width, height, 24)!;
    const tighter = { ...view, zoom: view.zoom + 1 };

    const outside = points.some(p => {
      const { x, y } = projectToBox(p, tighter, width, height);
      return x < 24 || x > width - 24 || y < 24 || y > height - 24;
    });
    expect(outside).toBeTrue();
  });

  it('puts north up and east right', () => {
    const view = fitMapView(points, width, height)!;
    const north = projectToBox({ latitude: 33.45525, longitude: 73.21728 }, view, width, height);
    const south = projectToBox({ latitude: 32.17677, longitude: 74.34524 }, view, width, height);

    expect(north.y).toBeLessThan(south.y);
    expect(north.x).toBeLessThan(south.x);
  });

  it('centres a single point at a street-level zoom', () => {
    const view = fitMapView([points[0]], width, height, 24, 16)!;
    const { x, y } = projectToBox(points[0], view, width, height);

    expect(view.zoom).toBe(16);
    expect(x).toBeCloseTo(width / 2, 3);
    expect(y).toBeCloseTo(height / 2, 3);
  });

  it('has no view without points', () => {
    expect(fitMapView([], width, height)).toBeNull();
  });

  it('draws the track as one path through the points in order', () => {
    const view = fitMapView(points, width, height)!;
    const path = trackPath(points, view, width, height);

    expect(path.startsWith('M')).toBeTrue();
    expect(path.split(' L').length).toBe(points.length);
    expect(trackPath([points[0]], view, width, height)).toBe('');
  });
});
