import { TestBed } from '@angular/core/testing';
import { of, throwError, NEVER } from 'rxjs';
import { BILLING_ROUTE, EntitlementStore, PAUSED_ROUTE, blockedLanding, isOpenWhileBlocked } from './entitlement.store';
import { MyEntitlements } from './subscription.models';
import { SubscriptionApiService } from './subscription-api.service';
import { TenantContextService } from '../services/tenant-context.service';
import { AuthService } from '../services/auth.service';

function entitlements(overrides: Partial<MyEntitlements> = {}): MyEntitlements {
  return {
    tenantId: 7, status: 'Active', accessLevel: 'Full', readOnly: false, modules: ['DASHBOARD', 'GPS', 'FLEET', 'BILLING'],
    limits: {}, banner: null, isPlatformStaff: false, isBillingUser: false, planName: 'Starter', suspendsOn: null, version: 'v1',
    ...overrides
  };
}

describe('EntitlementStore', () => {
  let api: jasmine.SpyObj<SubscriptionApiService>;
  let store: EntitlementStore;

  beforeEach(() => {
    sessionStorage.clear();
    api = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getMyEntitlements']);
    const authStub = { hasPermission: () => false, getToken: () => null, isLoggedIn: () => false } as unknown as AuthService;
    TestBed.configureTestingModule({
      providers: [
        { provide: SubscriptionApiService, useValue: api },
        { provide: AuthService, useValue: authStub }
      ]
    });
    store = TestBed.inject(EntitlementStore);
  });

  function load(value: MyEntitlements): void {
    api.getMyEntitlements.and.returnValue(of(value));
    store.refresh().subscribe();
  }

  it('shows everything until the entitlement is known, and never hides anything from platform staff', () => {
    expect(store.hasModule('CRM')).toBeTrue();

    load(entitlements({ isPlatformStaff: true, accessLevel: 'BillingOnly', status: 'Suspended', modules: ['BILLING'] }));
    expect(store.hasModule('CRM')).toBeTrue();
    expect(store.blocked()).toBeFalse();
    expect(store.readOnly()).toBeFalse();
  });

  it('knows which modules the plan includes, whatever the letter case', () => {
    load(entitlements());
    expect(store.hasModule('fleet')).toBeTrue();
    expect(store.hasModule('CRM')).toBeFalse();
  });

  it('tells platform staff what the selected company really has, which hasModule hides from them', () => {
    expect(store.companyHasModule('TRAVEL_AGENCY')).withContext('unknown yet').toBeTrue();

    load(entitlements({ isPlatformStaff: true, modules: ['DASHBOARD', 'GPS', 'BILLING'] }));
    expect(store.hasModule('TRAVEL_AGENCY')).toBeTrue();
    expect(store.companyHasModule('TRAVEL_AGENCY')).toBeFalse();
    expect(store.companyHasModule('gps')).toBeTrue();

    load(entitlements({ isPlatformStaff: false, modules: ['DASHBOARD', 'TRAVEL_AGENCY'] }));
    expect(store.companyHasModule('TRAVEL_AGENCY')).toBeTrue();
    expect(store.companyHasModule('CARGO_CLEARANCE')).toBeFalse();
  });

  it('is read-only while restricted and blocked while suspended', () => {
    load(entitlements({ status: 'Restricted', accessLevel: 'ReadOnly', readOnly: true }));
    expect(store.readOnly()).toBeTrue();
    expect(store.blocked()).toBeFalse();

    load(entitlements({ status: 'Suspended', accessLevel: 'BillingOnly', readOnly: true, modules: ['BILLING'] }));
    expect(store.blocked()).toBeTrue();
  });

  it('keeps the last entitlement when a reload fails', () => {
    load(entitlements({ status: 'PastDue' }));
    api.getMyEntitlements.and.returnValue(throwError(() => new Error('offline')));
    store.refresh().subscribe();
    expect(store.status()).toBe('PastDue');
  });

  it('says when a read failed and nothing is known, so a page waiting for it can stop waiting', () => {
    const offline = () => api.getMyEntitlements.and.returnValue(throwError(() => new Error('offline')));
    offline();
    store.refresh().subscribe();
    expect(store.loaded()).toBeFalse();
    expect(store.loadFailed()).toBeTrue();

    // A company switch or sign-out forgets it with the entitlement.
    store.clear();
    expect(store.loadFailed()).toBeFalse();

    // Reading again: not failed while the answer is on its way.
    offline();
    store.refresh().subscribe();
    api.getMyEntitlements.and.returnValue(NEVER);
    store.refresh().subscribe();
    expect(store.loadFailed()).toBeFalse();
    store.clear();

    // A failed reload that keeps an earlier value is not "nothing known".
    load(entitlements());
    offline();
    store.refresh().subscribe();
    expect(store.loaded()).toBeTrue();
    expect(store.loadFailed()).toBeFalse();
  });

  it('loads once for callers that only need it to be there', () => {
    load(entitlements());
    store.ensureLoaded().subscribe();
    expect(api.getMyEntitlements).toHaveBeenCalledTimes(1);
  });

  it('lets a trial banner be dismissed, and shows a new message again', () => {
    const trial = entitlements({
      status: 'Trial',
      banner: { level: 'info', code: 'TRIAL', message: 'Your trial ends on 1 Dec.', actionLabel: 'Compare plans', actionRoute: BILLING_ROUTE, dismissible: true }
    });
    load(trial);
    expect(store.banner()).not.toBeNull();

    store.dismissBanner();
    expect(store.banner()).toBeNull();

    load({ ...trial, banner: { ...trial.banner!, message: 'Your trial ends tomorrow.' } });
    expect(store.banner()?.message).toBe('Your trial ends tomorrow.');
  });

  it('never hides a banner that cannot be dismissed', () => {
    load(entitlements({
      status: 'Restricted', accessLevel: 'ReadOnly', readOnly: true,
      banner: { level: 'warning', code: 'RESTRICTED', message: 'Read-only.', actionLabel: 'View invoice', actionRoute: BILLING_ROUTE, dismissible: false }
    }));
    store.dismissBanner();
    expect(store.banner()).not.toBeNull();
  });

  it('forgets the entitlement on sign-out', () => {
    load(entitlements());
    store.clear();
    expect(store.loaded()).toBeFalse();
  });
});

describe('blocked-company routing', () => {
  it('keeps the billing pages, the notices, the profile and sign-in open', () => {
    for (const url of ['/settings/billing', '/settings/billing/invoices/141', '/account/paused', '/account/module-locked?module=CRM', '/profile', '/auth/login']) {
      expect(isOpenWhileBlocked(url)).withContext(url).toBeTrue();
    }
  });

  it('closes everything else, including other settings pages', () => {
    for (const url of ['/dashboard', '/settings', '/settings/billing-old', '/vehicles', '/platform/subscriptions']) {
      expect(isOpenWhileBlocked(url)).withContext(url).toBeFalse();
    }
  });

  it('sends whoever can pay to the invoice and everybody else to the notice', () => {
    expect(blockedLanding({ isBillingUser: true })).toBe(BILLING_ROUTE);
    expect(blockedLanding({ isBillingUser: false })).toBe(PAUSED_ROUTE);
    expect(blockedLanding(null)).toBe(PAUSED_ROUTE);
  });
});
