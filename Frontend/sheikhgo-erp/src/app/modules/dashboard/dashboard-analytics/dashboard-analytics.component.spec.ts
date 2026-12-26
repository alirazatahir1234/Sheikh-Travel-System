import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { Chart } from 'chart.js';
import { DashboardAnalyticsComponent } from './dashboard-analytics.component';

/**
 * QA DASH-005: with an all-zero week the revenue chart drew a 0–1 axis in 0.1 steps above the text
 * "No booking revenue in the last 7 days yet." The rule now: no data → the empty state, no axis.
 */
describe('DashboardAnalyticsComponent', () => {
  let fixture: ComponentFixture<DashboardAnalyticsComponent>;
  let el: HTMLElement;

  const week = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [DashboardAnalyticsComponent] });
    fixture = TestBed.createComponent(DashboardAnalyticsComponent);
    el = fixture.nativeElement as HTMLElement;
    fixture.componentRef.setInput('revenueLabels', week);
  });

  afterEach(() => fixture.destroy());

  function render(inputs: Record<string, unknown>): void {
    for (const [name, value] of Object.entries(inputs)) fixture.componentRef.setInput(name, value);
    fixture.detectChanges();
    tick(20); // requestAnimationFrame
    fixture.detectChanges();
  }

  function revenueCard(): HTMLElement {
    return el.querySelector('.chart-card--revenue') as HTMLElement;
  }

  function revenueChart(): Chart | undefined {
    const canvas = revenueCard().querySelector('canvas');
    return canvas ? Chart.getChart(canvas) : undefined;
  }

  it('shows the empty state and draws no axis when every day is zero', fakeAsync(() => {
    render({ revenueValues: [0, 0, 0, 0, 0, 0, 0], revenueTotal: 0 });

    expect(revenueCard().querySelector('canvas')).toBeNull();
    expect(revenueCard().textContent).toContain('No booking revenue in the last 7 days yet.');
  }));

  it('draws the chart with whole-number ticks when there is revenue', fakeAsync(() => {
    render({ revenueValues: [0, 1, 0, 2, 0, 0, 0], revenueTotal: 3 });

    const chart = revenueChart();
    expect(chart).toBeDefined();
    expect(revenueCard().textContent).not.toContain('No booking revenue');
    const ticks = chart!.scales['y'].ticks.map(t => t.value);
    expect(ticks.every(v => Number.isInteger(v))).withContext(ticks.join(', ')).toBeTrue();
  }));

  it('keeps tooltips enabled on the revenue chart (QA DASH-006)', fakeAsync(() => {
    render({ revenueValues: [0, 1500, 0, 2500, 0, 0, 0], revenueTotal: 4000 });

    expect(revenueChart()!.options.plugins?.tooltip?.enabled).not.toBeFalse();
  }));

  it('removes the chart again when a refresh comes back with no revenue', fakeAsync(() => {
    render({ revenueValues: [0, 1, 0, 2, 0, 0, 0], revenueTotal: 3 });
    expect(revenueChart()).toBeDefined();

    render({ revenueValues: [0, 0, 0, 0, 0, 0, 0], revenueTotal: 0 });

    expect(revenueCard().querySelector('canvas')).toBeNull();
    expect(revenueCard().textContent).toContain('No booking revenue in the last 7 days yet.');
  }));

  it('says the load failed — not "no revenue yet", and no zero total — when the source request failed', fakeAsync(() => {
    render({ revenueValues: [0, 0, 0, 0, 0, 0, 0], revenueTotal: 0, revenueFailed: true, fleetFailed: true, bookingFailed: true });

    expect(revenueCard().querySelector('canvas')).toBeNull();
    expect(revenueCard().querySelector('.chart-meta')).toBeNull();
    expect(revenueCard().textContent).toContain('Booking revenue could not be loaded');
    expect(revenueCard().textContent).not.toContain('No booking revenue');
    expect(el.textContent).toContain('Booking status could not be loaded');
    expect(el.textContent).not.toContain('No booking status data');
    expect(el.textContent).toContain('Fleet snapshot could not be loaded');
    expect(el.textContent).not.toContain('No fleet utilization data yet.');
  }));

  it('shows why there is no weekly figure — no chart, no total, no comparison — when it cannot be totalled', fakeAsync(() => {
    render({
      revenueValues: [0, 1, 0, 2, 0, 0, 0],
      revenueTotal: 3,
      revenueTrend: '+50%',
      revenueTrendDetail: 'booking revenue vs prior week',
      revenueUnavailable: 'Weekly revenue is not shown: there are too many bookings in the last 14 days to total here.'
    });

    expect(revenueCard().querySelector('canvas')).toBeNull();
    expect(revenueCard().querySelector('.chart-meta')).toBeNull();
    expect(revenueCard().textContent).toContain('too many bookings in the last 14 days');
    expect(revenueCard().textContent).not.toContain('No booking revenue');
    expect(revenueCard().textContent).not.toContain('+50%');
  }));

  describe('bookings by status card', () => {
    function donutCard(): HTMLElement {
      return el.querySelector('.chart-card--donut') as HTMLElement;
    }

    it('shows its skeleton, not a ring, while its own report is still on its way', fakeAsync(() => {
      render({ bookingLabels: ['Completed'], bookingValues: [4], bookingTotal: 4, bookingLoading: true });

      expect(donutCard().querySelector('canvas')).toBeNull();
      expect(donutCard().querySelector('[aria-busy="true"]')).not.toBeNull();
      expect(donutCard().textContent).not.toContain('No booking status data');

      render({ bookingLoading: false });
      expect(donutCard().querySelector('canvas')).not.toBeNull();
      expect(Chart.getChart(donutCard().querySelector('canvas')!)).toBeDefined();
    }));

    it('says why it is empty when the role may not read the report', fakeAsync(() => {
      render({ bookingUnavailable: 'Booking status is not shown: your role cannot view reports.' });

      expect(donutCard().querySelector('canvas')).toBeNull();
      expect(donutCard().textContent).toContain('your role cannot view reports');
      expect(donutCard().textContent).not.toContain('No booking status data');
      expect(donutCard().textContent).not.toContain('could not be loaded');
    }));
  });

  it('explains a missing comparison instead of showing a bare dash (QA DASH-012)', fakeAsync(() => {
    render({
      revenueValues: [0, 1, 0, 2, 0, 0, 0],
      revenueTotal: 3,
      revenueTrend: '',
      revenueTrendDetail: 'No booking revenue in the prior week to compare'
    });

    const trend = revenueCard().querySelector('.meta-trend') as HTMLElement;
    expect(trend.textContent).toContain('No booking revenue in the prior week to compare');
    expect(trend.textContent).not.toContain('—');
    expect(trend.classList.contains('is-up')).toBeFalse();
    expect(trend.classList.contains('is-down')).toBeFalse();
  }));
});
