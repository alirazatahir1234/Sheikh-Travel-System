import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { of } from 'rxjs';
import { PlanCatalog, SubscriptionActionResult, TenantSubscription } from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { SubscriptionActionDialogComponent } from './subscription-action-dialog.component';

const VERSION = {
  id: 7, planName: 'Growth', version: 2, currencyCode: 'PKR',
  offerMonthly: true, offerQuarterly: true, offerYearly: false, minUnits: 5
};

function tenant(extra: Partial<TenantSubscription> = {}): TenantSubscription {
  return {
    tenantId: 3,
    tenantName: 'Preview Fleet',
    status: 'Active',
    rowVersion: 'AAAA',
    plan: { planVersionId: 7, planName: 'Growth', planVersion: 2, billingCycle: 'Monthly', licensedUnits: 10, currencyCode: 'PKR' },
    dates: { today: '2026-11-30', currentPeriodStart: '2026-11-01', currentPeriodEnd: '2026-11-30' },
    balance: { outstanding: 0, currencyCode: 'PKR' },
    ...extra
  } as unknown as TenantSubscription;
}

describe('SubscriptionActionDialogComponent: change plan', () => {
  let api: jasmine.SpyObj<SubscriptionApiService>;
  let fixture: ComponentFixture<SubscriptionActionDialogComponent>;

  const element = () => fixture.nativeElement as HTMLElement;
  const previewText = () => element().querySelector('.sgs-preview')!.textContent!.replace(/\s+/g, ' ').trim();
  const confirmButton = () => element().querySelectorAll<HTMLButtonElement>('.foot button')[1];

  /** Lets the 300 ms preview delay pass. */
  const settle = () => {
    tick(300);
    fixture.detectChanges();
  };

  const open = (company: TenantSubscription) => {
    fixture = TestBed.createComponent(SubscriptionActionDialogComponent);
    fixture.componentRef.setInput('kind', 'ChangePlan');
    fixture.componentRef.setInput('tenant', company);
    fixture.detectChanges();
    settle();
  };

  const edit = (change: Partial<Pick<SubscriptionActionDialogComponent, 'units' | 'note'>>) => {
    Object.assign(fixture.componentInstance, change);
    fixture.componentInstance.changed();
    settle();
  };

  beforeEach(() => {
    api = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getCatalog', 'preview', 'act']);
    api.getCatalog.and.returnValue(of({ plans: [{ isArchived: false, current: VERSION }] } as unknown as PlanCatalog));
    api.preview.and.returnValue(of({
      preview: { title: 'What happens', lines: [], notes: ['Worked out by the API'] }
    } as unknown as SubscriptionActionResult));
    TestBed.configureTestingModule({
      imports: [SubscriptionActionDialogComponent],
      providers: [{ provide: SubscriptionApiService, useValue: api }]
    });
  });

  it('does not ask the API about a change that changes nothing', fakeAsync(() => {
    open(tenant());
    edit({ note: 'Customer asked' });

    expect(api.preview).not.toHaveBeenCalled();
    expect(previewText()).toContain('This is the current plan, cycle and unit count.');
    expect(confirmButton().disabled).toBeTrue();
  }));

  it('previews once something differs, and stops again when it is put back', fakeAsync(() => {
    open(tenant());
    edit({ note: 'Customer asked', units: 12 });

    expect(api.preview).toHaveBeenCalledOnceWith(3, 'change-plan', { planVersionId: 7, billingCycle: 'Monthly', units: 12, immediately: true });
    expect(previewText()).toContain('Worked out by the API');
    expect(confirmButton().disabled).toBeFalse();

    api.preview.calls.reset();
    edit({ units: 10 });

    expect(api.preview).not.toHaveBeenCalled();
    expect(previewText()).toContain('This is the current plan, cycle and unit count.');
    expect(confirmButton().disabled).toBeTrue();
  }));

  it('still previews the current plan while a scheduled change is waiting, which it would replace', fakeAsync(() => {
    open(tenant({
      pendingChange: { planVersionId: 9, planName: 'Scale', planVersion: 1, billingCycle: 'Monthly', units: 20 }
    } as unknown as Partial<TenantSubscription>));
    edit({ note: 'Keep the current plan' });

    expect(api.preview).toHaveBeenCalled();
    expect(confirmButton().disabled).toBeFalse();
  }));
});
