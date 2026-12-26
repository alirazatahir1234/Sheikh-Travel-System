import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { PlanCatalog, PlanVertical } from '../../../core/subscription/subscription.models';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { PlanCatalogPage } from './plan-catalog.page';

const CATALOG = {
  publishedCount: 1,
  archivedCount: 0,
  plans: [
    {
      planCode: 'GROWTH',
      planName: 'Growth',
      isArchived: false,
      tenantCount: 1,
      olderVersions: [],
      current: {
        id: 1,
        planCode: 'GROWTH',
        planName: 'Growth',
        version: 1,
        status: 'Published',
        pricingModel: 'PerUnit',
        currencyCode: 'PKR',
        unitPriceMonthly: 1000,
        quarterlyDiscountPct: 0,
        yearlyDiscountPct: 10,
        offerMonthly: true,
        offerQuarterly: false,
        offerYearly: true,
        minUnits: 1,
        setupFee: 0,
        trialDays: 14,
        invoiceLeadDays: 7,
        paymentTermsDays: 14,
        graceDays: 7,
        restrictDays: 7,
        suspendedIngestDays: 30,
        retentionDays: 90,
        reminderDays: [-7, -3, 0],
        planGroup: 'Standard',
        limits: [],
        tenantCount: 1
      }
    }
  ],
  matrix: []
} as unknown as PlanCatalog;

const vertical = (code: string, included: string[], addOns: string[], parts: string[] = []): PlanVertical => ({
  code, displayName: code, description: `About ${code}`, sortOrder: 1,
  includedModuleCodes: included, addOnModuleCodes: addOns, requiredModuleCodes: [], includedVerticals: parts
});

const VERTICALS = [
  vertical('FLEET_TRACKING', ['DASHBOARD', 'GPS', 'FLEET'], ['CRM', 'AI']),
  vertical('RENTAL', ['DASHBOARD', 'FLEET', 'RENTAL', 'CRM'], ['GPS']),
  vertical('ENTERPRISE', ['DASHBOARD', 'GPS', 'RENTAL'], ['AI'], ['FLEET_TRACKING', 'RENTAL'])
];

describe('PlanCatalogPage: New plan modal', () => {
  let api: jasmine.SpyObj<SubscriptionApiService>;
  let auth: jasmine.SpyObj<AuthService>;
  let toast: jasmine.SpyObj<UiToastService>;
  let router: Router;
  let fixture: ComponentFixture<PlanCatalogPage>;

  beforeEach(() => {
    api = jasmine.createSpyObj<SubscriptionApiService>('SubscriptionApiService', ['getCatalog', 'createPlan', 'getPlanVerticals']);
    api.getCatalog.and.returnValue(of(CATALOG));
    api.createPlan.and.returnValue(of(42));
    api.getPlanVerticals.and.returnValue(of(VERTICALS));

    auth = jasmine.createSpyObj<AuthService>('AuthService', ['hasPermission']);
    auth.hasPermission.and.returnValue(true);

    toast = jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error']);

    TestBed.configureTestingModule({
      imports: [PlanCatalogPage],
      providers: [
        provideRouter([]),
        { provide: SubscriptionApiService, useValue: api },
        { provide: AuthService, useValue: auth },
        { provide: UiToastService, useValue: toast }
      ]
    });

    router = TestBed.inject(Router);
    spyOn(router, 'navigate').and.resolveTo(true);

    fixture = TestBed.createComponent(PlanCatalogPage);
    fixture.detectChanges();
  });

  it('renders an editable Code input and auto-fills it from Name until edited manually', () => {
    const component = fixture.componentInstance;
    component.openNew();
    fixture.detectChanges();

    const codeInput = fixture.nativeElement.querySelector('#sgs-new-code') as HTMLInputElement;
    expect(codeInput).toBeTruthy();
    expect(codeInput.disabled).toBeFalse();
    expect(codeInput.readOnly).toBeFalse();

    component.onNewNameChange('Rental System Only -Starter');
    expect(component.newCode).toBe('RENTAL_SYSTEM_ONLY_STARTER');

    component.onNewCodeChange('RENTAL_PRO');
    component.onNewNameChange('Rental System Only - Pro');
    expect(component.newCode).toBe('RENTAL_PRO');
  });

  it('submits the auto-generated code when only Name is typed', () => {
    const component = fixture.componentInstance;
    component.openNew();
    component.onNewNameChange('Rental System Only -Starter');
    component.createPlan();

    expect(api.createPlan).toHaveBeenCalledTimes(1);
    const [code, name] = api.createPlan.calls.mostRecent().args;
    expect(code).toBe('RENTAL_SYSTEM_ONLY_STARTER');
    expect(name).toBe('Rental System Only -Starter');
    expect(component.newError()).toBeNull();
    expect(router.navigate).toHaveBeenCalledWith(['/platform/plans/versions', 42]);
  });

  const draft = () => api.createPlan.calls.mostRecent().args[3];

  it('starts a rental plan with rental modules and offers GPS as an add-on', () => {
    const component = fixture.componentInstance;
    component.openNew();
    component.onNewNameChange('Rental Basic');
    component.onVerticalChange('RENTAL');
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('About RENTAL');

    component.createPlan();
    expect(draft().planGroup).toBe('RENTAL');
    expect(draft().modules).toEqual(['DASHBOARD', 'FLEET', 'RENTAL', 'CRM']);
    expect(draft().addOnModules).toEqual(['GPS']);
  });

  it('composes an Enterprise plan from the picked businesses and needs at least one', () => {
    const component = fixture.componentInstance;
    component.openNew();
    component.onNewNameChange('Group');
    component.onVerticalChange('ENTERPRISE');
    component.createPlan();
    expect(api.createPlan).not.toHaveBeenCalled();
    expect(component.newError()).toContain('at least one');

    // Real clicks: the backdrop's handler must not cancel them, or the box never ticks.
    fixture.detectChanges();
    const boxes = fixture.nativeElement.querySelectorAll('.sgs-dialog input[type="checkbox"]') as NodeListOf<HTMLInputElement>;
    expect(boxes.length).toBe(2);
    boxes.forEach(box => box.click());
    fixture.detectChanges();
    expect(Array.from(boxes).every(box => box.checked)).toBeTrue();
    component.createPlan();
    expect(draft().modules).toEqual(['DASHBOARD', 'GPS', 'FLEET', 'RENTAL', 'CRM']);
    // CRM and GPS are included already, so only AI is left to sell.
    expect(draft().addOnModules).toEqual(['AI']);
  });

  it('does not create a plan when the kinds of business could not be loaded, and can try again', () => {
    api.getPlanVerticals.and.returnValue(throwError(() => new Error('down')));
    const component = fixture.componentInstance;
    component.openNew();
    component.onNewNameChange('Rental Basic');
    component.createPlan();
    expect(api.createPlan).not.toHaveBeenCalled();
    expect(component.verticalsError()).toBeTruthy();

    api.getPlanVerticals.and.returnValue(of(VERTICALS));
    component.loadVerticals();
    component.createPlan();
    expect(api.createPlan).toHaveBeenCalledTimes(1);
  });
});
