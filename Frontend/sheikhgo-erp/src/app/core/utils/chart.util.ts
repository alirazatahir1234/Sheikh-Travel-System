import { Chart, ChartConfiguration, ChartItem, ChartOptions } from 'chart.js';

/** Chart instance type for mixed bar/line/doughnut screens (Chart.js generics are overly strict). */
export type AppChartInstance = Chart<any, any, any>;

/** Chart options type compatible with ui-chart and direct Chart() construction. */
export type AppChartOptions = ChartOptions<any>;

type AppChartConfiguration = ChartConfiguration<any, any, any>;

/** Creates a Chart.js instance without strict per-chart-type generic checks. */
export function createAppChart(item: ChartItem, config: AppChartConfiguration): AppChartInstance {
  return new Chart(item, config);
}

/**
 * The one empty-chart rule (dashboard and Reports): a chart is drawn only when at least one plotted
 * value is a real, non-zero number. With nothing but zeros Chart.js invents a 0–1 axis in 0.1 steps,
 * which reads as data — the screen shows its empty state instead.
 */
export function hasChartData(values: ReadonlyArray<number | null | undefined> | null | undefined): boolean {
  return !!values?.some(v => typeof v === 'number' && Number.isFinite(v) && v !== 0);
}

/**
 * Tick options for money and count axes: steps are whole numbers, so an axis for whole amounts never
 * shows 0.1 / 0.5 in between. Spread into `scales.<axis>.ticks`.
 */
export const WHOLE_NUMBER_TICKS: Readonly<{ precision: number }> = { precision: 0 };
