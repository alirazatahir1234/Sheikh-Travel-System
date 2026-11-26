import { WEBSITE_MESSAGES } from './i18n/messages';
import { WebsiteLanguage } from './i18n/website-language';
import { INDUSTRY_ITEMS, NEXUS_PORTFOLIO_ITEMS } from './site-catalog';

const LANGUAGES: readonly WebsiteLanguage[] = ['en', 'ar', 'de'];

/** A key missing in every language renders as the raw key (e.g. "catalog.vehicle-rental.title"). */
describe('Website translations', () => {
  it('have every English key in Arabic and German', () => {
    const englishKeys = Object.keys(WEBSITE_MESSAGES.en);

    for (const lang of ['ar', 'de'] as const) {
      const missing = englishKeys.filter(key => !(key in WEBSITE_MESSAGES[lang]));
      expect(missing).withContext(`keys missing in ${lang}`).toEqual([]);
    }
  });

  it('have a title and text for every Solutions menu entry', () => {
    for (const lang of LANGUAGES) {
      for (const item of NEXUS_PORTFOLIO_ITEMS) {
        for (const field of ['title', 'text']) {
          const key = `catalog.${item.slug}.${field}`;
          expect(WEBSITE_MESSAGES[lang][key]?.trim()).withContext(`${lang}: ${key}`).toBeTruthy();
        }
      }
    }
  });

  it('have a title and text for every industry entry', () => {
    for (const lang of LANGUAGES) {
      for (const item of INDUSTRY_ITEMS) {
        for (const field of ['title', 'text']) {
          const key = `industry.${item.i18nKey}.${field}`;
          expect(WEBSITE_MESSAGES[lang][key]?.trim()).withContext(`${lang}: ${key}`).toBeTruthy();
        }
      }
    }
  });
});
