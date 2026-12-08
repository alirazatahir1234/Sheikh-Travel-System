import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MOBILE_APP_DOWNLOADS, isMobileAppAvailable } from '../../core/mobile-app';
import { MobileAppPromoComponent } from './mobile-app-promo.component';

describe('MobileAppPromoComponent', () => {
  let fixture: ComponentFixture<MobileAppPromoComponent>;

  const links = () =>
    Array.from((fixture.nativeElement as HTMLElement).querySelectorAll<HTMLAnchorElement>('a.mobile-store-link'));

  beforeEach(async () => {
    localStorage.removeItem('sheikhgo.website.lang');
    await TestBed.configureTestingModule({
      imports: [MobileAppPromoComponent],
      providers: [provideRouter([])],
    }).compileComponents();
    fixture = TestBed.createComponent(MobileAppPromoComponent);
  });

  for (const variant of ['section', 'banner'] as const) {
    it(`sends both phone buttons to the download page (${variant})`, () => {
      fixture.componentRef.setInput('variant', variant);
      fixture.detectChanges();

      expect(links().map(a => a.getAttribute('href'))).toEqual(['/download#ios', '/download#android']);
      // In-site links: no new tab, and never a dead "#…coming-soon" anchor.
      expect(links().every(a => a.getAttribute('target') === null)).toBe(true);
    });
  }

  it('labels each button by phone type and says honestly whether the app can be installed yet', () => {
    fixture.detectChanges();
    const [ios, android] = links();

    expect(ios.textContent).toContain('iPhone');
    expect(android.textContent).toContain('Android');
    expect(ios.classList.contains('is-placeholder')).toBe(!isMobileAppAvailable('ios', MOBILE_APP_DOWNLOADS));
    expect(android.classList.contains('is-placeholder')).toBe(!isMobileAppAvailable('android', MOBILE_APP_DOWNLOADS));
    expect(ios.textContent).toContain(isMobileAppAvailable('ios') ? 'Get the app' : 'Coming soon');
    expect(android.textContent).toContain(isMobileAppAvailable('android') ? 'Get the app' : 'Coming soon');
  });
});
