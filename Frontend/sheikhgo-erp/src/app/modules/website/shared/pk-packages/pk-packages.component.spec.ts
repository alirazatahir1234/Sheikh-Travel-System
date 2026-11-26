import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { WEBSITE_BRAND, WEBSITE_CONTACT_PHONES } from '../../core/brand';
import { WEBSITE_MESSAGES } from '../../core/i18n/messages';
import { WEBSITE_LANGUAGE_STORAGE_KEY, WebsiteLanguage } from '../../core/i18n/website-language';
import { WebsiteI18nService } from '../../core/website-i18n.service';
import { PK_PACKAGE_MESSAGE_KEYS, PkPackagesComponent } from './pk-packages.component';

/**
 * The section must match the printed sales flyer. These lines are copied from the flyer, not
 * from the component, so a change to a price, a fee or a feature has to be made in both places.
 */
const FLYER = [
  {
    id: 'basic',
    name: 'Basic',
    price: 'PKR 15,000',
    yearlyFee: 'Yearly Fee: PKR 10,000',
    hardware: 'Includes Jimi X3 GPS Tracker',
    inherits: null,
    features: [
      'Live GPS Tracking',
      'Trip History & Route Replay',
      'Speed & Ignition Alerts',
      'Geofence Alerts',
      'Mobile App Access',
    ],
  },
  {
    id: 'premium',
    name: 'Premium',
    price: 'PKR 40,000',
    yearlyFee: 'Yearly Fee: PKR 20,000',
    hardware: 'Includes X3 Tracker + Fuel Sensor',
    inherits: 'Everything in Basic, plus:',
    features: [
      'Live Fuel Monitoring & Fuel-Theft Alerts',
      'Driver Management & Performance',
      'Maintenance & Service Alerts',
      'Reports & PDF Export',
      'Client Live Tracking Links',
    ],
  },
  {
    id: 'pro',
    name: 'Pro',
    price: 'PKR 50,000',
    yearlyFee: 'Yearly Fee: PKR 25,000',
    hardware: 'Includes X3 Tracker + Fuel Sensor',
    inherits: 'Everything in Premium, plus:',
    features: [
      'Vehicle Rental & Booking ERP',
      'Automated Invoicing & Payments',
      'WhatsApp Business Integration',
      'Multi-Branch & User Roles',
      'Unlimited Client Links',
    ],
  },
] as const;

const LANGUAGES: readonly WebsiteLanguage[] = ['en', 'de', 'ar'];

describe('PkPackagesComponent', () => {
  let i18n: WebsiteI18nService;

  beforeEach(() => {
    localStorage.removeItem(WEBSITE_LANGUAGE_STORAGE_KEY);
    TestBed.configureTestingModule({
      imports: [PkPackagesComponent],
      providers: [provideRouter([])],
    });
    i18n = TestBed.inject(WebsiteI18nService);
  });

  afterEach(() => {
    // setLanguage stores the choice and flips <html dir>; keep both out of other specs.
    i18n.setLanguage('en');
    localStorage.removeItem(WEBSITE_LANGUAGE_STORAGE_KEY);
  });

  function render(): HTMLElement {
    const fixture = TestBed.createComponent(PkPackagesComponent);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  /** Visible text with whitespace collapsed and icon ligatures ("check_circle") left out. */
  function text(el: Element | null | undefined): string {
    if (!el) return '';
    const copy = el.cloneNode(true) as Element;
    copy.querySelectorAll('mat-icon').forEach(icon => icon.remove());
    return (copy.textContent ?? '').replace(/\s+/g, ' ').trim();
  }

  function card(root: HTMLElement, id: string): HTMLElement {
    return root.querySelector(`.pk-card[data-package="${id}"]`) as HTMLElement;
  }

  it('shows Basic, Premium and Pro in that order', () => {
    const ids = Array.from(render().querySelectorAll('.pk-card')).map(c => c.getAttribute('data-package'));

    expect(ids).toEqual(['basic', 'premium', 'pro']);
  });

  for (const pkg of FLYER) {
    it(`${pkg.name}: price, yearly fee, hardware and features match the flyer`, () => {
      const el = card(render(), pkg.id);

      expect(text(el.querySelector('.pk-name'))).toBe(pkg.name);
      expect(text(el.querySelector('.pk-price'))).toBe(pkg.price);
      expect(text(el.querySelector('.pk-yearly'))).toBe(pkg.yearlyFee);
      expect(text(el.querySelector('.pk-hardware'))).toBe(pkg.hardware);
      expect(text(el.querySelector('.pk-inherits')) || null).toBe(pkg.inherits);
      expect(Array.from(el.querySelectorAll('.pk-features li')).map(text)).toEqual([...pkg.features]);
    });
  }

  it('marks only Premium as most popular', () => {
    const root = render();

    expect(root.querySelectorAll('.pk-badge').length).toBe(1);
    expect(text(card(root, 'premium').querySelector('.pk-badge'))).toBe('Most popular');
    expect(card(root, 'premium').classList.contains('pk-card--featured')).toBeTrue();
  });

  it('shows the Jimi X3 callout and who the packages are for', () => {
    const root = render();

    expect(text(root.querySelector('.pk-x3-title'))).toBe('New Jimi X3 Smart Tracker');
    expect(text(root.querySelector('.pk-x3-text'))).toBe(
      'Live Fuel Level, Refuel & Fuel-Theft Alerts, Ignition & Battery — right in the app!',
    );
    expect(text(root.querySelector('.pk-audience'))).toBe('Specially for Rent A Car & Fleet Businesses');
  });

  it("offers the site's demo phone number and email", () => {
    const root = render();
    const hrefs = Array.from(root.querySelectorAll('.pk-contact a')).map(a => a.getAttribute('href'));

    expect(text(root.querySelector('.pk-contact-cta'))).toBe('For Demo Contact Us');
    expect(hrefs).toContain(`tel:${WEBSITE_CONTACT_PHONES[0].tel}`);
    expect(hrefs).toContain(`mailto:${WEBSITE_BRAND.salesEmail}`);
  });

  it('has every string in English, German and Arabic', () => {
    for (const lang of LANGUAGES) {
      const missing = PK_PACKAGE_MESSAGE_KEYS.filter(key => {
        const value: string | undefined = WEBSITE_MESSAGES[lang][key];
        return !value?.trim();
      });

      expect(missing).withContext(`keys missing in "${lang}"`).toEqual([]);
    }
  });

  it('never shows a raw dictionary key, in any language', () => {
    for (const lang of LANGUAGES) {
      i18n.setLanguage(lang);

      expect(render().textContent).withContext(lang).not.toContain('pages.pricing.');
    }
  });

  it('translates the copy but keeps the flyer figures when the language changes', () => {
    i18n.setLanguage('de');
    const el = card(render(), 'basic');

    expect(text(el.querySelector('.pk-yearly'))).toBe('Jahresgebühr: PKR 10,000');
    expect(text(el.querySelector('.pk-price'))).toBe('PKR 15,000');
  });
});
