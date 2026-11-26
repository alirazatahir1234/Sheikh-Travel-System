import { TestBed } from '@angular/core/testing';
import { WebsiteSeoService } from '../../core/seo.service';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { MESSAGES_AR } from '../../core/i18n/messages.ar';
import { MESSAGES_DE } from '../../core/i18n/messages.de';
import { MESSAGES_EN } from '../../core/i18n/messages.en';
import { PricingPage } from './pricing.page';

describe('PricingPage GPS & fleet plans (PKR)', () => {
  let page: PricingPage;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [{ provide: WebsiteSeoService, useValue: { set: () => undefined } }],
    });
    TestBed.inject(WebsiteI18nService).setLanguage('en');
    page = TestBed.runInInjectionContext(() => new PricingPage());
  });

  it('lists Basic, Premium and Pro with the flyer prices and yearly fees', () => {
    const plans = page.trackerAnnualTiers();
    expect(plans.map(p => p.id)).toEqual(['basic', 'premium', 'pro']);
    expect(plans.map(p => p.price)).toEqual(['15,000', '40,000', '50,000']);
    expect(plans.map(p => p.yearlyFee)).toEqual(['10,000', '20,000', '25,000']);
  });

  it('features only Premium as most popular', () => {
    const plans = page.trackerAnnualTiers();
    expect(plans.filter(p => p.featured).map(p => p.id)).toEqual(['premium']);
    expect(plans[1].badge).toBe('Most popular');
    expect(plans[0].badge).toBeUndefined();
  });

  it('gives each plan five translated features and its hardware line', () => {
    for (const plan of page.trackerAnnualTiers()) {
      expect(plan.features.length).toBe(5);
      for (const text of [plan.name, plan.hardware, ...plan.features]) {
        expect(text.startsWith('pages.')).withContext(`${plan.id}: ${text}`).toBeFalse();
      }
    }
    expect(page.trackerAnnualTiers()[0].hardware).toBe('Includes Jimi X3 GPS Tracker');
  });

  it('has every gpsPlan key translated in Arabic and German', () => {
    const enKeys = Object.keys(MESSAGES_EN).filter(k => k.startsWith('pages.pricing.gpsPlan.'));
    expect(enKeys.length).toBeGreaterThan(0);
    for (const key of enKeys) {
      expect(MESSAGES_AR[key]).withContext(`ar ${key}`).toBeTruthy();
      expect(MESSAGES_DE[key]).withContext(`de ${key}`).toBeTruthy();
    }
  });
});
