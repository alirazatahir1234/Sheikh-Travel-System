import {
  AfterViewInit,
  Component,
  ElementRef,
  Input,
  OnChanges,
  OnDestroy,
  SimpleChanges,
  ViewChild
} from '@angular/core';
import { Chart, registerables } from 'chart.js';
import { AppChartInstance, WHOLE_NUMBER_TICKS, createAppChart, hasChartData } from '../../../core/utils/chart.util';
import { currencyLabel } from '../../../core/utils/currency-label';
import { DEFAULT_CURRENCY } from '../../../core/models/platform.model';
import { formatMoney } from '../../../core/subscription/subscription.util';
import { SharedModule } from '../../../shared/shared.module';

Chart.register(...registerables);

@Component({
  selector: 'app-dashboard-analytics',
  standalone: true,
  imports: [SharedModule],
  templateUrl: './dashboard-analytics.component.html',
  styleUrls: ['./dashboard-analytics.component.scss']
})
export class DashboardAnalyticsComponent implements AfterViewInit, OnChanges, OnDestroy {
  @ViewChild('revenueCanvas') revenueCanvasRef!: ElementRef<HTMLCanvasElement>;
  @ViewChild('bookingsCanvas') bookingsCanvasRef!: ElementRef<HTMLCanvasElement>;
  @ViewChild('fleetCanvas') fleetCanvasRef!: ElementRef<HTMLCanvasElement>;

  @Input() revenueLabels: string[] = [];
  @Input() revenueValues: number[] = [];
  @Input() bookingLabels: string[] = [];
  @Input() bookingValues: number[] = [];
  @Input() fleetLabels: string[] = ['In use', 'Available', 'Pending trips'];
  @Input() fleetValues: number[] = [0, 0, 0];
  @Input() revenueTotal = 0;
  /** Percentage change ("+12.5%") or a short word ("New"); empty when there is nothing to compare. */
  @Input() revenueTrend = '';
  @Input() revenueTrendUp?: boolean;
  /** What the trend is measured against, or why there is no comparison. */
  @Input() revenueTrendDetail = 'vs prior week';
  @Input() bookingTotal = 0;
  @Input() loading = false;
  /** The source request failed: say so instead of "no data yet" — a failed load is not an empty one. */
  @Input() revenueFailed = false;
  @Input() bookingFailed = false;
  @Input() fleetFailed = false;
  /**
   * Why there is no weekly figure although nothing failed (too many bookings to total, or the role
   * cannot view bookings). Shown instead of the chart, the total and the comparison; '' otherwise.
   */
  @Input() revenueUnavailable = '';
  /** The status card's own request is still on its way after the rest of the dashboard loaded. */
  @Input() bookingLoading = false;
  /** Why the status card has no data although nothing failed (not permitted); '' otherwise. */
  @Input() bookingUnavailable = '';

  /** A chart is drawn only with real, non-zero data (see hasChartData); otherwise the empty state shows. */
  get revenueHasData(): boolean {
    return !this.revenueFailed && !this.revenueUnavailable && hasChartData(this.revenueValues);
  }

  get bookingHasData(): boolean {
    return !this.bookingLoading && !this.bookingFailed && !this.bookingUnavailable && hasChartData(this.bookingValues);
  }

  get fleetHasData(): boolean {
    return !this.fleetFailed && hasChartData(this.fleetValues);
  }

  readonly skeletonBars = [0, 1, 2, 3, 4, 5, 6];
  readonly skeletonLegend = [0, 1, 2, 3];

  private revenueChart?: AppChartInstance;
  private bookingsChart?: AppChartInstance;
  private fleetChart?: AppChartInstance;
  private viewReady = false;
  private resizeObserver?: ResizeObserver;

  constructor(private host: ElementRef<HTMLElement>) {}

  ngAfterViewInit(): void {
    this.viewReady = true;
    this.renderCharts();
    this.resizeObserver = new ResizeObserver(() => this.resizeCharts());
    this.resizeObserver.observe(this.host.nativeElement);
  }

  ngOnChanges(changes: SimpleChanges): void {
    if (
      this.viewReady &&
      (changes['revenueLabels'] ||
        changes['revenueValues'] ||
        changes['revenueTotal'] ||
        changes['bookingLabels'] ||
        changes['bookingValues'] ||
        changes['fleetLabels'] ||
        changes['fleetValues'] ||
        changes['revenueFailed'] ||
        changes['bookingFailed'] ||
        changes['fleetFailed'] ||
        changes['revenueUnavailable'] ||
        changes['bookingLoading'] ||
        changes['bookingUnavailable'] ||
        changes['loading'])
    ) {
      this.renderCharts();
    }
  }

  ngOnDestroy(): void {
    this.resizeObserver?.disconnect();
    this.revenueChart?.destroy();
    this.bookingsChart?.destroy();
    this.fleetChart?.destroy();
  }

  private resizeCharts(): void {
    if (this.loading) return;
    this.revenueChart?.resize();
    this.bookingsChart?.resize();
    this.fleetChart?.resize();
  }

  private renderCharts(): void {
    if (this.loading) return;
    requestAnimationFrame(() => {
      // No data (or a failed load) means no chart: the template shows the empty / error text instead.
      if (this.revenueHasData) this.renderRevenue();
      else this.revenueChart = this.discard(this.revenueChart);
      if (this.bookingHasData) this.renderBookings();
      else this.bookingsChart = this.discard(this.bookingsChart);
      if (this.fleetHasData) this.renderFleet();
      else this.fleetChart = this.discard(this.fleetChart);
      this.resizeCharts();
    });
  }

