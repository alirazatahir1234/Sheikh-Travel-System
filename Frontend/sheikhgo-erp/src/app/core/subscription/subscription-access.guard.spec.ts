import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { Observable, of } from 'rxjs';
import { AuthService } from '../services/auth.service';
import { TenantContextService } from '../services/tenant-context.service';
import { EntitlementStore } from './entitlement.store';
import { subscriptionAccessGuard } from './subscription-access.guard';
import { SubscriptionApiService } from './subscription-api.service';
import { MyEntitlements } from './subscription.models';

function entitlements(overrides: Partial<MyEntitlements> = {}): MyEntitlements {
  return {
    tenantId: 7, status: 'Active', accessLevel: 'Full', readOnly: false, modules: ['DASHBOARD', 'GPS', 'FLEET', 'BILLING'],
    limits: {}, banner: null, isPlatformStaff: false, isBillingUser: false, planName: 'Starter', suspendsOn: null, version: 'v1',
    ...overrides
  };
}

/** A route as the lazy feature files declare it: the page names its plan module in `data`. */
function route(subscriptionModule?: string): ActivatedRouteSnapshot {
  const leaf = { data: subscriptionModule ? { subscriptionModule } : {}, firstChild: null };
  return { data: { permissions: ['Travel.View'] }, firstChild: leaf } as unknown as ActivatedRouteSnapshot;
}

describe('subscriptionAccessGuard', () => {
  let api: jasmine.SpyObj<SubscriptionApiService>;
  let router: Router;

  beforeEach(() => {
    api = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getMyEntitlements']);
    TestBed.configureTestingModule({
      providers: [
        { provide: SubscriptionApiService, useValue: api },
        { provide: AuthService, useValue: { isLoggedIn: () => true, hasPermission: () => false, getToken: () => null } },
        { provide: TenantContextService, useValue: { companyChanged$: of<string>() } }
      ]
    });
    router = TestBed.inject(Router);
  });

  function run(value: MyEntitlements | null, target: ActivatedRouteSnapshot, url: string): boolean | string {
    api.getMyEntitlements.and.returnValue(value ? of(value) : new Observable<MyEntitlements>(s => s.error(new Error('offline'))));
    TestBed.inject(EntitlementStore).clear();
    let answer: boolean | UrlTree | undefined;
    const result = TestBed.runInInjectionContext(() =>
      subscriptionAccessGuard(target, { url } as RouterStateSnapshot)) as Observable<boolean | UrlTree>;
    result.subscribe(v => (answer = v));
    return answer instanceof UrlTree ? router.serializeUrl(answer) : (answer as boolean);
  }

  it('sends platform staff to the locked-module page when the selected company is not licensed for the module', () => {
    const answer = run(entitlements({ isPlatformStaff: true }), route('TRAVEL_AGENCY'), '/travel/enquiries?status=New');

    expect(answer).toBe('/account/module-locked?module=TRAVEL_AGENCY&from=%2Ftravel%2Fenquiries%3Fstatus%3DNew');
  });

  it('lets platform staff into a module the selected company is licensed for', () => {
    const staff = entitlements({ isPlatformStaff: true, modules: ['DASHBOARD', 'CARGO_CLEARANCE', 'BILLING'] });

    expect(run(staff, route('CARGO_CLEARANCE'), '/cargo-clearance')).toBeTrue();
  });

  it('opens the locked-module page instead of GPS and fleet screens for a company that bought only TravelNexus', () => {
    const travel = entitlements({ modules: ['DASHBOARD', 'ACCESS', 'TRAVEL_AGENCY'] });

    expect(run(travel, route('GPS'), '/gps-tracking/live'))
      .toBe('/account/module-locked?module=GPS&from=%2Fgps-tracking%2Flive');
    expect(run(travel, route('FLEET'), '/vehicles')).toBe('/account/module-locked?module=FLEET&from=%2Fvehicles');
    expect(run(travel, route('TRAVEL_AGENCY'), '/travel/dashboard')).toBeTrue();
  });

  it('never holds platform staff back by the company status, nor on a page that names no module', () => {
    const suspended = entitlements({ isPlatformStaff: true, status: 'Suspended', accessLevel: 'BillingOnly', modules: ['BILLING'] });

    expect(run(suspended, route(), '/vehicles')).toBeTrue();
  });

  it('sends a company user to the locked-module page when the plan does not include the module', () => {
    const answer = run(entitlements(), route('CARGO_CLEARANCE'), '/cargo-clearance');

    expect(answer).toBe('/account/module-locked?module=CARGO_CLEARANCE&from=%2Fcargo-clearance');
  });

  it('still sends a blocked company to its billing notice first', () => {
    const blocked = entitlements({ status: 'Suspended', accessLevel: 'BillingOnly', modules: ['BILLING'] });

    expect(run(blocked, route('TRAVEL_AGENCY'), '/travel/dashboard')).toBe('/account/paused');
  });

  it('opens the page when the entitlement could not be loaded: the API still refuses what is not licensed', () => {
    expect(run(null, route('TRAVEL_AGENCY'), '/travel/dashboard')).toBeTrue();
  });
});
