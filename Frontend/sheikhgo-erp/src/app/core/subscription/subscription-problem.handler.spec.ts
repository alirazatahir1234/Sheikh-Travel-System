import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { UiToastService } from '../../shared/components/ui/toast/ui-toast.service';
import { TenantContextService } from '../services/tenant-context.service';
import { EntitlementStore } from './entitlement.store';
import { SubscriptionApiService } from './subscription-api.service';
import { SubscriptionProblemHandler } from './subscription-problem.handler';
import { MyEntitlements } from './subscription.models';
import { SubscriptionProblem } from './subscription.util';

const refused: SubscriptionProblem = {
  code: 'MODULE_NOT_LICENSED',
  title: "TravelNexus isn't included in your Starter plan",
  detail: 'Ask SheikhGo to add TravelNexus to your subscription. Your data is not affected.',
  subscriptionStatus: 'Active',
  suspendsOn: null
};

describe('SubscriptionProblemHandler — module not in the plan', () => {
  let toast: jasmine.SpyObj<UiToastService>;

  function handlerFor(isPlatformStaff: boolean): SubscriptionProblemHandler {
    const value = {
      tenantId: 7, status: 'Active', accessLevel: 'Full', readOnly: false, modules: ['DASHBOARD'], limits: {}, banner: null,
      isPlatformStaff, isBillingUser: false, planName: 'Starter', suspendsOn: null, version: 'v1'
    } as MyEntitlements;
    const api = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getMyEntitlements']);
    api.getMyEntitlements.and.returnValue(of(value));
    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['warning']);
    TestBed.configureTestingModule({
      providers: [
        { provide: SubscriptionApiService, useValue: api },
        { provide: UiToastService, useValue: toast },
        { provide: Router, useValue: { url: '/travel/dashboard' } },
        { provide: TenantContextService, useValue: { companyChanged$: of<string>() } }
      ]
    });
    TestBed.inject(EntitlementStore).refresh().subscribe();
    return TestBed.inject(SubscriptionProblemHandler);
  }

  it('does not tell SheikhGo staff to "ask SheikhGo": it says where the plan is changed', () => {
    handlerFor(true).handle(refused);

    const [message, title] = toast.warning.calls.mostRecent().args;
    expect(title).toBe("Not in this company's plan");
    expect(message).toContain("selected company's plan");
    expect(message).not.toContain('Ask SheikhGo');
  });

  it('keeps the API\'s wording for the company\'s own users', () => {
    handlerFor(false).handle(refused);

    expect(toast.warning).toHaveBeenCalledOnceWith(refused.detail, 'Not in your plan', 6000);
  });
});
