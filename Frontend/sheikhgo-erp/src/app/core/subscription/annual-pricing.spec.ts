import { PlanVersion } from './subscription.models';
import { quotePlanVersion } from './subscription.util';
import { subscriptionPeriodEnd } from '../models/platform.model';

function version(over: Partial<PlanVersion>): PlanVersion {
  return {
    planCode: 'STARTER', planName: 'Starter', status: 'Published', pricingModel: 'Flat', currencyCode: 'PKR',
    unitPriceMonthly: 1_500, yearlyDiscountPct: 15, minUnits: 1, trialDays: 0, offerMonthly: true, offerYearly: true, ...over
  } as PlanVersion;
}

describe('annual pricing in the ERP (SG-47)', () => {
  it('quotes a plan\'s own yearly price exactly, once per company on a flat plan', () => {
    const quote = quotePlanVersion(version({ priceYearly: 17_000 }), 40);
    expect(quote.yearly).toBe(17_000);
    expect(quote.yearlyExact).toBeTrue();
    expect(quote.yearlyDiscountPct).toBe(0);
  });

  it('counts vehicles for a per-vehicle yearly price', () => {
    expect(quotePlanVersion(version({ pricingModel: 'PerUnit', priceYearly: 10_000 }), 5).yearly).toBe(50_000);
  });

  it('derives the year from the monthly price when the plan has no yearly price', () => {
    const quote = quotePlanVersion(version({ priceYearly: null }), 1);
    expect(quote.yearly).toBe(15_300);
    expect(quote.yearlyExact).toBeFalse();
  });

  it('ends a period the day before the same date next year, as the API does', () => {
    expect(subscriptionPeriodEnd('2026-11-12', 'Yearly')).toBe('2027-11-11');
    expect(subscriptionPeriodEnd('2026-11-12', 'Monthly')).toBe('2026-12-11');
    expect(subscriptionPeriodEnd('2026-01-31', 'Monthly')).toBe('2026-02-27');
  });
});
