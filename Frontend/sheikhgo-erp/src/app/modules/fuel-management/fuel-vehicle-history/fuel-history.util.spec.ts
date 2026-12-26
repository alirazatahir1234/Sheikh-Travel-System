import { FuelReading } from '../../../core/models/fuel-management.model';
import { activeTimeZone, setActiveTimeZone } from '../../../core/utils/zoned-time.util';
import {
  GAP_MS, buildFuelChart, customRange, fuelPoints, mergeReadings, presetRange, timeTicks
} from './fuel-history.util';

const reading = (id: number, deviceTimestamp: string, litres: number | null = 40): FuelReading => ({
  id, vehicleId: 1, rawValue: 3, calibratedLiters: litres, fuelPercentage: litres == null ? null : litres,
  readingSource: 'Traccar', deviceTimestamp
});

describe('fuel history helpers', () => {
  const zoneBefore = activeTimeZone();
  // 24 Dec 2026, 01:30 in Karachi (UTC+5): still 23 Dec in UTC.
  const now = new Date('2026-12-23T20:30:00Z');

  beforeEach(() => setActiveTimeZone('Asia/Karachi'));
  afterEach(() => setActiveTimeZone(zoneBefore));

  it('starts "today" at company midnight, not UTC midnight', () => {
    expect(presetRange('today', now).from.toISOString()).toBe('2026-12-23T19:00:00.000Z');
    expect(presetRange('7d', now).from.toISOString()).toBe('2026-12-16T20:30:00.000Z');
    expect(presetRange('30d', now).to).toBe(now);
  });

  it('takes whole company days for chosen dates, and stops at now', () => {
    const past = customRange('2026-12-20', '2026-12-21', now)!;
    expect(past.from.toISOString()).toBe('2026-12-19T19:00:00.000Z');
    expect(past.to.toISOString()).toBe('2026-12-21T18:59:59.999Z');
    expect(customRange('2026-12-20', '2026-12-24', now)!.to).toEqual(now);
  });

  it('refuses dates that are missing, reversed or in the future', () => {
    expect(customRange('', '2026-12-21', now)).toBeNull();
    expect(customRange('2026-12-22', '2026-12-21', now)).toBeNull();
    expect(customRange('2026-12-26', '2026-12-27', now)).toBeNull();
  });

  it('reads API times without a zone as UTC and draws oldest first', () => {
    const points = fuelPoints([reading(2, '2026-12-23T12:10:00', 39), reading(1, '2026-12-23T12:00:00', 40)]);
    expect(points.map(p => p.y)).toEqual([40, 39]);
    expect(points[0].x).toBe(Date.parse('2026-12-23T12:00:00Z'));
  });

  it('breaks the line in a long silence only', () => {
    const start = Date.parse('2026-12-23T00:00:00Z');
    const at = (ms: number) => new Date(start + ms).toISOString();
    const points = fuelPoints([reading(1, at(0)), reading(2, at(GAP_MS)), reading(3, at(2 * GAP_MS + 1))]);
    expect(points.map(p => p.y)).toEqual([40, 40, null, 40]);
  });

  it('leaves out readings without litres, and draws no chart when none has them', () => {
    expect(fuelPoints([reading(1, '2026-12-23T12:00:00', null), reading(2, '2026-12-23T12:05:00', 0)]).map(p => p.y)).toEqual([0]);
    expect(buildFuelChart([reading(1, '2026-12-23T12:00:00', null)], 70, '#0F766E')).toBeNull();
  });

  it('puts the low-fuel line at 15% of the tank, and leaves it out for an unknown tank', () => {
    const one = [reading(1, '2026-12-23T12:00:00')];
    const known = buildFuelChart(one, 70, '#0F766E')!;
    expect(known.lowFuelLitres).toBe(10.5);
    expect(known.data.datasets.length).toBe(2);
    expect(buildFuelChart(one, 0, '#0F766E')!.data.datasets.length).toBe(1);
  });

  it('writes the axis and the tooltip in company time', () => {
    const { options } = buildFuelChart([reading(1, '2026-12-20T12:00:00'), reading(2, '2026-12-23T12:41:00')], 70, '#0F766E')!;
    const tooltip = options.plugins!.tooltip!.callbacks!;
    const x = Date.parse('2026-12-23T19:41:00Z');
    expect((tooltip.title as any)([{ parsed: { x } }])).toBe('24 Dec, 12:41 AM');
    expect((tooltip.label as any)({ raw: { x, y: 44.83, percent: 64.04 } })).toBe('44.8 L · 64% of tank');
    expect((options.scales!['x']!.ticks as any).callback(x)).toBe('24 Dec');
  });

  it('marks company midnights for days and round hours for a short span', () => {
    const days = timeTicks(Date.parse('2026-12-16T20:30:00Z'), Date.parse('2026-12-23T20:30:00Z'));
    expect(days.length).toBe(7);
    expect(new Date(days[0]).toISOString()).toBe('2026-12-17T19:00:00.000Z');
    const hours = timeTicks(Date.parse('2026-12-23T04:10:00Z'), Date.parse('2026-12-23T10:10:00Z'));
    expect(new Date(hours[0]).toISOString()).toBe('2026-12-23T05:00:00.000Z');
    expect(hours.length).toBe(6);
  });

  it('does not show the same reading twice when pages overlap', () => {
    const a = reading(3, '2026-12-23T12:10:00');
    const b = reading(2, '2026-12-23T12:05:00');
    const c = reading(1, '2026-12-23T12:00:00');
    expect(mergeReadings([a, b], [b, c]).map(r => r.id)).toEqual([3, 2, 1]);
  });
});
