import { formatDate } from '@angular/common';
import { ChartData } from 'chart.js';
import { FuelReading, VehicleFuelStatus } from '../../../core/models/fuel-management.model';
import { AppChartOptions } from '../../../core/utils/chart.util';
import {
  fromZonedDateTimeLocal, toDate, zoneOffsetString, zonedAddDays, zonedEndOfDay, zonedStartOfDay
} from '../../../core/utils/zoned-time.util';

/** The API reports `LowFuel` below this share of the tank. */
export const LOW_FUEL_PERCENT = 15;

/** Silence longer than this breaks the line: a line across it would invent fuel levels. */
export const GAP_MS = 2 * 3_600_000;

export type FuelRangePreset = 'today' | '7d' | '30d';

export interface FuelRange {
  from: Date;
  to: Date;
}

export function presetRange(preset: FuelRangePreset, now = new Date()): FuelRange {
  switch (preset) {
    case 'today': return { from: zonedStartOfDay(now), to: now };
    case '30d': return { from: zonedAddDays(now, -30), to: now };
    default: return { from: zonedAddDays(now, -7), to: now };
  }
}

/** Whole company-time days from two date inputs, ending now at the latest. Null when they are not a usable range. */
export function customRange(fromDay: string, toDay: string, now = new Date()): FuelRange | null {
  const from = fromZonedDateTimeLocal(fromDay);
  const lastDay = fromZonedDateTimeLocal(toDay);
  if (!from || !lastDay || from > lastDay || from > now) return null;
  const end = zonedEndOfDay(lastDay);
  return { from, to: end < now ? end : now };
}

/** Adds an older page. A reading that arrived in between shifts the pages, so the same one can come twice. */
export function mergeReadings(loaded: FuelReading[], older: FuelReading[]): FuelReading[] {
  const seen = new Set(loaded.map(r => r.id));
  return [...loaded, ...older.filter(r => !seen.has(r.id))];
}

export function hasLitres(readings: FuelReading[]): boolean {
  return readings.some(r => r.calibratedLiters != null);
}

/** Same colour steps as the fuel dashboard. */
export function fuelBarClass(percentage: number | null | undefined): string {
  if (!percentage) return 'bar-empty';
  if (percentage < 15) return 'bar-critical';
  if (percentage < 30) return 'bar-low';
  if (percentage < 60) return 'bar-medium';
  return 'bar-full';
}

export const FUEL_STATUS: Record<VehicleFuelStatus['status'], { label: string; css: string }> = {
  Normal: { label: 'Normal', css: 'status-ok' },
  LowFuel: { label: 'Low fuel', css: 'status-warn' },
  Alert: { label: 'Alert', css: 'status-danger' },
  NoSensor: { label: 'No sensor', css: 'status-muted' },
  NoData: { label: 'No data', css: 'status-muted' }
};

export interface FuelPoint {
  x: number;
  y: number | null;
  percent?: number | null;
}

/** Oldest first, with an empty point inside every long silence so the line breaks there. */
export function fuelPoints(readings: FuelReading[]): FuelPoint[] {
  const points: FuelPoint[] = readings
    .filter(r => r.calibratedLiters != null)
    .map(r => ({ x: toDate(r.deviceTimestamp)?.getTime() ?? NaN, y: r.calibratedLiters!, percent: r.fuelPercentage }))
    .filter(p => Number.isFinite(p.x))
    .sort((a, b) => a.x - b.x);

  const out: FuelPoint[] = [];
  for (const p of points) {
    const previous = out.at(-1);
    if (previous && p.x - previous.x > GAP_MS) out.push({ x: (previous.x + p.x) / 2, y: null });
    out.push(p);
  }
  return out;
}

const MINUTE = 60_000;
const HOUR = 60 * MINUTE;
const SHORT_STEPS = [5 * MINUTE, 15 * MINUTE, 30 * MINUTE, HOUR, 3 * HOUR, 6 * HOUR];
const MAX_TICKS = 8;

/** Axis marks on round company-time moments: midnights for a span of days, round hours for a short one. */
export function timeTicks(min: number, max: number): number[] {
  const span = max - min;
  const step = SHORT_STEPS.find(s => span / s <= MAX_TICKS);
  const ticks: number[] = [];
  let t = zonedStartOfDay(min).getTime();
  if (step) {
    t += Math.ceil((min - t) / step) * step;
    for (; t <= max; t += step) ticks.push(t);
    return ticks;
  }
  const days = Math.ceil(span / (24 * HOUR) / MAX_TICKS);
  for (; t <= max; t = zonedAddDays(t, days).getTime()) {
    if (t >= min) ticks.push(t);
  }
  return ticks;
}

