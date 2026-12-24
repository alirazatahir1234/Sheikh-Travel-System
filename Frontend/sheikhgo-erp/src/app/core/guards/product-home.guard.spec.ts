import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { Observable, of } from 'rxjs';
import { AuthService } from '../services/auth.service';
import { EntitlementStore } from '../subscription/entitlement.store';
import { productHomeGuard } from './product-home.guard';

describe('productHomeGuard', () => {
  function run(modules: string[] | null, permissions: string[]): boolean | string {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { hasPermission: (code: string) => permissions.includes(code) } },
        { provide: EntitlementStore, useValue: { ensureLoaded: () => of(modules ? { modules } : null) } }
      ]
    });
    let answer: boolean | UrlTree | undefined;
    (TestBed.runInInjectionContext(() =>
      productHomeGuard({} as ActivatedRouteSnapshot, { url: '/dashboard' } as RouterStateSnapshot)) as Observable<boolean | UrlTree>)
      .subscribe(v => (answer = v));
    return answer instanceof UrlTree ? TestBed.inject(Router).serializeUrl(answer) : (answer as boolean);
  }

  it('opens the dashboard for a GPS company', () => {
    expect(run(['DASHBOARD', 'GPS', 'FLEET'], ['Travel.View'])).toBeTrue();
  });

  it('takes a travel company to TravelNexus and a cargo company to Cargo', () => {
    expect(run(['DASHBOARD', 'TRAVEL_AGENCY'], ['Travel.View'])).toBe('/travel');
    TestBed.resetTestingModule();
    expect(run(['DASHBOARD', 'CARGO_CLEARANCE'], ['Cargo.View'])).toBe('/cargo-clearance');
  });

  it('opens the dashboard as before when the company\'s modules could not be loaded', () => {
    expect(run(null, [])).toBeTrue();
  });
});
