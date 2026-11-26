import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Route, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from './app-routing.module';
import { guestCanMatch } from './core/guards/guest.guard';
import { AuthService } from './core/services/auth.service';

describe('Unknown URLs', () => {
  describe('for a guest', () => {
    beforeEach(() => {
      TestBed.configureTestingModule({
        providers: [
          provideRouter(routes),
          provideHttpClient(),
          provideHttpClientTesting(),
          { provide: AuthService, useValue: { isLoggedIn: () => false } },
        ],
      });
    });

    it('show the branded 404 page and keep the URL', async () => {
      const harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/no-such-page');

      expect(harness.routeNativeElement?.querySelector('app-not-found-page')).not.toBeNull();
      expect(harness.routeNativeElement?.querySelector('app-site-footer')).not.toBeNull();
      expect(TestBed.inject(Location).path()).toBe('/no-such-page');
    });

    it('do not shadow real pages', async () => {
      const harness = await RouterTestingHarness.create();
      await harness.navigateByUrl('/terms-and-conditions');

      expect(harness.routeNativeElement?.querySelector('app-not-found-page')).toBeNull();
      expect(TestBed.inject(Location).path()).toBe('/terms-and-conditions');
    });
  });

  it('match the 404 page for guests only, just before the final redirect', () => {
    const guestNotFound = routes[routes.length - 2];
    const finalRedirect = routes[routes.length - 1];

    expect(guestNotFound.path).toBe('**');
    expect(guestNotFound.canMatch).toEqual([guestCanMatch]);
    expect(finalRedirect).toEqual({ path: '**', redirectTo: '' });
  });

  it('send signed-in users past the 404 page to the existing redirect', () => {
    TestBed.configureTestingModule({
      providers: [{ provide: AuthService, useValue: { isLoggedIn: () => true } }],
    });

    const matched = TestBed.runInInjectionContext(() => guestCanMatch({} as Route, []));

    expect(matched).toBeFalse();
  });
});
