import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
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

  it('only ever returns to a page of this app, and never to itself', () => {
    expect(returnUrl('/cargo-clearance/shipments?new=1')).toBe('/cargo-clearance/shipments?new=1');
    expect(returnUrl(null)).toBe('/dashboard');
    expect(returnUrl('https://example.com/')).toBe('/dashboard');
    expect(returnUrl('//example.com/')).toBe('/dashboard');
    expect(returnUrl('/account/module-locked?module=X')).toBe('/dashboard');
  });
});
