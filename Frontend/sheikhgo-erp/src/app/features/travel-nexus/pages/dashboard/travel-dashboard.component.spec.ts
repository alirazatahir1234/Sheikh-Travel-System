import { HttpErrorResponse } from '@angular/common/http';
import { Component, input } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { AuthService } from '../../../../core/services/auth.service';
import { TenantContextService } from '../../../../core/services/tenant-context.service';
import { SubscriptionApiService } from '../../../../core/subscription/subscription-api.service';
import { UiChartComponent } from '../../../../shared/components/ui';
import { TravelDashboard, TravelUpcoming } from '../../models/travel.models';
import { TravelDashboardService } from '../../services/travel-dashboard.service';
import { TravelDashboardComponent } from './travel-dashboard.component';

/** Stands in for the chart.js canvas: these tests are about the page's states, not its charts. */
@Component({ selector: 'ui-chart', standalone: true, template: '' })
class ChartStubComponent {
  readonly type = input<string>();
  readonly data = input<unknown>();
  readonly height = input<string>();
}

const notInPlan = new HttpErrorResponse({
  status: 402,
  error: {
    code: 'MODULE_NOT_LICENSED',
    title: "TravelNexus isn't included in your Starter plan",
    detail: 'Ask SheikhGo to add TravelNexus to your subscription. Your data is not affected.'
  }
});
const serverError = new HttpErrorResponse({ status: 500, error: { message: 'Database is unavailable.' } });

const pipeline = { counts: {}, total: 0 };
const dashboard: TravelDashboard = {
  asOf: '2027-01-05T09:00:00Z', enquiries: pipeline, visaCases: pipeline, groups: pipeline, bookings: pipeline,
  attention: {
    followUpsDue: 2, missingDocumentCases: 0, ticketingDueNext72Hours: 0, passportsExpiring: 0, passportWarningDays: 180,
    appointmentsNext7Days: 0, departuresNext7Days: 0, overdueInvoices: 0, overdueInvoiceAmounts: [], overdueSupplierBills: 0,
    remindersFailedLast7Days: 0, remindersSkippedNoAgentLast7Days: 0
  },
  receivables: [], payables: [],
  trends: { enquiries: [], invoicing: [], visaDecisions: [], enquiryWeeks: 8, months: 6 }
};

describe('TravelDashboardComponent', () => {
  let api: jasmine.SpyObj<TravelDashboardService>;

  function render(main: Observable<TravelDashboard>, upcoming: Observable<TravelUpcoming> = of({ days: 14, items: [] })): ComponentFixture<TravelDashboardComponent> {
    api = jasmine.createSpyObj<TravelDashboardService>('TravelDashboardService', ['getDashboard', 'getUpcoming', 'getProfit']);
    api.getDashboard.and.returnValue(main);
    api.getUpcoming.and.returnValue(upcoming);
    const subscriptions = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getMyEntitlements']);
    subscriptions.getMyEntitlements.and.returnValue(NEVER);
    TestBed.configureTestingModule({
      imports: [TravelDashboardComponent],
      providers: [
        provideRouter([]),
        { provide: TravelDashboardService, useValue: api },
        { provide: SubscriptionApiService, useValue: subscriptions },
        { provide: AuthService, useValue: { hasAnyPermission: () => false, hasPermission: () => false } },
        { provide: TenantContextService, useValue: { companyChanged$: of<string>() } }
      ]
    }).overrideComponent(TravelDashboardComponent, {
      remove: { imports: [UiChartComponent] },
      add: { imports: [ChartStubComponent] }
    });
    const fixture = TestBed.createComponent(TravelDashboardComponent);
    fixture.detectChanges();
    return fixture;
  }

  const text = (fixture: ComponentFixture<unknown>) => (fixture.nativeElement as HTMLElement).textContent ?? '';
  const skeleton = (fixture: ComponentFixture<unknown>) => (fixture.nativeElement as HTMLElement).querySelector('.animate-pulse');

  it('says "Loading…" only while the dashboard call is running', () => {
    const fixture = render(NEVER);

    expect(text(fixture)).toContain('Loading…');
    expect(skeleton(fixture)).not.toBeNull();
  });

  it('shows the not-in-plan message, and nothing that keeps loading, when the API answers 402', () => {
    const fixture = render(throwError(() => notInPlan), throwError(() => notInPlan));
    const el = fixture.nativeElement as HTMLElement;

    expect(el.querySelector('sgs-module-not-in-plan h1')?.textContent).toContain("TravelNexus isn't included");
    expect(text(fixture)).not.toContain('Loading…');
    expect(skeleton(fixture)).toBeNull();
    expect(el.querySelector('.tn-banner.error')).toBeNull();
    expect(text(fixture)).not.toContain('Refresh');
  });

  it('ends loading on a real failure and offers Retry, which loads the page', () => {
    const fixture = render(throwError(() => serverError));
    const el = fixture.nativeElement as HTMLElement;

    expect(text(fixture)).not.toContain('Loading…');
    expect(skeleton(fixture)).toBeNull();
    expect(el.querySelector('sgs-module-not-in-plan')).toBeNull();
    const banner = el.querySelector('.tn-banner.error') as HTMLElement;
    expect(banner.textContent).toContain('Database is unavailable.');

    api.getDashboard.and.returnValue(of(dashboard));
    (banner.querySelector('button') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(el.querySelector('.tn-banner.error')).toBeNull();
    expect(text(fixture)).toContain('Follow-ups due');
    expect(text(fixture)).toContain('As of');
  });

  it('reports a failed deadlines call instead of "Nothing due"', () => {
    const fixture = render(of(dashboard), throwError(() => serverError));
    const upcoming = (fixture.nativeElement as HTMLElement).querySelector('section[aria-label="Upcoming deadlines"]') as HTMLElement;

    expect(upcoming.textContent).toContain('Database is unavailable.');
    expect(upcoming.textContent).not.toContain('Nothing due');
    expect(upcoming.textContent).not.toContain('Loading…');

    api.getUpcoming.and.returnValue(of({ days: 14, items: [] }));
    (upcoming.querySelector('.tn-banner.error button') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(upcoming.textContent).toContain('Nothing due');
  });
});
