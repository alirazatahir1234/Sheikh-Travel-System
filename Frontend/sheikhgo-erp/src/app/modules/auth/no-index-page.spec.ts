import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Meta } from '@angular/platform-browser';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app-routing.module';
import { AuthService } from '../../core/services/auth.service';

describe('Robots tag on private pages', () => {
  let meta: Meta;
  const robots = () => meta.getTag('name="robots"')?.content;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideNoopAnimations(),
        { provide: AuthService, useValue: { isLoggedIn: () => false, getHomeRoute: () => '/dashboard' } },
      ],
    });
    meta = TestBed.inject(Meta);
    meta.removeTag('name="robots"');
  });

  afterEach(() => meta.removeTag('name="robots"'));

  for (const url of ['/auth/login', '/auth/forgot-password', '/auth/reset-password?token=abc']) {
    it(`marks ${url} noindex,nofollow`, async () => {
      const harness = await RouterTestingHarness.create();
      await harness.navigateByUrl(url);

      expect(robots()).toBe('noindex,nofollow');
    });
  }

  it('marks the tokenised trip feedback link noindex', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/rate/some-token');

    expect(robots()).toBe('noindex,follow');
  });

  it('does not carry noindex over to the next public page', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/auth/login');
    await harness.navigateByUrl('/privacy-policy');

    expect(robots()).toBe('index,follow');
  });
});