  /** Destroys a chart and drops the reference, so a later resize never touches a destroyed instance. */
  private discard(chart?: AppChartInstance): undefined {
    chart?.destroy();
    return undefined;
  }

  private primaryColor(): string {
    return getComputedStyle(document.documentElement).getPropertyValue('--stb-primary').trim() || '#0F766E';
  }

  private gradientFill(ctx: CanvasRenderingContext2D, height: number): CanvasGradient {
    const primary = this.primaryColor();
    const g = ctx.createLinearGradient(0, 0, 0, height);
    g.addColorStop(0, `${primary}55`);
    g.addColorStop(1, `${primary}08`);
    return g;
  }

  private renderRevenue(): void {
    const el = this.revenueCanvasRef?.nativeElement;
    this.revenueChart?.destroy();
    if (!el) return;
    const primary = this.primaryColor();
    const labels = this.revenueLabels.length ? this.revenueLabels : ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];
    // Never invent day-level revenue — zeros are a valid empty week.
    const values = this.revenueValues.length ? [...this.revenueValues] : labels.map(() => 0);

    this.revenueChart = createAppChart(el, {
      type: 'line',
      data: {
        labels,
        datasets: [{
          label: `Revenue (${currencyLabel(DEFAULT_CURRENCY)})`,
          data: values,
          borderColor: primary,
          backgroundColor: (context: any) => {
            const chart = context.chart;
            const { ctx, chartArea } = chart;
            if (!chartArea) return `${primary}22`;
            return this.gradientFill(ctx, chartArea.bottom);
          },
          fill: true,
          tension: 0.4,
          pointRadius: 4,
          pointHoverRadius: 6,
          pointBackgroundColor: '#fff',
          pointBorderColor: primary,
          pointBorderWidth: 2,
          borderWidth: 2.5
        }]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        animation: { duration: 800, easing: 'easeOutQuad' },
        interaction: { intersect: false, mode: 'index' },
        plugins: {
          legend: { display: false },
          tooltip: {
            backgroundColor: '#0F172A',
            titleFont: { size: 12, weight: 'bold' },
            bodyFont: { size: 12 },
            padding: 12,
            callbacks: {
              label: (ctx: any) => ` ${formatMoney(Number(ctx.parsed.y), DEFAULT_CURRENCY)}`
            }
          }
        },
        scales: {
          x: { grid: { display: false }, ticks: { font: { size: 11 }, color: '#64748B' } },
          y: {
            beginAtZero: true,
            // Money axis: whole numbers only, and a floor so a small week doesn't render 0–1 decimals.
            suggestedMax: Math.max(1000, Math.ceil(Math.max(...values) * 1.2)),
            grid: { color: 'rgba(148, 163, 184, 0.25)' },
            ticks: {
              ...WHOLE_NUMBER_TICKS,
              font: { size: 11 },
              color: '#64748B',
              callback: (v: string | number) => (Number(v) >= 1000 ? `${Number(v) / 1000}k` : String(v))
            }
          }
        }
      }
    });
  }

  private renderBookings(): void {
    const el = this.bookingsCanvasRef?.nativeElement;
    if (!el) return;
    this.bookingsChart?.destroy();
    const labels = this.bookingLabels.length ? this.bookingLabels : ['Pending', 'Active', 'Completed', 'Cancelled'];
    const values = this.bookingValues.length ? this.bookingValues : labels.map(() => 0);
    const statusColors: Record<string, string> = {
      Pending: '#F59E0B',
      Active: '#3B82F6',
      Completed: '#22C55E',
      Cancelled: '#EF4444'
    };
    const colors = labels.map(l => statusColors[l] ?? '#94A3B8');

    this.bookingsChart = createAppChart(el, {
      type: 'doughnut',
      data: {
        labels,
        datasets: [{
          data: values,
          backgroundColor: colors,
          borderWidth: 2,
          borderColor: '#fff',
          hoverOffset: 6
        }]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        cutout: '62%',
        animation: { animateRotate: true, animateScale: true, duration: 700 },
        plugins: {
          legend: { position: 'bottom', labels: { boxWidth: 12, padding: 14, font: { size: 11, weight: 600 } } },
          tooltip: {
            backgroundColor: '#0F172A',
            padding: 10
          }
        }
      }
    });
  }

  private renderFleet(): void {
    const el = this.fleetCanvasRef?.nativeElement;
    if (!el) return;
    this.fleetChart?.destroy();
    const primary = this.primaryColor();
    const info = getComputedStyle(document.documentElement).getPropertyValue('--stb-info').trim() || '#3B82F6';
    const warn = getComputedStyle(document.documentElement).getPropertyValue('--stb-warning').trim() || '#F59E0B';

    this.fleetChart = createAppChart(el, {
      type: 'bar',
      data: {
        labels: this.fleetLabels,
        datasets: [{
          label: 'Count',
          data: this.fleetValues,
          backgroundColor: [primary, `${info}CC`, `${warn}CC`],
          borderRadius: 8,
          borderSkipped: false
        }]
      },
      options: {
        indexAxis: 'y',
        responsive: true,
        maintainAspectRatio: false,
        plugins: { legend: { display: false } },
        scales: {
          x: { beginAtZero: true, grid: { color: 'rgba(148,163,184,0.15)' }, ticks: { ...WHOLE_NUMBER_TICKS } },
          y: { grid: { display: false } }
        }
      }
    });
  }
}
