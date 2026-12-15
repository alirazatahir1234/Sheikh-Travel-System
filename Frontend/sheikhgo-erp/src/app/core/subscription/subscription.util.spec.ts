import { HttpErrorResponse } from '@angular/common/http';
import { PlanVersion, SUBSCRIPTION_STATUSES, SubscriptionKpis } from './subscription.models';
import {
  STATUS_TOKENS, addDays, daysBetween, formatAmounts, formatDay, formatMoney, quotePlanVersion,
  readSubscriptionProblem, relativeDays, statusCount, statusCounterSum, subscriptionErrorMessage, usagePercent
} from './subscription.util';

/** The eight companies of the design's overview page (S1). */
const DESIGN_KPIS: SubscriptionKpis = {
  total: 8, pending: 1, trial: 1, active: 1, pastDue: 1, restricted: 1, suspended: 1, cancelled: 1, expired: 1, terminated: 0,
  trialsEndingWithin7Days: 1, manualHolds: 1, expiredRetentionDaysLeft: 76,
  pastDueOutstanding: [{ currencyCode: 'PKR', amount: 50_000 }],
  restrictedOutstanding: [{ currencyCode: 'PKR', amount: 165_000 }],
  mrr: [{ currencyCode: 'PKR', amount: 261_875 }],
  outstanding: [{ currencyCode: 'PKR', amount: 215_000 }],
  tenantsWithOutstanding: 2, suspendingWithin7Days: 1, overLimit: 0, lastLifecycleRunUtc: null, lifecycleRunOverdue: false
};

