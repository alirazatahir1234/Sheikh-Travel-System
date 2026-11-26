import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../../app-routing.module';
import { AuthService } from '../../../core/services/auth.service';
import { organizationJsonLd, webSiteJsonLd } from './structured-data';

describe('Website structured data', () => {
  const jsonLd = (id: string) => {
    const el = document.head.querySelector(`script[data-ws-json-ld="${id}"]`);
    return el ? JSON.parse(el.textContent ?? '') : null;
  };

  afterEach(() => document.head.querySelectorAll('script[data-ws-json-ld]').forEach(el => el.remove()));

  it('describes the organization with absolute URLs and the public phone line', () => {
    const org = organizationJsonLd();
    const contact = org['contactPoint'] as Array<{ telephone: string }>;

    expect(org['@type']).toBe('Organization');
    expect(org['url']).toBe('https://www.sheikhgo.com/');
    expect(org['logo']).toMatch(/^https:\/\/www\.sheikhgo\.com\/.+\.png$/);
    expect(contact[0].telephone).toBe('+923177368305');
  });

  it('names the website', () => {
    const site = webSiteJsonLd();

    expect(site['@type']).toBe('WebSite');
    expect(site['name']).toBe('SheikhGo');
    expect(site['url']).toBe('https://www.sheikhgo.com/');
  });

  describe('on real routes (guest)', () => {
    beforeEach(() => {
      TestBed.configureTestingModule({
        providers: [
          provideRouter(routes),
          provideHttpClient(),
          provideHttpClientTesting(),
          provideNoopAnimations(),
          { provide: AuthService, useValue: { isLoggedIn: () => false } },
        ],
      });
    });

    it('home adds Organization and WebSite; an inner page swaps them for a breadcrumb', async () => {
      const harness = await RouterTestingHarness.create();

      await harness.navigateByUrl('/');
      expect(jsonLd('organization')?.['@type']).toBe('Organization');
      expect(jsonLd('website')?.['@type']).toBe('WebSite');
      expect(jsonLd('breadcrumb')).toBeNull();

      await harness.navigateByUrl('/features');
      expect(jsonLd('organization')).toBeNull();
      expect(jsonLd('website')).toBeNull();
      expect(jsonLd('breadcrumb')?.itemListElement[1].item).toBe('https://www.sheikhgo.com/features');
    });
  });
});
