import { Chart, registerables } from 'chart.js';
import { WHOLE_NUMBER_TICKS, createAppChart, hasChartData } from './chart.util';

Chart.register(...registerables);

describe('chart.util', () => {
  describe('hasChartData', () => {
    it('is false when there is nothing to plot', () => {
      expect(hasChartData(undefined)).toBeFalse();
      expect(hasChartData(null)).toBeFalse();
      expect(hasChartData([])).toBeFalse();
    });

    it('is false when every value is zero or not a number (QA DASH-005 / ANA-001)', () => {
      expect(hasChartData([0, 0, 0, 0, 0, 0, 0])).toBeFalse();
      expect(hasChartData([0, null, undefined, NaN])).toBeFalse();
    });

    it('is true as soon as one value is non-zero, including a loss', () => {
      expect(hasChartData([0, 0, 1])).toBeTrue();
      expect(hasChartData([0, -250])).toBeTrue();
    });
  });

  describe('WHOLE_NUMBER_TICKS', () => {
    let host: HTMLDivElement;

    beforeEach(() => {
      host = document.createElement('div');
      host.style.width = '400px';
      host.style.height = '300px';
      document.body.appendChild(host);
    });

    afterEach(() => host.remove());

    function yTicks(ticks: object): number[] {
      const canvas = document.createElement('canvas');
      host.appendChild(canvas);
      const chart = createAppChart(canvas, {
        type: 'bar',
        data: { labels: ['Mon', 'Tue'], datasets: [{ data: [1, 2] }] },
        options: { animation: false, responsive: false, scales: { y: { beginAtZero: true, ticks } } }
      });
      const values = chart.scales['y'].ticks.map((t: { value: number }) => t.value);
      chart.destroy();
      return values;
    }

    it('documents the defect: a small whole-amount axis gets fractional ticks by default', () => {
      expect(yTicks({}).some(v => !Number.isInteger(v))).toBeTrue();
    });

    it('keeps every tick whole', () => {
      const values = yTicks({ ...WHOLE_NUMBER_TICKS });
      expect(values.length).toBeGreaterThan(1);
      expect(values.every(v => Number.isInteger(v))).toBeTrue();
    });
  });
});
