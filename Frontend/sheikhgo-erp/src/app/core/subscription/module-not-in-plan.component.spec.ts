import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../services/auth.service';
import { TenantContextService } from '../services/tenant-context.service';
import { EntitlementStore } from './entitlement.store';
import { ModuleNotInPlanComponent, moduleDisplayName } from './module-not-in-plan.component';
import { SubscriptionApiService } from './subscription-api.service';
import { MyEntitlements } from './subscription.models';

function entitlements(overrides: Partial<MyEntitlements> = {}): MyEntitlements {
  return {
    tenantId: 7, status: 'Active', accessLevel: 'Full', readOnly: false, modules: ['DASHBOARD', 'GPS', 'BILLING'],
    limits: {}, banner: null, isPlatformStaff: false, isBillingUser: false, planName: 'Starter', suspendsOn: null, version: 'v1',
    ...overrides
  };
}

describe('ModuleNotInPlanComponent', () => {
  function render(value: MyEntitlements, permissions: string[] = [], module = 'TRAVEL_AGENCY'): HTMLElement {
    const api = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getMyEntitlements']);
    api.getMyEntitlements.and.returnValue(of(value));
    TestBed.configureTestingModule({
      imports: [ModuleNotInPlanComponent],
      providers: [
        provideRouter([]),
        { provide: SubscriptionApiService, useValue: api },
        { provide: AuthService, useValue: { hasPermission: (p: string) => permissions.includes(p) } },
        { provide: TenantContextService, useValue: { companyChanged$: of<string>() } }
      ]
    });
    TestBed.inject(EntitlementStore).refresh().subscribe();
    const fixture = TestBed.createComponent(ModuleNotInPlanComponent);
    fixture.componentRef.setInput('module', module);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  const links = (el: HTMLElement) =>
    Array.from(el.querySelectorAll('a')).map(a => ({ text: a.textContent?.trim(), href: a.getAttribute('href') }));

  it('gives platform staff a link to the selected company\'s plan', () => {
    const el = render(entitlements({ isPlatformStaff: true, tenantId: 42, planName: 'Fleet Pro' }), ['Platform.Subscriptions.View']);

    expect(el.querySelector('h1')?.textContent).toBe("TravelNexus isn't included in this company's Fleet Pro plan");
    expect(links(el)).toContain({ text: "Open this company's plan", href: '/platform/subscriptions/42/entitlements' });
    expect(el.textContent).not.toContain('Request upgrade');
    expect(el.textContent).not.toContain('Ask your administrator');
  });

  it('tells platform staff who cannot open Subscriptions whom to ask, without a dead link', () => {
    const el = render(entitlements({ isPlatformStaff: true }), [], 'CARGO_CLEARANCE');

    expect(el.querySelector('h1')?.textContent).toContain("Cargo & Customs isn't included in this company's");
    expect(el.textContent).toContain('Ask a SheikhGo subscriptions administrator');
    expect(links(el).map(l => l.href)).toEqual(['/dashboard']);
  });

  it('keeps the company\'s own path: whoever handles billing requests the upgrade', () => {
    const el = render(entitlements({ isBillingUser: true }));

    expect(el.querySelector('h1')?.textContent).toBe("TravelNexus isn't included in your Starter plan");
    expect(links(el)).toContain({ text: 'Request upgrade', href: '/settings/billing?request=TRAVEL_AGENCY' });
  });

  it('asks every other company user to go to their administrator', () => {
    const el = render(entitlements());

    expect(el.textContent).toContain('Ask your administrator to request an upgrade.');
    expect(links(el).map(l => l.href)).toEqual(['/dashboard']);
  });

  it('does not blame the plan while the account is read-only: every non-core module is held back then', () => {
    const el = render(entitlements({
      status: 'Restricted', accessLevel: 'ReadOnly', readOnly: true, isBillingUser: true, suspendsOn: '2027-02-01'
    }));

    expect(el.querySelector('h1')?.textContent).toBe("TravelNexus isn't available while your account is read-only");
    expect(el.textContent).toContain('service is suspended on');
    expect(el.textContent).not.toContain("isn't included in your");
  });

  it('guesses no next step while it is not known who is looking', () => {
    const api = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getMyEntitlements']);
    TestBed.configureTestingModule({
      imports: [ModuleNotInPlanComponent],
      providers: [
        provideRouter([]),
        { provide: SubscriptionApiService, useValue: api },
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: TenantContextService, useValue: { companyChanged$: of<string>() } }
      ]
    });
    const fixture = TestBed.createComponent(ModuleNotInPlanComponent);
    fixture.componentRef.setInput('module', 'TRAVEL_AGENCY');
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;

    expect(el.querySelector('h1')?.textContent).toBe("TravelNexus isn't included in the current plan");
    expect(links(el).map(l => l.href)).toEqual(['/dashboard']);
    expect(el.textContent).not.toContain('Ask your administrator');
  });

  it('names the modules as the product does and reads any other code', () => {
    expect(moduleDisplayName('travel_agency')).toBe('TravelNexus');
    expect(moduleDisplayName('CARGO_CLEARANCE')).toBe('Cargo & Customs');
    expect(moduleDisplayName('CRM')).toBe('Crm');
    expect(moduleDisplayName('')).toBe('This module');
  });
});