describe('subscription.util', () => {
  describe('status counters', () => {
    it('add up to the number of companies', () => {
      expect(statusCounterSum(DESIGN_KPIS)).toBe(DESIGN_KPIS.total);
    });

    it('are read one per status, and those nine are the whole sum', () => {
      const sum = SUBSCRIPTION_STATUSES.reduce((total, status) => total + statusCount(DESIGN_KPIS, status), 0);
      expect(sum).toBe(statusCounterSum(DESIGN_KPIS));
    });

    it('notice a counter that is missing from the total', () => {
      expect(statusCounterSum({ ...DESIGN_KPIS, terminated: 2 })).not.toBe(DESIGN_KPIS.total);
    });

    it('have a chip colour for every status', () => {
      for (const status of SUBSCRIPTION_STATUSES) {
        expect(STATUS_TOKENS[status].label).toBeTruthy();
        expect(STATUS_TOKENS[status].text).toMatch(/^#[0-9A-F]{6}$/);
      }
    });
  });

  describe('money', () => {
    it('writes the ISO code and the amount, never a symbol', () => {
      expect(formatMoney(165_000, 'PKR')).toBe('PKR 165,000');
      expect(formatMoney(20, 'USD')).toBe('USD 20.00');
      expect(formatMoney(-11_500, 'PKR')).toBe('− PKR 11,500');
    });

    it('does not invent a currency when none is given', () => {
      expect(formatMoney(1500, null)).toBe('1,500.00');
      expect(formatMoney(null, 'PKR')).toBe('—');
    });

    it('lists currencies side by side instead of adding them', () => {
      expect(formatAmounts([{ currencyCode: 'PKR', amount: 261_875 }, { currencyCode: 'USD', amount: 60 }]))
        .toBe('PKR 261,875 · USD 60.00');
      expect(formatAmounts([])).toBe('—');
    });
  });

  describe('plan quote', () => {
    const version = (over: Partial<PlanVersion>): PlanVersion => ({
      pricingModel: 'PerUnit', currencyCode: 'PKR', unitPriceMonthly: 5_500, yearlyDiscountPct: 15,
      minUnits: 30, trialDays: 0, ...over
    } as PlanVersion);

    it('bills the plan minimum when fewer devices are licensed', () => {
      const quote = quotePlanVersion(version({}), 1);

      expect(quote.billedUnits).toBe(30);
      expect(quote.monthly).toBe(165_000);
    });

    it('bills the licensed devices once they pass the minimum', () => {
      expect(quotePlanVersion(version({}), 40).monthly).toBe(220_000);
    });

    it('takes the yearly discount off twelve months, as the API does', () => {
      // API example: 2,500 yearly at 15% = 25,500 a unit.
      const quote = quotePlanVersion(version({ unitPriceMonthly: 2_500, minUnits: 1 }), 1);

      expect(quote.yearly).toBe(25_500);
    });

    it('rounds once, on the total, to the currency', () => {
      const usd = quotePlanVersion(version({ currencyCode: 'USD', unitPriceMonthly: 9.99, minUnits: 1 }), 3);

      expect(usd.monthly).toBe(29.97);
      expect(usd.yearly).toBe(305.69);
    });

    it('charges a flat plan once, whatever the number of vehicles', () => {
      const quote = quotePlanVersion(version({ pricingModel: 'Flat', unitPriceMonthly: 20_000, minUnits: 1 }), 12);

      expect(quote.flat).toBeTrue();
      expect(quote.monthly).toBe(20_000);
    });

    it('carries the trial days of the plan', () => {
      expect(quotePlanVersion(version({ trialDays: 14 }), 5).trialDays).toBe(14);
    });
  });

  describe('calendar dates', () => {
    it('are shown as sent, without a timezone shift', () => {
      expect(formatDay('2026-12-02')).toBe('2 Dec');
      expect(formatDay('2026-12-02', true)).toBe('2 Dec 2026');
      expect(formatDay(null)).toBe('—');
    });

    it('count whole days between two dates', () => {
      expect(daysBetween('2026-11-28', '2026-12-02')).toBe(4);
      expect(daysBetween('2026-11-28', '2026-11-17')).toBe(-11);
      expect(daysBetween('2026-11-28', 'nonsense')).toBeNull();
    });

    it('describe a date relative to today', () => {
      expect(relativeDays('2026-11-28', '2026-12-02')).toBe('in 4 days');
      expect(relativeDays('2026-11-28', '2026-11-17')).toBe('11 days ago');
      expect(relativeDays('2026-11-28', '2026-11-28')).toBe('today');
      expect(relativeDays('2026-11-28', '2026-11-29')).toBe('in 1 day');
    });

    it('add days across a month and a year end', () => {
      expect(addDays('2026-11-28', 7)).toBe('2026-12-05');
      expect(addDays('2026-12-28', 7)).toBe('2027-01-04');
    });
  });

  describe('usage', () => {
    it('is a percentage of the limit, capped at 100', () => {
      expect(usagePercent(2, 30)).toBe(7);
      expect(usagePercent(40, 30)).toBe(100);
    });

    it('has no percentage when the limit is unlimited', () => {
      expect(usagePercent(5, null)).toBeNull();
    });
  });

  describe('402 answers', () => {
    const problem = (body: unknown, status = 402) => new HttpErrorResponse({ status, error: body });

    it('are read by their code', () => {
      const read = readSubscriptionProblem(problem({
        code: 'SUBSCRIPTION_READ_ONLY', title: 'Read-only', detail: 'Your account is read-only.',
        subscriptionStatus: 'Restricted', suspendsOn: '2026-12-02'
      }));
      expect(read?.code).toBe('SUBSCRIPTION_READ_ONLY');
      expect(read?.subscriptionStatus).toBe('Restricted');
      expect(read?.suspendsOn).toBe('2026-12-02');
      expect(read?.detail).toBe('Your account is read-only.');
    });

    it('ignore a 402 with an unknown code and any other status', () => {
      expect(readSubscriptionProblem(problem({ code: 'SOMETHING_ELSE' }))).toBeNull();
      expect(readSubscriptionProblem(problem({ code: 'SUBSCRIPTION_SUSPENDED' }, 403))).toBeNull();
      expect(readSubscriptionProblem(new Error('x'))).toBeNull();
    });
  });

  describe('error messages', () => {
    it('explain a stale row version instead of showing the raw conflict', () => {
      expect(subscriptionErrorMessage(new HttpErrorResponse({ status: 409, error: { message: 'Row version mismatch' } })))
        .toContain('Reload and try again');
    });

    it('prefer the validation errors, then the message', () => {
      expect(subscriptionErrorMessage(new HttpErrorResponse({ status: 400, error: { message: 'Bad', errors: ['A reason is required.'] } })))
        .toBe('A reason is required.');
      expect(subscriptionErrorMessage(new HttpErrorResponse({ status: 422, error: { message: 'Type SK-0001 to confirm.' } })))
        .toBe('Type SK-0001 to confirm.');
      expect(subscriptionErrorMessage(new Error('x'), 'Fallback.')).toBe('Fallback.');
    });
  });
});