export interface FuelChart {
  data: ChartData;
  options: AppChartOptions;
  hasGaps: boolean;
  /** Litres at the low-fuel line; null when the tank size is unknown. */
  lowFuelLitres: number | null;
}

/** Null when no reading has litres. */
export function buildFuelChart(readings: FuelReading[], tankLitres: number, color: string): FuelChart | null {
  const points = fuelPoints(readings);
  if (!points.length) return null;

  const lastIndex = points.length - 1;
  let min = points[0].x;
  let max = points[lastIndex].x;
  if (min === max) {
    min -= 30 * MINUTE;
    max += 30 * MINUTE;
  }
  const ticks = timeTicks(min, max);
  const byDay = max - min > SHORT_STEPS.at(-1)! * MAX_TICKS;
  // Written the same way as the times on the page (tenantDate), in company time.
  const inCompanyTime = (ms: number, format: string): string => formatDate(ms, format, 'en-US', zoneOffsetString(ms));
  const lowFuelLitres = tankLitres > 0 ? (tankLitres * LOW_FUEL_PERCENT) / 100 : null;

  const datasets: unknown[] = [{
    label: 'Fuel level',
    data: points,
    borderColor: color,
    backgroundColor: `${color}1A`,
    borderWidth: 2,
    fill: true,
    spanGaps: false,
    // The newest reading sits on the edge: let its dot be drawn whole.
    clip: 8,
    pointBackgroundColor: color,
    pointBorderColor: '#fff',
    pointBorderWidth: 2,
    // Only the newest reading, and a reading alone between two silences (no line would show it).
    pointRadius: (ctx: { dataIndex: number }) => {
      const i = ctx.dataIndex;
      const alone = (points[i - 1]?.y ?? null) === null && (points[i + 1]?.y ?? null) === null;
      return i === lastIndex || alone ? 5 : 0;
    },
    pointHoverRadius: 5
  }];
  if (lowFuelLitres != null) {
    datasets.push({
      label: 'Low fuel',
      data: [{ x: min, y: lowFuelLitres }, { x: max, y: lowFuelLitres }],
      borderColor: '#64748B',
      borderWidth: 1.5,
      borderDash: [6, 4],
      fill: false,
      pointRadius: 0,
      pointHoverRadius: 0
    });
  }

  return {
    data: { datasets } as ChartData,
    hasGaps: points.some(p => p.y === null),
    lowFuelLitres,
    options: {
      responsive: true,
      maintainAspectRatio: false,
      animation: false,
      layout: { padding: { right: 8 } },
      interaction: { mode: 'nearest', axis: 'x', intersect: false },
      plugins: {
        legend: { display: false },
        tooltip: {
          displayColors: false,
          filter: (item: { datasetIndex: number }) => item.datasetIndex === 0,
          callbacks: {
            title: (items: { parsed: { x: number } }[]) => items.length
              ? inCompanyTime(items[0].parsed.x, 'd MMM, h:mm a')
              : '',
            label: (item: { raw: FuelPoint }) => {
              const litres = `${(item.raw.y ?? 0).toFixed(1)} L`;
              return item.raw.percent != null ? `${litres} · ${Math.round(item.raw.percent)}% of tank` : litres;
            }
          }
        }
      },
      scales: {
        x: {
          type: 'linear',
          min,
          max,
          grid: { display: false },
          afterBuildTicks: (axis: { ticks: { value: number }[] }) => { axis.ticks = ticks.map(value => ({ value })); },
          ticks: {
            color: '#64748B',
            maxRotation: 0,
            autoSkipPadding: 12,
            callback: (value: number | string) => inCompanyTime(Number(value), byDay ? 'd MMM' : 'h:mm a')
          }
        },
        y: {
          min: 0,
          suggestedMax: tankLitres > 0 ? tankLitres : 10,
          grid: { color: 'rgba(15, 23, 42, 0.06)' },
          ticks: { color: '#64748B', precision: 0 }
        }
      }
    }
  };
}
