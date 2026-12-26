import { CUSTOM_ELEMENTS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { Chart } from 'chart.js';
import { Observable, throwError, timer } from 'rxjs';
import { map, switchMap } from 'rxjs/operators';
import { ReportsComponent } from './reports.component';
import { SharedModule } from '../../shared/shared.module';
import { DashboardService } from '../../core/services/dashboard.service';
import { ReportService } from '../../core/services/report.service';
import { ExportService } from '../../core/services/export.service';
import { UiToastService } from '../../shared/components/ui/toast/ui-toast.service';
import { BookingReport, RevenueReportDto } from '../../core/models/common.model';

/**
 * QA ANA-001 / R4-TC-31: for a period with no activity, Revenue Breakdown drew an empty 0–1 axis and
 * Bookings by Status a grey placeholder ring. Both now show the card's empty state instead.
 */
describe('ReportsComponent charts', () => {
  let fixture: ComponentFixture<ReportsComponent>;
  let el: HTMLElement;
  let revenue$: Observable<RevenueReportDto>;
  let status$: Observable<BookingReport[]>;
  let statusCalls: number;

  // Answer on a later turn, as HTTP does: the screen starts loading from ngAfterViewInit.
  const later = <T>(value: T): Observable<T> => timer(0).pipe(map(() => value));
  const laterError = <T>(): Observable<T> => timer(0).pipe(switchMap(() => throwError(() => new Error('boom'))));

  const zeroRevenue: RevenueReportDto = { totalRevenue: 0, fuelExpense: 0, maintenanceCost: 0, netProfit: 0 };
  const status = (completed: number, pending: number, active: number, cancelled: number): BookingReport[] => [
    { status: 'Completed', count: completed, percentage: 0 },
    { status: 'Pending', count: pending, percentage: 0 },
    { status: 'Active', count: active, percentage: 0 },
    { status: 'Cancelled', count: cancelled, percentage: 0 }
  ];

  beforeEach(() => {
    revenue$ = later(zeroRevenue);
    status$ = later(status(0, 0, 0, 0));
    statusCalls = 0;

    TestBed.configureTestingModule({
      declarations: [ReportsComponent],
      imports: [SharedModule],
      // <app-fleet-reports-page> (the Fleet tab) is a separate screen with its own data; not under test.
      schemas: [CUSTOM_ELEMENTS_SCHEMA],
      providers: [
        provideNoopAnimations(),
        {
          provide: DashboardService,
          useValue: {
            getRevenueReport: () => revenue$,
            getBookingStatusReport: () => {
              statusCalls++;
              return status$;
            }
          }
        },
        { provide: ReportService, useValue: {} },
        { provide: ExportService, useValue: {} },
        { provide: UiToastService, useValue: { error: () => undefined, warning: () => undefined } }
      ]
    });
    fixture = TestBed.createComponent(ReportsComponent);
    el = fixture.nativeElement as HTMLElement;
  });

  afterEach(() => fixture?.destroy());

  function load(): void {
    // ngOnInit + ngAfterViewInit → loadRevenue(). The screen flips `loadingRevenue` from
    // ngAfterViewInit (as it always has), so the dev-mode second check is skipped for this first pass.
    fixture.detectChanges(false);
    settle();
  }

  function settle(): void {
    tick(0);                 // the requests answer
    fixture.detectChanges(); // render the loaded state
    tick(20);                // requestAnimationFrame → chart render
    fixture.detectChanges();
  }

  function card(title: string): HTMLElement {
    const found = Array.from(el.querySelectorAll('mat-card.chart-card'))
      .find(c => c.querySelector('mat-card-title')?.textContent?.trim() === title);
    if (!found) throw new Error(`Chart card "${title}" not rendered`);
    return found as HTMLElement;
  }

  function chartIn(cardEl: HTMLElement): Chart | undefined {
    const canvas = cardEl.querySelector('canvas');
    return canvas ? Chart.getChart(canvas) : undefined;
  }

  it('shows empty states, not empty axes, when the period has no revenue and no bookings', fakeAsync(() => {
    load();

    const revenueCard = card('Revenue Breakdown');
    expect(revenueCard.querySelector('canvas')).toBeNull();
    expect(revenueCard.textContent).toContain('No revenue or costs recorded for');

    const statusCard = card('Bookings by Status');
    expect(statusCard.querySelector('canvas')).toBeNull();
    expect(statusCard.textContent).toContain('No bookings for');
  }));

  it('draws both charts when there is data, with whole-number ticks on the money axis', fakeAsync(() => {
    revenue$ = later({ totalRevenue: 2, fuelExpense: 1, maintenanceCost: 0, netProfit: 1 });
    status$ = later(status(3, 1, 0, 0));

    load();

    const revenueChart = chartIn(card('Revenue Breakdown'));
    expect(revenueChart).toBeDefined();
    expect(card('Revenue Breakdown').textContent).not.toContain('No revenue or costs recorded');
    const ticks = revenueChart!.scales['y'].ticks.map(t => t.value);
    expect(ticks.every(v => Number.isInteger(v))).withContext(ticks.join(', ')).toBeTrue();

    const statusChart = chartIn(card('Bookings by Status'));
    expect(statusChart).toBeDefined();
    expect(statusChart!.data.datasets[0].data).toEqual([3, 1, 0, 0]);
    expect(statusChart!.options.plugins?.tooltip?.enabled).not.toBeFalse();
  }));

  it('still draws the revenue chart when the only non-zero figure is a loss', fakeAsync(() => {
    revenue$ = later({ totalRevenue: 0, fuelExpense: 500, maintenanceCost: 0, netProfit: -500 });

    load();

    expect(chartIn(card('Revenue Breakdown'))).toBeDefined();
  }));

  it('reports a failed booking-status load as an error with Retry, never as "No bookings"', fakeAsync(() => {
    revenue$ = later({ totalRevenue: 2, fuelExpense: 0, maintenanceCost: 0, netProfit: 2 });
    status$ = laterError();

    load();

    const statusCard = card('Bookings by Status');
    expect(statusCard.querySelector('canvas')).toBeNull();
    const error = statusCard.querySelector('.empty-state--error[role="alert"]') as HTMLElement;
    expect(error).not.toBeNull();
    expect(error.textContent).toContain('boom');
    expect(statusCard.textContent).not.toContain('No bookings for');

    status$ = later(status(2, 0, 0, 0));
    (statusCard.querySelector('button') as HTMLButtonElement).click();
    fixture.detectChanges();
    settle();

    expect(statusCalls).toBe(2);
    expect(chartIn(card('Bookings by Status'))).toBeDefined();
  }));

  it('keeps Net Profit neutral at exactly zero (QA DASH-013 rule, Reports card)', fakeAsync(() => {
    load();

    const netProfit = Array.from(el.querySelectorAll('mat-card.kpi-card'))
      .find(c => c.querySelector('.kpi-label')?.textContent?.trim() === 'Net Profit') as HTMLElement;
    expect(netProfit.classList.contains('kpi-success')).toBeFalse();
    expect(netProfit.classList.contains('kpi-danger')).toBeFalse();
    expect(netProfit.querySelector('mat-icon')?.textContent?.trim()).toBe('trending_flat');
  }));
});
