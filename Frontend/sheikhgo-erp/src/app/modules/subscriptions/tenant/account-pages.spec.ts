import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { EntitlementStore } from '../../../core/subscription/entitlement.store';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { MyEntitlements } from '../../../core/subscription/subscription.models';
import { ModuleLockedPage, returnUrl } from './account-pages';

function entitlements(modules: string[]): MyEntitlements {
  return {
    tenantId: 7, status: 'Active', accessLevel: 'Full', readOnly: false, modules, limits: {}, banner: null,
    isPlatformStaff: true, isBillingUser: true, planName: 'Starter', suspendsOn: null, version: 'v1'
  };
}

describe('ModuleLockedPage', () => {
  let api: jasmine.SpyObj<SubscriptionApiService>;
  let navigateByUrl: jasmine.Spy;

  function open(query: Record<string, string>) {
    api = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getMyEntitlements']);
    TestBed.configureTestingModule({
      imports: [ModuleLockedPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap(query)) } },
        { provide: SubscriptionApiService, useValue: api },
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: TenantContextService, useValue: { companyChanged$: of<string>() } }
      ]
    });
    navigateByUrl = spyOn(TestBed.inject(Router), 'navigateByUrl').and.resolveTo(true);
    const fixture = TestBed.createComponent(ModuleLockedPage);
    fixture.detectChanges();
    return fixture;
  }

  function load(modules: string[]): void {
    api.getMyEntitlements.and.returnValue(of(entitlements(modules)));
    TestBed.inject(EntitlementStore).refresh().subscribe();
  }

  it('shows the one not-in-plan message while the company does not have the module', () => {
    const fixture = open({ module: 'TRAVEL_AGENCY', from: '/travel/enquiries' });
    // Entitlement not known yet (a company switch reloads it): no lock is claimed for the wrong company.
    expect(fixture.nativeElement.querySelector('sgs-module-not-in-plan')).toBeNull();
    expect(fixture.nativeElement.textContent).toContain('Checking the plan…');

    load(['DASHBOARD', 'BILLING']);
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('sgs-module-not-in-plan h1')?.textContent).toContain("TravelNexus isn't included");
    expect(navigateByUrl).not.toHaveBeenCalled();
  });

  it('goes on to the page that was asked for once the selected company has the module', () => {
    const fixture = open({ module: 'TRAVEL_AGENCY', from: '/travel/enquiries?status=New' });
    load(['DASHBOARD', 'BILLING']);
    fixture.detectChanges();

    // Staff switch to a company whose plan includes TravelNexus (or the plan was changed).
    load(['DASHBOARD', 'TRAVEL_AGENCY', 'BILLING']);
    fixture.detectChanges();

    expect(navigateByUrl).toHaveBeenCalledOnceWith('/travel/enquiries?status=New', { replaceUrl: true });
    expect(fixture.nativeElement.querySelector('sgs-module-not-in-plan')).toBeNull();
  });

  it('does not say "Checking the plan…" for ever when a company switch cannot read the new plan', () => {
    const fixture = open({ module: 'TRAVEL_AGENCY', from: '/travel/enquiries' });
    load(['DASHBOARD', 'BILLING']);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('sgs-module-not-in-plan')).not.toBeNull();

    // The switch forgets the previous company's entitlement and reads the new one, which fails.
    const store = TestBed.inject(EntitlementStore);
    store.clear();
    api.getMyEntitlements.and.returnValue(throwError(() => new Error('offline')));
    store.ensureLoaded().subscribe();
    fixture.detectChanges();

    // As the guard does when it cannot read the entitlement: the page asked for opens and the API
    // answers its calls. No lock is claimed for a company whose plan was not read.
    expect(navigateByUrl).toHaveBeenCalledOnceWith('/travel/enquiries', { replaceUrl: true });
    expect(fixture.nativeElement.querySelector('sgs-module-not-in-plan')).toBeNull();
  });

  it('opened after a failed read hands over once, and waits while the guard on the way fails again', () => {
    const fixture = open({ module: 'CARGO_CLEARANCE', from: '/cargo-clearance/dashboard' });
    const store = TestBed.inject(EntitlementStore);
    // A hard reload of the locked URL while the API is down: the guard's read failed and it let the page open.
    api.getMyEntitlements.and.returnValue(throwError(() => new Error('offline')));
    store.refresh().subscribe();
    fixture.detectChanges();
    expect(navigateByUrl).toHaveBeenCalledOnceWith('/cargo-clearance/dashboard', { replaceUrl: true });

    // The destination's guard reads again and fails too; the router replaces this page only once the
    // destination's component has loaded, and in that gap this page must not start over.
    const reply = new Subject<MyEntitlements>();
    api.getMyEntitlements.and.returnValue(reply);
    store.ensureLoaded().subscribe();
    fixture.detectChanges();
    reply.error(new Error('offline'));
    fixture.detectChanges();

    expect(navigateByUrl).toHaveBeenCalledTimes(1);
  });

  it('only ever returns to a page of this app, and never to itself', () => {
    expect(returnUrl('/cargo-clearance/shipments?new=1')).toBe('/cargo-clearance/shipments?new=1');
    expect(returnUrl(null)).toBe('/dashboard');
    expect(returnUrl('https://example.com/')).toBe('/dashboard');
    expect(returnUrl('//example.com/')).toBe('/dashboard');
    expect(returnUrl('/account/module-locked?module=X')).toBe('/dashboard');
  });
});
