import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { SubscriptionsPage } from '../../../core/subscription/subscription.models';
import { SubscriptionRevenuePage } from './revenue.page';

/** Ten companies at Rs. 17,000 a year, one of them owing its renewal, two expired. */
const PAGE = {
  kpis: {
    total: 12, pending: 0, trial: 0, active: 10, pastDue: 0, restricted: 0, suspended: 0, cancelled: 0, expired: 2,
    terminated: 0, trialsEndingWithin7Days: 0, manualHolds: 0, expiredRetentionDaysLeft: null,
    pastDueOutstanding: [], restrictedOutstanding: [],
    mrr: [{ currencyCode: 'PKR', amount: 14_166.67 }],
    arr: [{ currencyCode: 'PKR', amount: 170_000 }],
    outstanding: [{ currencyCode: 'PKR', amount: 17_000 }],
    collectedThisMonth: [{ currencyCode: 'PKR', amount: 34_000 }],
    collectedAllTime: [{ currencyCode: 'PKR', amount: 153_000 }],
    tenantsWithOutstanding: 1, suspendingWithin7Days: 0, overLimit: 0, lastLifecycleRunUtc: null, lifecycleRunOverdue: false
  },
  needsAction: [],
  rows: []
} as unknown as SubscriptionsPage;

describe('SubscriptionRevenuePage (SG-47 cards)', () => {
  let fixture: ComponentFixture<SubscriptionRevenuePage>;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [SubscriptionRevenuePage],
      providers: [provideRouter([]), { provide: SubscriptionApiService, useValue: { getPage: () => of(PAGE) } }]
    });
    fixture = TestBed.createComponent(SubscriptionRevenuePage);
    fixture.detectChanges();
  });

  function card(label: string): string {
    const kpis = Array.from(fixture.nativeElement.querySelectorAll('.sgs-kpi')) as HTMLElement[];
    const found = kpis.find(k => k.querySelector('.label')?.textContent?.trim().startsWith(label));
    if (!found) throw new Error(`no card ${label}`);
    return (found.textContent ?? '').replace(/\s+/g, ' ').trim();
  }

  it('shows MRR with paise and ARR from the API, not MRR × 12 in the browser', () => {
    expect(card('MRR')).toContain('Rs. 14,166.67');
    expect(card('ARR')).toContain('Rs. 170,000');
  });

  it('shows money collected this month and all time, separately from MRR', () => {
    expect(card('Collected')).toContain('Rs. 34,000');
    expect(card('Collected')).toContain('all time Rs. 153,000');
  });

  it('shows pending payments and expired subscriptions', () => {
    expect(card('Pending payments')).toContain('Rs. 17,000');
    expect(card('Expired subscriptions')).toContain('2');
  });

  it('says the window of every card', () => {
    expect(card('MRR')).toContain('now');
    expect(card('Collected')).toContain('this month');
  });
});
