import { ComponentFixture, DeferBlockBehavior, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { NEVER, Observable, Subject, of, throwError } from 'rxjs';
import { DefaultDashboardComponent, KpiTile } from './default-dashboard.component';
import { DashboardService } from '../../../../core/services/dashboard.service';
import { BookingService } from '../../../../core/services/booking.service';
import { InvoiceService } from '../../../../core/services/invoice.service';
import { AuthService } from '../../../../core/services/auth.service';
import { NotificationService } from '../../../../core/services/notification.service';
import { SmartAlertService } from '../../../../core/services/smart-alert.service';
import { GpsTrackingService } from '../../../../core/services/gps-tracking.service';
import { DashboardSummary } from '../../../../core/models/common.model';
import { Booking } from '../../../../core/models/booking.model';
import { InvoiceBillingSummary } from '../../../../core/models/invoice.model';
import { GpsFleetStatusLocal } from '../../../../core/models/gps-tracking.model';

const ALL_PERMISSIONS = [
  'Invoice.View', 'Payment.View', 'Trip.View', 'Booking.View', 'Vehicle.View', 'Report.View', 'Fuel.View', 'GPS.View'
];

const ZERO_SUMMARY: DashboardSummary = {
  totalVehicles: 0, activeTrips: 0, totalRevenue: 0, pendingBookings: 0, fuelExpense: 0, netProfit: 0
};

const ZERO_BILLING: InvoiceBillingSummary = {
  totalBilled: 0, totalCollected: 0, outstanding: 0, pendingCount: 0, overdueCount: 0, paidCount: 0
};

const FLEET_STATUS = {
  online: 4, offline: 1, moving: 2, idle: 1, parked: 1, alertsToday: 0, sos: 0
} as unknown as GpsFleetStatusLocal;

/** A booking picked up `daysAgo` days before today, worth `totalAmount`. */
function booking(id: number, daysAgo: number, totalAmount: number): Booking {
  const d = new Date();
  d.setHours(12, 0, 0, 0);
  d.setDate(d.getDate() - daysAgo);
  const pad = (n: number) => String(n).padStart(2, '0');
  const pickupTime = `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T12:00:00`;
  return { id, bookingNumber: `B-${id}`, status: 'Completed', pickupTime, totalAmount } as unknown as Booking;
}

describe('DefaultDashboardComponent', () => {
  let fixture: ComponentFixture<DefaultDashboardComponent>;
  let component: DefaultDashboardComponent;
  let el: HTMLElement;

  let permissions: string[];
  let summary$: Observable<DashboardSummary>;
  let bookings$: Observable<{ items: Booking[] }>;
  let billing$: Observable<InvoiceBillingSummary>;
  let fleetStatus$: Observable<GpsFleetStatusLocal>;
  let summaryCalls: number;
  let fleetStatusCalls: number;
  let smartAlertRefreshes: number;

  beforeEach(() => {
    permissions = [...ALL_PERMISSIONS];
    summary$ = of(ZERO_SUMMARY);
    bookings$ = of({ items: [] });
    billing$ = of(ZERO_BILLING);
    fleetStatus$ = of(FLEET_STATUS);
    summaryCalls = 0;
    fleetStatusCalls = 0;
    smartAlertRefreshes = 0;

    TestBed.configureTestingModule({
      imports: [DefaultDashboardComponent],
      // The charts are a deferred block with their own spec; keep them at the placeholder here.
      deferBlockBehavior: DeferBlockBehavior.Manual,
      providers: [
        provideRouter([]),
        provideNoopAnimations(),
        {
          provide: DashboardService,
          useValue: {
            getSummary: () => {
              summaryCalls++;
              return summary$;
            },
            getBookingStatusReport: () => of([])
          }
        },
        { provide: BookingService, useValue: { getAll: () => bookings$ } },
        { provide: InvoiceService, useValue: { getBillingSummary: () => billing$ } },
        {
          provide: AuthService,
          useValue: {
            getCurrentUser: () => ({ fullName: 'Test Operator' }),
            hasPermission: (p: string) => permissions.includes(p),
            hasAnyPermission: (ps: string[]) => ps.some(p => permissions.includes(p))
          }
        },
        { provide: NotificationService, useValue: { unreadCount: of(0), getStats: () => of(null) } },
        { provide: SmartAlertService, useValue: { summary: NEVER, refresh: () => smartAlertRefreshes++ } },
        {
          provide: GpsTrackingService,
          useValue: {
            getFleetStatusLocal: () => {
              fleetStatusCalls++;
              return fleetStatus$;
            }
          }
        }
      ]
    });
  });

  afterEach(() => fixture?.destroy());

  function create(): void {
    fixture = TestBed.createComponent(DefaultDashboardComponent);
    component = fixture.componentInstance;
    el = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  }

  function tile(key: string): KpiTile {
    const found = component.stats.find(s => s.key === key);
    if (!found) throw new Error(`KPI "${key}" not built`);
    return found;
  }

  /** The rendered card whose label is `label`. */
  function card(label: string): HTMLElement {
    const found = Array.from(el.querySelectorAll<HTMLElement>('.stats-block .kpi-card'))
      .find(c => c.querySelector('.st-label')?.textContent?.trim() === label);
    if (!found) throw new Error(`KPI card "${label}" not rendered`);
    return found;
  }

  function kpiText(): string {
    return (el.querySelector('.stats-block') as HTMLElement).textContent ?? '';
  }

  // ---- D3 (QA DASH-013): zero is neutral --------------------------------------------------------

  describe('trend direction at zero', () => {
    it('shows Net Profit of exactly zero as neutral: no arrow, no green, neutral wording', () => {
      create();

      const netProfit = tile('netProfit');
      expect(netProfit.trend).toBe('No profit or loss');
      expect(netProfit.trendUp).toBeUndefined();
      expect(netProfit.variant).toBe('default');
      expect(netProfit.icon).toBe('trending_flat');

      const trend = card('Net Profit').querySelector('.st-trend') as HTMLElement;
      expect(trend.classList.contains('is-up')).toBeFalse();
      expect(trend.classList.contains('is-down')).toBeFalse();
      expect(trend.querySelector('mat-icon')?.textContent?.trim()).toBe('remove');
      expect(card('Net Profit').querySelector('.stb-stat')?.classList.contains('is-success')).toBeFalse();
    });

    it('reads a negative Net Profit as a loss and a positive one as a profit', () => {
      summary$ = of({ ...ZERO_SUMMARY, netProfit: -500 });
      create();
      expect(tile('netProfit').trend).toBe('Loss');
      expect(tile('netProfit').trendUp).toBeFalse();
      expect(tile('netProfit').variant).toBe('danger');
      expect(String(tile('netProfit').value)).toContain('−');
      fixture.destroy();

      summary$ = of({ ...ZERO_SUMMARY, netProfit: 500 });
      create();
      expect(tile('netProfit').trend).toBe('Profit');
      expect(tile('netProfit').trendUp).toBeTrue();
      expect(tile('netProfit').variant).toBe('success');
    });

    it('gives no card an up or down arrow when its figure is zero', () => {
      create();

      for (const t of component.stats) {
        expect(t.trendUp).withContext(`${t.key} at zero`).toBeUndefined();
      }
      expect(el.querySelectorAll('.stats-block .st-trend.is-up, .stats-block .st-trend.is-down').length).toBe(0);
    });
  });

  // ---- D4 (QA DASH-012): week-on-week comparison ------------------------------------------------

  describe('Total Revenue comparison', () => {
    it('explains that there is nothing to compare instead of "— vs prior week"', () => {
      create();

      const revenue = tile('totalRevenue');
      expect(revenue.trend).toBeUndefined();
      expect(revenue.trendDetail).toBe('No booking revenue in the last 14 days to compare');
      expect(card('Total Revenue').textContent).not.toContain('—');
      expect(card('Total Revenue').querySelector('.st-trend')).toBeNull();
    });

    it('does not divide by zero when the prior week is empty and this week is not', () => {
      bookings$ = of({ items: [booking(1, 1, 4000)] });
      create();

      const revenue = tile('totalRevenue');
      expect(revenue.trend).toBe('New');
      expect(revenue.trend).not.toContain('Infinity');
      expect(revenue.trend).not.toContain('NaN');
      expect(revenue.trendUp).toBeTrue();
      expect(revenue.trendDetail).toBe('no booking revenue in the prior week');
    });

    it('shows a real percentage when both weeks have revenue', () => {
      bookings$ = of({ items: [booking(1, 1, 1500), booking(2, 9, 1000)] });
      create();
      expect(tile('totalRevenue').trend).toBe('+50%');
      expect(tile('totalRevenue').trendUp).toBeTrue();
      expect(tile('totalRevenue').trendDetail).toBe('booking revenue vs prior week');
      fixture.destroy();

      bookings$ = of({ items: [booking(1, 1, 750), booking(2, 9, 1000)] });
      create();
      expect(tile('totalRevenue').trend).toBe('-25%');
      expect(tile('totalRevenue').trendUp).toBeFalse();
      fixture.destroy();

      bookings$ = of({ items: [booking(1, 1, 1000), booking(2, 9, 1000)] });
      create();
      expect(tile('totalRevenue').trend).toBe('0%');
      expect(tile('totalRevenue').trendUp).toBeUndefined();
    });

    it('says the comparison is unavailable when the bookings request failed', () => {
      bookings$ = throwError(() => new Error('boom'));
      create();

      expect(tile('totalRevenue').trend).toBeUndefined();
      expect(tile('totalRevenue').trendDetail).toBe('Weekly comparison unavailable');
      expect(component.bookingsFailed).toBeTrue();
    });
  });

  // ---- D6 (QA DASH-014): loading, loaded and failed must look different ---------------------------

  describe('KPI card states', () => {
    it('shows skeleton cards with no figures while the first load is in flight', () => {
      summary$ = new Subject<DashboardSummary>();
      create();

      const block = el.querySelector('.stats-block') as HTMLElement;
      expect(block.getAttribute('aria-busy')).toBe('true');
      expect(block.querySelectorAll('.st-skeleton-value').length).toBe(9);
      expect(block.querySelectorAll('.st-label').length).toBe(9);
      for (const value of Array.from(block.querySelectorAll('.st-value'))) {
        expect(value.textContent?.trim()).withContext('a loading card must not show a figure').toBe('');
      }
      expect(block.querySelector('a.kpi-card--link')).toBeNull();
    });

    it('drops aria-busy and shows the real zeros once a load succeeds', () => {
      create();

      const block = el.querySelector('.stats-block') as HTMLElement;
      expect(block.getAttribute('aria-busy')).toBeNull();
      expect(block.querySelector('.st-skeleton-value')).toBeNull();
      expect(card('Active Trips').querySelector('.st-value')?.textContent?.trim()).toBe('0');
      expect(block.querySelector('.kpi-error')).toBeNull();
    });

    it('never presents a failed summary as zeros: an error panel with Retry replaces the cards', () => {
      summary$ = throwError(() => new Error('boom'));
      create();

      expect(component.summaryFailed).toBeTrue();
      expect(component.stats.map(s => s.key)).toEqual(['invoiceBilled', 'invoiceCollected', 'invoiceOutstanding']);
      for (const label of ['Active Trips', 'Pending Bookings', 'Fleet Vehicles', 'Total Revenue', 'Fuel Spend', 'Net Profit']) {
        expect(kpiText()).withContext(label).not.toContain(label);
      }
      const panel = el.querySelector('.stats-block .kpi-error') as HTMLElement;
      expect(panel.textContent).toContain('Key metrics could not be loaded');
      expect(el.querySelector('.dash-error[role="alert"]')?.textContent).toContain('they are not zero');

      summary$ = of({ ...ZERO_SUMMARY, activeTrips: 3 });
      (panel.querySelector('button') as HTMLButtonElement).click();
      fixture.detectChanges();

      expect(summaryCalls).toBe(2);
      expect(el.querySelector('.stats-block .kpi-error')).toBeNull();
      expect(el.querySelector('.dash-error')).toBeNull();
      expect(card('Active Trips').querySelector('.st-value')?.textContent?.trim()).toBe('3');
    });

    it('says so when only the invoice totals failed, and keeps the summary cards', () => {
      billing$ = throwError(() => new Error('boom'));
      create();

      expect(component.billingFailed).toBeTrue();
      expect(kpiText()).toContain('Invoice totals could not be loaded');
      expect(kpiText()).not.toContain('Client billed');
      expect(card('Active Trips')).toBeTruthy();
    });

    it('does not ask for invoice totals, or report them as failed, without Invoice.View', () => {
      permissions = permissions.filter(p => p !== 'Invoice.View');
      billing$ = throwError(() => new Error('must not be called'));
      create();

      expect(component.billingFailed).toBeFalse();
      expect(kpiText()).not.toContain('Invoice totals could not be loaded');
      expect(component.stats.some(s => s.key.startsWith('invoice'))).toBeFalse();
    });
  });

  // ---- D7 (QA DASH-007 / DASH-018): Refresh --------------------------------------------------------

  describe('Refresh', () => {
    function refreshButton(): HTMLButtonElement {
      return el.querySelector('.dash-refresh-btn') as HTMLButtonElement;
    }

    it('re-runs the dashboard loads in place and shows when the figures were last updated', () => {
      create();
      expect(summaryCalls).toBe(1);
      expect(component.lastUpdated).toEqual(jasmine.any(Date));
      expect(el.querySelector('.dash-updated')?.textContent).toContain('Last updated');

      summary$ = of({ ...ZERO_SUMMARY, activeTrips: 5 });
      refreshButton().click();
      fixture.detectChanges();

      expect(summaryCalls).toBe(2);
      expect(smartAlertRefreshes).toBe(2); // once on init, once on Refresh
      expect(card('Active Trips').querySelector('.st-value')?.textContent?.trim()).toBe('5');
      expect(component.refreshAnnouncement).toBe('Dashboard updated.');
    });

    it('ignores clicks while a load is already in flight, and keeps the figures on screen meanwhile', () => {
      create();
      const pending = new Subject<DashboardSummary>();
      summary$ = pending;

      refreshButton().click();
      fixture.detectChanges();
      expect(component.refreshing).toBeTrue();
      expect(refreshButton().getAttribute('aria-disabled')).toBe('true');
      expect(refreshButton().textContent).toContain('Refreshing');
      // No skeletons on a refresh: the last figures stay readable.
      expect(el.querySelector('.stats-block .st-skeleton-value')).toBeNull();

      refreshButton().click();
      refreshButton().click();
      expect(summaryCalls).toBe(2);

      pending.next({ ...ZERO_SUMMARY, activeTrips: 2 });
      pending.complete();
      fixture.detectChanges();

      expect(component.refreshing).toBeFalse();
      expect(refreshButton().getAttribute('aria-disabled')).toBeNull();
      expect(card('Active Trips').querySelector('.st-value')?.textContent?.trim()).toBe('2');
    });

    it('does not move "last updated" forward when the refresh fails', () => {
      create();
      const before = component.lastUpdated;
      summary$ = throwError(() => new Error('boom'));

      refreshButton().click();
      fixture.detectChanges();

      expect(component.lastUpdated).toBe(before);
      expect(component.refreshAnnouncement).toContain('Refresh failed');
      expect(el.querySelector('.stats-block .kpi-error')).not.toBeNull();
    });

    it('keeps the existing 60-second poll (no new polling was added)', fakeAsync(() => {
      create();
      expect(summaryCalls).toBe(1);

      tick(60_000);
      expect(summaryCalls).toBe(2);

      fixture.destroy();
      tick(60_000);
      expect(summaryCalls).toBe(2);
    }));
  });

  // ---- Fleet status strip → live map ---------------------------------------------------------------

  describe('fleet status strip', () => {
    it('shows live fleet numbers with a real link to the live map', () => {
      create();

      const strip = el.querySelector('.gps-strip[role="button"]') as HTMLElement;
      expect(strip.textContent).toContain('Online');
      expect(strip.querySelector('a.gps-link-btn')?.getAttribute('href')).toBe('/gps-tracking/live');
    });

    it('reports a failed fleet-status load with Retry', () => {
      fleetStatus$ = throwError(() => new Error('boom'));
      create();

      expect(el.querySelector('.gps-strip--empty')?.textContent).toContain('Vehicle tracking unavailable');
    });

    it('is neither requested nor shown as "unavailable" without GPS.View', () => {
      permissions = permissions.filter(p => p !== 'GPS.View');
      create();

      expect(fleetStatusCalls).toBe(0);
      expect(el.querySelector('.gps-strip')).toBeNull();
      expect(el.textContent).not.toContain('Vehicle tracking unavailable');
    });
  });

  // ---- D8 (QA DASH-004): cards are real links, by permission -----------------------------------------

  describe('KPI card links', () => {
    it('links every card with a destination when the user may open it', () => {
      create();

      const expected: Record<string, string> = {
        'Client billed': '/invoices',
        'Collected': '/payments',
        'Outstanding AR': '/invoices',
        'Active Trips': '/trips',
        'Pending Bookings': '/bookings',
        'Fleet Vehicles': '/vehicles',
        'Total Revenue': '/reports',
        'Fuel Spend': '/fuel-logs',
        'Net Profit': '/reports'
      };
      for (const [label, href] of Object.entries(expected)) {
        const link = card(label);
        expect(link.tagName).withContext(label).toBe('A');
        expect(link.getAttribute('href')).withContext(label).toBe(href);
        // An anchor with href is in the tab order without any tabindex or key handler.
        expect((link as HTMLAnchorElement).tabIndex).withContext(label).toBe(0);
      }
    });

    it('leaves a card as plain content when the user lacks the destination permission', () => {
      permissions = ['Trip.View'];
      create();

      expect(card('Active Trips').tagName).toBe('A');
      for (const label of ['Pending Bookings', 'Fleet Vehicles', 'Total Revenue', 'Fuel Spend', 'Net Profit']) {
        const plain = card(label);
        expect(plain.tagName).withContext(label).toBe('DIV');
        expect(plain.hasAttribute('href')).withContext(label).toBeFalse();
        expect(tile(Object.keys(LABEL_KEYS).find(k => LABEL_KEYS[k] === label)!).link).withContext(label).toBeUndefined();
      }
    });
  });
});

const LABEL_KEYS: Record<string, string> = {
  pendingBookings: 'Pending Bookings',
  totalVehicles: 'Fleet Vehicles',
  totalRevenue: 'Total Revenue',
  fuelExpense: 'Fuel Spend',
  netProfit: 'Net Profit'
};
