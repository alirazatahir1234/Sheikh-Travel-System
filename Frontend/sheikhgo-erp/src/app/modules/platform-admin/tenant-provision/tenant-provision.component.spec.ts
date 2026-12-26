import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { Router } from '@angular/router';
import { Observable, Subject, of, throwError } from 'rxjs';
import { LookupService } from '../../../core/services/lookup.service';
import { PlatformService } from '../../../core/services/platform.service';
import { PublishedPlan } from '../../../core/models/platform.model';
import { UiSelectComponent } from '../../../shared/components/ui/select/ui-select.component';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { TenantProvisionComponent } from './tenant-provision.component';

/** Today's date as the form's date input expects it. Needed since the Start Date no longer defaults to today. */
function todayIso(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

const COUNTRIES = [
  { name: 'Pakistan', currencyCode: 'PKR', timeZone: 'Asia/Karachi' },
  { name: 'Qatar', currencyCode: 'QAR', timeZone: 'Asia/Qatar' },
  { name: 'United Arab Emirates', currencyCode: 'AED', timeZone: 'Asia/Dubai' },
  { name: 'United Kingdom', currencyCode: 'GBP', timeZone: 'Europe/London' }
];

function workingLookup(): Partial<LookupService> {
  return {
    getCountryNames: () => of(COUNTRIES.map(c => c.name)),
    getCountryCurrencies: () => of(new Map(COUNTRIES.map(c => [c.name, c.currencyCode] as [string, string]))),
    getCountryTimeZones: () => of(new Map(COUNTRIES.map(c => [c.name, c.timeZone] as [string, string]))),
    getCurrencyCodes: () => of(['AED', 'GBP', 'PKR', 'QAR', 'USD']),
    // Asia/Qatar is left out on purpose: a country's zone may be missing from the server's list.
    getTimezoneIds: () => of(['Asia/Karachi', 'Asia/Dubai', 'Europe/London', 'UTC'])
  };
}

function plan(planCode: string, planName: string, over: Partial<PublishedPlan> = {}): PublishedPlan {
  return {
    planCode, planName, currencyCode: 'PKR',
    unitPriceMonthly: 0, yearlyDiscountPct: 15, minUnits: 1, trialDays: 0,
    offerMonthly: true, offerYearly: true, invoiceLeadDays: 7,
    defaultModuleCodes: ['GPS', 'DASHBOARD', 'FLEET', 'ALERTS', 'ALERT_SOS', 'ALERT_POWER_CUT', 'ACCESS'],
    ...over
  };
}

/** The plans as the API seeds them: PKR only, with a minimum number of vehicles and a trial on two of them. */
function pkrPlans(): PublishedPlan[] {
  return [
    plan('STARTER', 'Starter', { unitPriceMonthly: 1_500, minUnits: 5, trialDays: 14 }),
    plan('PRO', 'Pro', { unitPriceMonthly: 2_500, minUnits: 10, trialDays: 14 }),
    plan('ENTERPRISE', 'Enterprise', { unitPriceMonthly: 5_500, minUnits: 30, trialDays: 0 })
  ];
}

function failingLookup(): Partial<LookupService> {
  const fail = <T>(): Observable<T> => throwError(() => new Error('lookup down'));
  return {
    getCountryNames: () => fail<string[]>(),
    getCountryCurrencies: () => fail<Map<string, string>>(),
    getCountryTimeZones: () => fail<Map<string, string>>(),
    getCurrencyCodes: () => fail<string[]>(),
    getTimezoneIds: () => fail<string[]>()
  };
}

describe('TenantProvisionComponent', () => {
  let fixture: ComponentFixture<TenantProvisionComponent>;
  let component: TenantProvisionComponent;
  let provisionTenant: jasmine.Spy;
  let checkSlug: jasmine.Spy;
  let navigate: jasmine.Spy;
  let toast: jasmine.SpyObj<UiToastService>;

  function setup(
    lookup: Partial<LookupService>,
    plans: Observable<PublishedPlan[]> = of(pkrPlans()),
    modules: { code: string; name: string }[] = []
  ): void {
    provisionTenant = jasmine.createSpy('provisionTenant')
      .and.returnValue(of({ tenantId: 1, adminInvitation: 'Sent' }));
    checkSlug = jasmine.createSpy('checkTenantSlugAvailability')
      .and.callFake((slug: string) => of({ slug, available: true }));
    navigate = jasmine.createSpy('navigate').and.returnValue(Promise.resolve(true));
    toast = jasmine.createSpyObj('UiToastService', ['error', 'success', 'warning']);
    TestBed.configureTestingModule({
      declarations: [TenantProvisionComponent],
      imports: [ReactiveFormsModule, MatCheckboxModule, MatSlideToggleModule, UiSelectComponent],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        {
          provide: PlatformService,
          useValue: {
            getModules: () => of(modules),
            provisionTenant,
            checkTenantSlugAvailability: checkSlug,
            getPublishedPlans: () => plans
          }
        },
        { provide: LookupService, useValue: lookup },
        { provide: Router, useValue: { navigate } },
        { provide: UiToastService, useValue: toast }
      ]
    });
    fixture = TestBed.createComponent(TenantProvisionComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  }

  function select(label: string): HTMLElement {
    const hosts = Array.from(fixture.nativeElement.querySelectorAll('ui-select')) as HTMLElement[];
    const host = hosts.find(h => h.querySelector('label > span')?.textContent?.trim().startsWith(label));
    if (!host) throw new Error(`no ui-select labelled ${label}`);
    return host;
  }

  function shown(label: string): string {
    return select(label).querySelector('button span.truncate')?.textContent?.trim() ?? '';
  }

  /** Opens the dropdown and clicks an option, the way a user does. */
  function pick(label: string, option: string): void {
    const host = select(label);
    (host.querySelector('button') as HTMLButtonElement).click();
    fixture.detectChanges();
    const item = (Array.from(host.querySelectorAll('ul button')) as HTMLButtonElement[])
      .find(b => b.textContent?.trim().startsWith(option));
    if (!item) throw new Error(`no option ${option} under ${label}`);
    item.click();
    fixture.detectChanges();
  }

  it('opens with Pakistan, its currency and its time zone', () => {
    setup(workingLookup());

    expect(shown('Country')).toBe('Pakistan');
    expect(shown('Currency')).toBe('PKR');
    expect(shown('Timezone')).toBe('Asia/Karachi');
  });

  it('changes the currency as soon as another country is picked', () => {
    setup(workingLookup());

    pick('Country', 'United Arab Emirates');
    expect(shown('Currency')).toBe('AED');
    expect(component.brandingGroup.get('currencyCode')?.value).toBe('AED');

    pick('Country', 'Pakistan');
    expect(shown('Currency')).toBe('PKR');
  });

  it('changes the time zone as soon as another country is picked', () => {
    setup(workingLookup());

    pick('Country', 'United Arab Emirates');
    expect(shown('Timezone')).toBe('Asia/Dubai');
    expect(component.brandingGroup.get('timeZone')?.value).toBe('Asia/Dubai');

    pick('Country', 'Pakistan');
    expect(shown('Timezone')).toBe('Asia/Karachi');
  });

  it('shows the time zone of a country even when the time zone list did not have it', () => {
    setup(workingLookup());

    pick('Country', 'Qatar');

    expect(shown('Timezone')).toBe('Asia/Qatar');
    expect(component.brandingGroup.get('timeZone')?.value).toBe('Asia/Qatar');
  });

  it('keeps a time zone chosen by hand until the country changes again', () => {
    setup(workingLookup());

    pick('Timezone', 'UTC');
    pick('Country', 'Pakistan');
    expect(shown('Timezone')).toBe('UTC');

    pick('Country', 'United Kingdom');
    expect(shown('Timezone')).toBe('Europe/London');
  });

  it('keeps a currency chosen by hand until the country changes again', () => {
    setup(workingLookup());

    pick('Currency', 'USD');
    pick('Country', 'Pakistan');
    expect(shown('Currency')).toBe('USD');

    pick('Country', 'Qatar');
    expect(shown('Currency')).toBe('QAR');
  });

  it('submits the picked country with its currency and time zone', () => {
    setup(workingLookup());
    component.profileGroup.patchValue({ name: 'Gulf Fleet', slug: 'gulf-fleet' });
    component.planGroup.patchValue({ subscriptionStartDate: todayIso() });
    component.adminGroup.patchValue({
      adminFullName: 'Test Admin', adminEmail: 'admin@example.com', adminPassword: 'not-a-real-secret'
    });

    pick('Country', 'United Arab Emirates');
    component.submit();

    expect(provisionTenant).toHaveBeenCalledTimes(1);
    const payload = provisionTenant.calls.mostRecent().args[0];
    expect(payload.country).toBe('United Arab Emirates');
    expect(payload.currencyCode).toBe('AED');
    expect(payload.timeZone).toBe('Asia/Dubai');
  });

  it('still follows the country when the lookup cannot be loaded', () => {
    setup(failingLookup());
    expect(shown('Country')).toBe('Pakistan');
    expect(shown('Currency')).toBe('PKR');

    pick('Country', 'United Kingdom');
    expect(shown('Currency')).toBe('GBP');
    expect(shown('Timezone')).toBe('Europe/London');
  });

  it('uses its own short list when an older API sends no time zones', () => {
    setup({ ...workingLookup(), getCountryTimeZones: () => of(new Map<string, string>()) });

    pick('Country', 'United Arab Emirates');

    expect(shown('Currency')).toBe('AED');
    expect(shown('Timezone')).toBe('Asia/Dubai');
  });

  it('marks every field that has to be filled in', () => {
    setup(workingLookup());
    component.adminGroup.get('adminAccess')?.setValue('password');
    fixture.detectChanges();
    const marked = (selector: string): boolean =>
      !!fixture.nativeElement.querySelector(`${selector} .req`);

    for (const id of ['tenant-name', 'tenant-slug', 'tenant-plan', 'subscription-start', 'limit-gps',
      'admin-name', 'admin-email', 'admin-password']) {
      expect(marked(`label[for="${id}"]`)).withContext(id).toBeTrue();
    }
    const sectionLabels = Array.from(fixture.nativeElement.querySelectorAll('.section-label')) as HTMLElement[];
    const products = sectionLabels.find(l => l.textContent?.includes('What is this company buying?'));
    expect(products?.querySelector('.req')).withContext('What is this company buying?').toBeTruthy();

    for (const id of ['admin-mobile', 'tenant-code', 'limit-users']) {
      expect(marked(`label[for="${id}"]`)).withContext(id).toBeFalse();
    }
  });

  describe('price', () => {
    const text = (selector: string): string =>
      (fixture.nativeElement.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();

    function setLicensedDevices(count: number): void {
      component.planGroup.get('maxGpsDevices')?.setValue(count);
      fixture.detectChanges();
    }

    function useCycle(cycle: 'Monthly' | 'Yearly'): void {
      component.planGroup.get('billingCycle')?.setValue(cycle);
      fixture.detectChanges();
    }

    it('bills a new company once a year by default (SG-47)', () => {
      setup(workingLookup());

      expect(component.planGroup.get('billingCycle')?.value).toBe('Yearly');
      expect(component.billingCycleOptions).toEqual(['Yearly', 'Monthly']);
      // First plan in the list (STARTER): 5 vehicles × 1,500 × 12, less 15% yearly discount.
      expect(text('.price-summary__total')).toBe('Rs. 76,500 / year');
      expect(text('.price-summary')).toContain('Paid once for 12 months (15% off the monthly price)');
    });

    it('charges a plan\'s own yearly price exactly when priceYearly is set', () => {
      setup(workingLookup(), of([plan('STARTER', 'Starter', { unitPriceMonthly: 1_500, priceYearly: 17_000, minUnits: 1 })]));
      setLicensedDevices(1);

      expect(text('.price-summary__total')).toBe('Rs. 17,000 / year');
      expect(text('.price-summary')).toContain('Monthly equivalent for reports: Rs. 1,416.67');
      expect(text('.price-summary')).not.toContain('% off');
    });

    it('offers only the cycles the plan offers', () => {
      setup(workingLookup(), of([plan('ENTERPRISE', 'Enterprise', { unitPriceMonthly: 5_500, minUnits: 30, offerMonthly: false, offerYearly: true })]));

      expect(component.billingCycleOptions).toEqual(['Yearly']);
    });

    it('is the published plan price for the plan minimum when fewer devices are licensed', () => {
      setup(workingLookup());
      // Select ENTERPRISE (3rd plan) which has minUnits 30
      component.onPlanChange('ENTERPRISE');
      fixture.detectChanges();
      useCycle('Monthly');

      expect(text('.price-summary')).toContain('Rs. 5,500 × 30 vehicles / mo');
      expect(text('.price-summary')).toContain('(plan minimum;');
      expect(text('.price-summary__total')).toBe('Rs. 165,000 / month');
      expect(text('.price-summary')).toContain('Invoice currency: PKR');
    });

    it('follows the licensed devices once they pass the plan minimum', () => {
      setup(workingLookup());
      component.onPlanChange('ENTERPRISE');
      fixture.detectChanges();
      useCycle('Monthly');

      setLicensedDevices(40);

      expect(text('.price-summary__total')).toBe('Rs. 220,000 / month');
      expect(text('.price-summary')).not.toContain('plan minimum');
    });

    it('says whether the plan starts with a trial', () => {
      setup(workingLookup());
      // First plan (STARTER) has 14-day trial
      expect(text('#subscription-end-hint')).toContain('14-day trial');

      component.onPlanChange('ENTERPRISE');
      fixture.detectChanges();

      expect(text('#subscription-end-hint')).toContain('no trial');
    });

    it('shows the currency the plan is published in, whatever the country', () => {
      setup(workingLookup());

      pick('Country', 'United Arab Emirates');

      expect(text('.price-summary')).toContain('Invoice currency: PKR');
    });

    it('shows a plan published in another currency in that currency', () => {
      setup(workingLookup(), of([plan('ENTERPRISE', 'Enterprise', { currencyCode: 'USD', unitPriceMonthly: 20, minUnits: 30 })]));
      useCycle('Monthly');

      expect(text('.price-summary')).toContain('Invoice currency: USD');
      expect(text('.price-summary__total')).toBe('USD 600.00 / month');
    });

    it('shows no numbers when the published plans cannot be loaded', () => {
      setup(workingLookup(), throwError(() => new Error('no access to plans')));

      expect(text('.price-summary')).toContain('could not be loaded');
      expect(text('.price-summary')).not.toMatch(/\d/);
    });

    it('disables Create when plans fail to load', () => {
      setup(workingLookup(), throwError(() => new Error('no access to plans')));

      expect(component.plansLoadFailed).toBeTrue();
      const btn = fixture.nativeElement.querySelector('button[color="primary"][disabled]');
      expect(btn).toBeTruthy();
    });
  });

  describe('security', () => {
    function fillRequired(): void {
      component.profileGroup.patchValue({ name: 'Acme Fleet', slug: 'acme-fleet' });
      component.planGroup.patchValue({ subscriptionStartDate: todayIso() });
      component.adminGroup.patchValue({
        adminFullName: 'Jane Admin', adminEmail: 'jane@acme.example', adminPassword: 'password123'
      });
    }

    it('does not offer audit logging as a choice and always sends it on', () => {
      setup(workingLookup());
      const audit = fixture.nativeElement.querySelector('#audit-always-on') as HTMLElement;

      expect(audit.querySelector('mat-slide-toggle')).toBeNull();
      expect(audit.textContent).toContain('Always on');

      fillRequired();
      component.submit();
      expect(provisionTenant.calls.mostRecent().args[0].isAuditLoggingEnabled).toBeTrue();
    });

    it('hides MFA from the UI and never sends it on', () => {
      setup(workingLookup());

      // Row removed from the template until multi-factor sign-in actually ships.
      expect(fixture.nativeElement.querySelector('[formControlName="isMfaRequired"]')).toBeNull();
      expect(fixture.nativeElement.querySelector('#mfa-unavailable')).toBeNull();
      // Control stays in the group as a disabled false so the payload is deterministic.
      expect(component.securityGroup.get('isMfaRequired')?.disabled).toBeTrue();

      fillRequired();
      component.submit();
      expect(provisionTenant.calls.mostRecent().args[0].isMfaRequired).toBeFalse();
    });

    it('labels the tax number for any country', () => {
      setup(workingLookup());

      expect(fixture.nativeElement.querySelector('label[for="billing-trn"]')?.textContent)
        .toContain('Tax Registration No.');
    });

    it('generates the password from the browser\'s secure random source', () => {
      setup(workingLookup());
      const secure = spyOn(crypto, 'getRandomValues').and.callThrough();
      const insecure = spyOn(Math, 'random').and.callThrough();

      component.generatePassword();

      const password = component.adminGroup.get('adminPassword')?.value as string;
      expect(password).toMatch(/^[A-HJ-NP-Za-km-z2-9!@#$%]{12}$/);
      expect(secure).toHaveBeenCalled();
      expect(insecure).not.toHaveBeenCalled();
    });
  });

  describe('administrator access', () => {
    function fillRequired(): void {
      component.profileGroup.patchValue({ name: 'Acme Fleet', slug: 'acme-fleet' });
      component.planGroup.patchValue({ subscriptionStartDate: todayIso() });
      component.adminGroup.patchValue({ adminFullName: 'Jane Admin', adminEmail: 'jane@acme.example' });
    }

    function choose(access: 'invitation' | 'password'): void {
      const radio = fixture.nativeElement.querySelector(`input[type="radio"][value="${access}"]`) as HTMLInputElement;
      radio.click();
      fixture.detectChanges();
    }

    const passwordField = (): HTMLElement | null => fixture.nativeElement.querySelector('#admin-password');

    it('invites the administrator by email unless a password is asked for', () => {
      setup(workingLookup());

      expect(passwordField()).toBeNull();

      fillRequired();
      component.submit();

      const payload = provisionTenant.calls.mostRecent().args[0];
      expect(payload.sendAdminInvitation).toBeTrue();
      expect(payload.adminPassword).toBeUndefined();
      expect(toast.success.calls.mostRecent().args[0]).toContain('jane@acme.example has been emailed a link');
      expect(navigate).toHaveBeenCalledWith(['/platform/tenants']);
    });

    it('asks for a password only when a temporary password is chosen', () => {
      setup(workingLookup());
      fillRequired();

      choose('password');
      expect(passwordField()).not.toBeNull();
      expect(component.form.valid).toBeFalse();

      component.adminGroup.get('adminPassword')?.setValue('password123');
      component.submit();

      const payload = provisionTenant.calls.mostRecent().args[0];
      expect(payload.sendAdminInvitation).toBeFalse();
      expect(payload.adminPassword).toBe('password123');
    });

    it('forgets a typed password when the choice goes back to the invitation', () => {
      setup(workingLookup());
      fillRequired();
      choose('password');
      component.adminGroup.get('adminPassword')?.setValue('password123');

      choose('invitation');
      component.submit();

      expect(provisionTenant.calls.mostRecent().args[0].adminPassword).toBeUndefined();
      choose('password');
      expect((passwordField() as HTMLInputElement).value).toBe('');
    });

    it('warns and opens the company when the invitation email was not sent', () => {
      setup(workingLookup());
      provisionTenant.and.returnValue(of({ tenantId: 77, adminInvitation: 'Failed' }));
      fillRequired();

      component.submit();

      expect(toast.success).not.toHaveBeenCalled();
      expect(toast.warning.calls.mostRecent().args[0]).toContain('could not be sent');
      expect(navigate).toHaveBeenCalledWith(['/platform/tenants', 77]);
    });
  });

  describe('fleet alerts', () => {
    const MODULES = [
      { code: 'GPS', name: 'GPS Tracking' },
      { code: 'FINANCE', name: 'Finance' },
      { code: 'ALERTS', name: 'Fleet Alerts' },
      { code: 'ALERT_SOS', name: 'SOS' },
      { code: 'ALERT_POWER_CUT', name: 'Power Cut' },
      { code: 'ALERT_GPS_LOST', name: 'GPS Lost' }
    ];

    const names = (selector: string): string[] =>
      (Array.from(fixture.nativeElement.querySelectorAll(selector)) as HTMLElement[])
        .map(el => el.querySelector('span')?.textContent?.trim() ?? '');
    const selected = (): string[] => component.planGroup.get('moduleCodes')?.value as string[];
    const parent = (): HTMLButtonElement => fixture.nativeElement.querySelector('.alert-group__parent');
    const customize = (): HTMLButtonElement => fixture.nativeElement.querySelector('.alert-group__customize');
    const alertType = (name: string): HTMLButtonElement =>
      (Array.from(fixture.nativeElement.querySelectorAll('#alert-types .module-card')) as HTMLButtonElement[])
        .find(b => b.textContent?.includes(name)) as HTMLButtonElement;

    function click(button: HTMLButtonElement): void {
      button.click();
      fixture.detectChanges();
    }

    beforeEach(() => setup(workingLookup(), of(pkrPlans()), MODULES));

    it('shows the alert types as one group, folded, apart from the other modules', () => {
      expect(names('.module-cards:not(.alert-group__types) > .module-card')).toEqual(['Finance']);
      expect(parent().textContent).toContain('Fleet Alerts');
      expect(fixture.nativeElement.querySelector('#alert-types')).toBeNull();
      // The plan's default alert types that this company can have: SOS and Power Cut, not the premium one.
      expect(fixture.nativeElement.querySelector('.alert-group__count').textContent).toContain('2 of 3 alert types on');
    });

    it('lets alert types be picked one by one after Customize', () => {
      click(customize());
      expect(customize().getAttribute('aria-expanded')).toBe('true');

      click(alertType('GPS Lost'));
      expect(selected()).toContain('ALERT_GPS_LOST');

      click(alertType('SOS'));
      expect(selected()).not.toContain('ALERT_SOS');
      expect(selected()).toContain('ALERTS');
    });

    it('takes every alert type off and locks them when Fleet Alerts is switched off', () => {
      click(customize());
      click(alertType('GPS Lost'));

      click(parent());

      expect(selected().filter(code => code.startsWith('ALERT'))).toEqual([]);
      expect(alertType('SOS').disabled).toBeTrue();
      expect(alertType('SOS').getAttribute('title')).toBe('Enable Fleet Alerts first');
      click(alertType('SOS'));
      expect(selected()).not.toContain('ALERT_SOS');
      expect(fixture.nativeElement.querySelector('.alert-group__count').textContent).toContain('All alert types off');
    });

    it('brings back the plan\'s alert types when Fleet Alerts is switched on again', () => {
      click(parent());
      click(parent());

      expect(selected()).toContain('ALERTS');
      expect(selected()).toContain('ALERT_SOS');
      expect(selected()).toContain('ALERT_POWER_CUT');
      expect(selected()).not.toContain('ALERT_GPS_LOST');
    });

    it('counts Fleet Alerts as one module in the summary', () => {
      const before = component.activeModuleCount;

      click(parent());

      expect(component.activeModuleCount).toBe(before - 1);
      expect(component.selectedAlertTypeCount).toBe(0);
    });
  });

  describe('products', () => {
    const TRAVEL_MODULES = ['DASHBOARD', 'ACCESS', 'TRAVEL_AGENCY'];

    /** The plans as the API sends them once the products are sold on their own; TravelNexus Pro has no price for Cargo. */
    function productPlans(): PublishedPlan[] {
      const cargoNextTo = [{ moduleCode: 'CARGO_CLEARANCE', priceMonthly: 8_000, priceIsPlaceholder: true }];
      return [
        ...pkrPlans().map(p => ({
          ...p, addOnPrices: [{ moduleCode: 'TRAVEL_AGENCY', priceMonthly: 6_000, priceIsPlaceholder: true }, ...cargoNextTo]
        })),
        plan('TRAVEL_STARTER', 'TravelNexus Starter', {
          pricingModel: 'Flat', unitPriceMonthly: 8_000, priceYearly: 80_000, yearlyDiscountPct: 0, trialDays: 14,
          defaultModuleCodes: TRAVEL_MODULES, priceIsPlaceholder: true, addOnPrices: cargoNextTo
        }),
        plan('TRAVEL_PRO', 'TravelNexus Pro', {
          pricingModel: 'Flat', unitPriceMonthly: 20_000, defaultModuleCodes: TRAVEL_MODULES, priceIsPlaceholder: true
        }),
        plan('CARGO_STARTER', 'Cargo Starter', {
          pricingModel: 'Flat', unitPriceMonthly: 10_000, priceYearly: 100_000,
          defaultModuleCodes: ['DASHBOARD', 'ACCESS', 'CARGO_CLEARANCE'], priceIsPlaceholder: true
        })
      ];
    }

    const text = (selector: string): string =>
      (fixture.nativeElement.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
    const card = (code: string): HTMLButtonElement => fixture.nativeElement.querySelector(`[data-product="${code}"]`);
    const planNames = (): string[] =>
      (Array.from(fixture.nativeElement.querySelectorAll('#tenant-plan option:not([disabled])')) as HTMLOptionElement[])
        .map(o => o.textContent?.trim() ?? '');
    const modules = (): string[] => component.planGroup.get('moduleCodes')?.value as string[];
    const exists = (selector: string): boolean => !!fixture.nativeElement.querySelector(selector);

    function click(code: string): void {
      card(code).click();
      fixture.detectChanges();
    }

    function submit(): Record<string, unknown> {
      component.profileGroup.patchValue({ name: 'Nexus Travels', slug: 'nexus-travels' });
      component.planGroup.patchValue({ subscriptionStartDate: todayIso() });
      component.adminGroup.patchValue({ adminFullName: 'Jane Admin', adminEmail: 'jane@nexus.example' });
      fixture.detectChanges();
      component.submit();
      expect(provisionTenant).toHaveBeenCalledTimes(1);
      return provisionTenant.calls.mostRecent().args[0];
    }

    beforeEach(() => setup(workingLookup(), of(productPlans())));

    it('starts with GPS & Fleet and offers its plans only', () => {
      expect(card('GPS').getAttribute('aria-checked')).toBe('true');
      expect(card('TRAVEL_AGENCY').getAttribute('aria-checked')).toBe('false');
      expect(planNames()).toEqual(['Starter', 'Pro', 'Enterprise']);
      expect(modules()).toContain('GPS');
      expect(modules()).not.toContain('TRAVEL_AGENCY');
      expect(modules()).not.toContain('CARGO_CLEARANCE');
    });

    it('sells TravelNexus alone: its plans, its flat price, no GPS module and nothing about vehicles', () => {
      click('TRAVEL_AGENCY');
      click('GPS');

      expect(planNames()).toEqual(['TravelNexus Starter', 'TravelNexus Pro']);
      expect([...modules()].sort()).toEqual([...TRAVEL_MODULES].sort());
      expect(text('.price-summary__total')).toBe('Rs. 80,000 / year');
      expect(text('.price-summary')).not.toContain('vehicle');
      expect(text('.dummy-chip')).toBe('Dummy price, not agreed yet');
      for (const hidden of ['#limit-gps', '#limit-vehicles', '#limit-drivers', '.alert-group', '.module-cards']) {
        expect(exists(hidden)).withContext(hidden).toBeFalse();
      }
      expect(exists('#limit-users')).toBeTrue();
    });

    it('creates a TravelNexus company without a single GPS value', () => {
      click('TRAVEL_AGENCY');
      click('GPS');

      const payload = submit();

      expect(payload['planCode']).toBe('TRAVEL_STARTER');
      expect((payload['moduleCodes'] as string[]).filter(c => /GPS|FLEET|ALERT|CARGO/.test(c))).toEqual([]);
      for (const key of ['maxGpsDevices', 'maxVehicles', 'maxDrivers', 'gpsProviderName']) {
        expect(payload[key]).withContext(key).toBeUndefined();
      }
    });

    it('sells Cargo alone', () => {
      click('CARGO_CLEARANCE');
      click('GPS');

      expect(planNames()).toEqual(['Cargo Starter']);
      expect([...modules()].sort()).toEqual(['ACCESS', 'CARGO_CLEARANCE', 'DASHBOARD']);
      expect(text('.price-summary__total')).toBe('Rs. 100,000 / year');
      // The plan has its own user limit, so an empty field is not "Unlimited".
      const users: HTMLInputElement = fixture.nativeElement.querySelector('#limit-users');
      expect(users.placeholder).toBe('Plan limit');
      expect(component.summaryUserQuota).toBe('Plan limit');
    });

    it('adds a second product to the plan for its own price', () => {
      click('TRAVEL_AGENCY');

      // Starter: 5 vehicles × 1,500 × 12 less 15% = 76,500; TravelNexus: 6,000 × 12 less 15% = 61,200.
      expect(planNames()).toEqual(['Starter', 'Pro', 'Enterprise']);
      expect(modules()).toContain('TRAVEL_AGENCY');
      expect(text('.price-summary__lines')).toBe('StarterRs. 76,500+ TravelNexusRs. 61,200');
      expect(text('.price-summary__total')).toBe('Rs. 137,700 / year');
      expect(exists('.dummy-chip')).toBeTrue();
    });

    it('does not offer a plan that has no price for the second product', () => {
      click('TRAVEL_AGENCY');
      click('GPS');
      click('CARGO_CLEARANCE');

      expect(planNames()).toEqual(['TravelNexus Starter']);
    });

    it('asks for at least one product before the company can be created', () => {
      component.profileGroup.patchValue({ name: 'Nexus Travels', slug: 'nexus-travels' });
      component.adminGroup.patchValue({ adminFullName: 'Jane Admin', adminEmail: 'jane@nexus.example' });
      click('GPS');
      component.submit();

      expect(fixture.nativeElement.textContent).toContain('Choose at least one product.');
      expect(planNames()).toEqual([]);
      expect(provisionTenant).not.toHaveBeenCalled();
    });

    it('brings the device count back when GPS is chosen again', () => {
      click('GPS');
      click('GPS');

      expect(component.planGroup.get('maxGpsDevices')?.enabled).toBeTrue();
      expect(planNames()).toEqual(['Starter', 'Pro', 'Enterprise']);
      expect(modules()).toContain('ALERT_SOS');
      expect(submit()['maxGpsDevices']).toBe(1);
    });
  });

  describe('company record', () => {
    function fillRequired(): void {
      component.profileGroup.patchValue({ name: 'Gulf Fleet', slug: 'gulf-fleet' });
      component.planGroup.patchValue({ subscriptionStartDate: todayIso() });
      component.adminGroup.patchValue({ adminFullName: 'Test Admin', adminEmail: 'admin@example.com' });
    }

    it('sends the legal name, trade licence, phone and internal notes, trimmed', () => {
      setup(workingLookup());
      fillRequired();
      component.profileGroup.patchValue({
        legalName: '  Gulf Fleet (Pvt) Ltd ',
        tradeLicenseNumber: ' TL-2291 ',
        internalNotes: '  Referred by a partner.  '
      });
      component.brandingGroup.patchValue({ companyPhone: ' 923001234567 ' });

      component.submit();

      const payload = provisionTenant.calls.mostRecent().args[0];
      expect(payload.legalName).toBe('Gulf Fleet (Pvt) Ltd');
      expect(payload.tradeLicenseNumber).toBe('TL-2291');
      expect(payload.companyPhone).toBe('923001234567');
      expect(payload.internalNotes).toBe('Referred by a partner.');
    });

    it('sends planCode from the selected published plan', () => {
      setup(workingLookup());
      fillRequired();
      component.onPlanChange('PRO');
      fixture.detectChanges();

      component.submit();

      const payload = provisionTenant.calls.mostRecent().args[0];
      expect(payload.planCode).toBe('PRO');
      expect(payload.planName).toBe('Pro');
    });

    it('leaves the record out when nothing was typed, and asks for none of it', () => {
      setup(workingLookup());
      fillRequired();

      component.submit();

      const payload = provisionTenant.calls.mostRecent().args[0];
      for (const key of ['legalName', 'tradeLicenseNumber', 'companyPhone', 'internalNotes']) {
        expect(payload[key]).withContext(key).toBeUndefined();
      }
      for (const id of ['tenant-legal-name', 'tenant-trade-license', 'tenant-company-phone', 'tenant-internal-notes']) {
        expect(fixture.nativeElement.querySelector(`#${id}`)).withContext(id).toBeTruthy();
        expect(fixture.nativeElement.querySelector(`label[for="${id}"] .req`)).withContext(id).toBeNull();
      }
    });

    it('says who can read the internal notes', () => {
      setup(workingLookup());

      const field = (fixture.nativeElement.querySelector('#tenant-internal-notes') as HTMLElement).closest('.profile-field');
      expect(field?.textContent).toContain('platform staff only');
      expect(field?.textContent).toContain('The company never sees these notes.');
    });

    // The company's own Settings page takes digits only; any other shape would stop it saving.
    for (const phone of ['+923001234567', '0300 1234567', '0300-1234567', '12345', '123456789012345678901']) {
      it(`does not accept "${phone}" as the company phone`, () => {
        setup(workingLookup());
        fillRequired();
        component.brandingGroup.patchValue({ companyPhone: phone });

        component.submit();
        fixture.detectChanges();

        expect(provisionTenant).not.toHaveBeenCalled();
        expect(fixture.nativeElement.querySelector('#company-phone-error')?.textContent)
          .toContain('7 to 20 digits');
      });
    }
  });

  describe('start date', () => {
    function fillRequired(): void {
      component.profileGroup.patchValue({ name: 'Gulf Fleet', slug: 'gulf-fleet' });
      component.planGroup.patchValue({ subscriptionStartDate: todayIso() });
      component.adminGroup.patchValue({ adminFullName: 'Test Admin', adminEmail: 'admin@example.com' });
    }

    it('defaults the start date to empty and marks the form invalid until the admin picks one', () => {
      setup(workingLookup());

      expect(component.planGroup.get('subscriptionStartDate')!.value).toBeNull();
      expect(component.form.valid).toBeFalse();
    });

    it('sends the picked subscriptionStartDate and no end date in the payload', () => {
      setup(workingLookup());
      fillRequired();

      component.submit();

      const payload = provisionTenant.calls.mostRecent().args[0];
      expect(payload.subscriptionStartDate).toBe(todayIso());
      expect(payload.subscriptionEndDate).toBeUndefined();
    });

    it('constrains the date picker to the last 31 days', () => {
      setup(workingLookup());
      const min = component.minStartDate;
      const max = component.maxStartDate;

      // Max should be today
      const today = new Date();
      const yyyy = today.getFullYear();
      const mm = String(today.getMonth() + 1).padStart(2, '0');
      const dd = String(today.getDate()).padStart(2, '0');
      expect(max).toBe(`${yyyy}-${mm}-${dd}`);

      // Min should be 31 days ago
      const ago = new Date(Date.now() - 31 * 86_400_000);
      const my = ago.getFullYear();
      const mn = String(ago.getMonth() + 1).padStart(2, '0');
      const md = String(ago.getDate()).padStart(2, '0');
      expect(min).toBe(`${my}-${mn}-${md}`);
    });

    it('shows the computed period end read-only', () => {
      setup(workingLookup());
      const endInput = fixture.nativeElement.querySelector('#subscription-end') as HTMLInputElement;

      expect(endInput).toBeTruthy();
      expect(endInput.readOnly).toBeTrue();
    });
  });

  describe('slug availability', () => {
    const slugControl = () => component.profileGroup.get('slug')!;
    const text = (selector: string): string =>
      (fixture.nativeElement.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();

    function typeSlug(slug: string): void {
      slugControl().setValue(slug);
      slugControl().markAsDirty();
      fixture.detectChanges();
    }

    function settle(): void {
      tick(400);
      fixture.detectChanges();
    }

    function fillRest(): void {
      component.profileGroup.patchValue({ name: 'Gulf Fleet' }, { emitEvent: false });
      component.planGroup.patchValue({ subscriptionStartDate: todayIso() });
      component.adminGroup.patchValue({ adminFullName: 'Test Admin', adminEmail: 'admin@example.com' });
    }

    it('says a free slug is available, a moment after the typing stops', fakeAsync(() => {
      setup(workingLookup());

      typeSlug('gulf-fleet');
      expect(checkSlug).not.toHaveBeenCalled();
      expect(text('#slug-status')).toBe('Checking availability…');

      settle();

      expect(checkSlug).toHaveBeenCalledOnceWith('gulf-fleet');
      expect(text('#slug-status')).toContain('Available');
      expect(slugControl().valid).toBeTrue();
    }));

    it('asks once for the slug the typing ended on, not for every keystroke', fakeAsync(() => {
      setup(workingLookup());

      typeSlug('g');
      tick(100);
      typeSlug('gu');
      tick(100);
      typeSlug('gulf');
      settle();

      expect(checkSlug).toHaveBeenCalledOnceWith('gulf');
    }));

    it('refuses a slug another company has, and does not create the company', fakeAsync(() => {
      setup(workingLookup());
      checkSlug.and.callFake((slug: string) => of({ slug, available: false }));
      fillRest();

      typeSlug('gulf-fleet');
      settle();

      expect(slugControl().hasError('taken')).toBeTrue();
      expect(text('#slug-taken')).toContain('Already taken by another company');
      expect(text('#slug-status')).toBe('');

      component.submit();
      expect(provisionTenant).not.toHaveBeenCalled();
    }));

    it('accepts the slug again once it is changed to a free one', fakeAsync(() => {
      setup(workingLookup());
      checkSlug.and.callFake((slug: string) => of({ slug, available: slug !== 'gulf-fleet' }));
      fillRest();
      typeSlug('gulf-fleet');
      settle();
      expect(slugControl().hasError('taken')).toBeTrue();

      typeSlug('gulf-fleet-2');
      expect(slugControl().hasError('taken')).toBeFalse();
      settle();

      expect(text('#slug-status')).toContain('Available');
      component.submit();
      expect(provisionTenant.calls.mostRecent().args[0].slug).toBe('gulf-fleet-2');
    }));

    it('checks a slug again when the user comes back to one that was taken', fakeAsync(() => {
      setup(workingLookup());
      checkSlug.and.callFake((slug: string) => of({ slug, available: slug !== 'gulf-fleet' }));
      typeSlug('gulf-fleet');
      settle();
      typeSlug('gulf-fleet-2');
      settle();

      typeSlug('gulf-fleet');
      settle();

      expect(slugControl().hasError('taken')).toBeTrue();
      expect(text('#slug-status')).toBe('');
    }));

    it('ignores an answer about a slug that is no longer in the field', fakeAsync(() => {
      setup(workingLookup());
      const answers: Subject<{ slug: string; available: boolean }>[] = [];
      checkSlug.and.callFake(() => {
        const answer = new Subject<{ slug: string; available: boolean }>();
        answers.push(answer);
        return answer;
      });

      typeSlug('gulf-fleet');
      settle();
      // Changed without telling the form's listeners, as the name field does when it fills the slug in.
      slugControl().setValue('other-co', { emitEvent: false });
      answers[0].next({ slug: 'gulf-fleet', available: false });
      fixture.detectChanges();

      expect(slugControl().hasError('taken')).toBeFalse();
      expect(text('#slug-taken')).toBe('');
    }));

    it('does not hold the form up when the check cannot be made', fakeAsync(() => {
      setup(workingLookup());
      checkSlug.and.returnValue(throwError(() => new Error('offline')));
      fillRest();

      typeSlug('gulf-fleet');
      settle();

      expect(text('#slug-status')).toContain('Availability could not be checked');
      expect(slugControl().valid).toBeTrue();
      component.submit();
      expect(provisionTenant).toHaveBeenCalledTimes(1);
    }));

    it('keeps checking after a check that failed', fakeAsync(() => {
      setup(workingLookup());
      checkSlug.and.returnValue(throwError(() => new Error('offline')));
      typeSlug('gulf-fleet');
      settle();

      checkSlug.and.callFake((slug: string) => of({ slug, available: true }));
      typeSlug('gulf-fleet-2');
      settle();

      expect(text('#slug-status')).toContain('Available');
    }));

    for (const slug of ['Gulf Fleet!', 'GulfFleet', ' gulf-fleet', '']) {
      it(`does not ask about "${slug}", which the field itself rejects`, fakeAsync(() => {
        setup(workingLookup());

        typeSlug(slug);
        settle();

        expect(checkSlug).not.toHaveBeenCalled();
        expect(text('#slug-status')).toBe('');
        expect(slugControl().valid).toBeFalse();
      }));
    }

    it('checks the slug that the company name filled in', fakeAsync(() => {
      setup(workingLookup());
      checkSlug.and.callFake((slug: string) => of({ slug, available: false }));

      component.profileGroup.get('name')!.setValue('Gulf Fleet LLC');
      settle();

      expect(slugControl().value).toBe('gulf-fleet-llc');
      expect(checkSlug).toHaveBeenCalledOnceWith('gulf-fleet-llc');
      expect(text('#slug-taken')).toContain('Already taken by another company');
    }));
  });

  describe('conflict error handling', () => {
    function fillAllRequired(): void {
      component.profileGroup.patchValue({ name: 'Gulf Fleet', slug: 'gulf-fleet' });
      component.planGroup.patchValue({ subscriptionStartDate: todayIso() });
      component.adminGroup.patchValue({ adminFullName: 'Test Admin', adminEmail: 'admin@example.com' });
    }

    it('marks the slug field when the server returns tenant_slug_taken', fakeAsync(() => {
      setup(workingLookup());
      provisionTenant.and.returnValue(throwError(() => ({
        error: { code: 'tenant_slug_taken', message: 'Tenant slug already exists.' }
      })));
      fillAllRequired();

      component.submit();
      tick();
      fixture.detectChanges();

      expect(component.profileGroup.get('slug')!.hasError('taken')).toBeTrue();
    }));

    it('marks the email field when the server returns admin_email_taken', fakeAsync(() => {
      setup(workingLookup());
      provisionTenant.and.returnValue(throwError(() => ({
        error: { code: 'admin_email_taken', message: 'This email address is already in use.' }
      })));
      fillAllRequired();

      component.submit();
      tick();
      fixture.detectChanges();

      expect(component.adminGroup.get('adminEmail')!.hasError('takenEmail')).toBeTrue();
    }));

    it('shows a toast for other errors', fakeAsync(() => {
      setup(workingLookup());
      provisionTenant.and.returnValue(throwError(() => ({
        error: { message: 'Something went wrong' }
      })));
      fillAllRequired();

      component.submit();
      tick();
      fixture.detectChanges();

      expect(toast.error).toHaveBeenCalled();
    }));
  });

  describe('Phase 1 refactor', () => {
    it('A1: Licensed GPS Devices and Billed Vehicles track independently', () => {
      setup(workingLookup());
      component.planGroup.patchValue({ planName: 'ENTERPRISE', maxGpsDevices: 3 });

      expect(component.licensedDevices).toBe(3);
      expect(component.quote?.billedUnits).toBe(30);
    });

    it('A2: yearly discount line expands into list / discount / final', () => {
      setup(workingLookup());
      component.planGroup.patchValue({
        planName: 'ENTERPRISE', billingCycle: 'Yearly', maxGpsDevices: 30
      });

      const quote = component.quote!;
      // 5500 × 12 × 30 = 1,980,000 list; 15% discount = 297,000; net 1,683,000.
      expect(quote.yearly).toBe(1_683_000);
      expect(component.summaryYearlyList).toBe(1_980_000);
      expect(quote.yearlyDiscountPct).toBe(15);
    });

    it('A3: tenant profile ticks once Name and Slug are valid, even while slug is checking', () => {
      setup(workingLookup());
      component.profileGroup.patchValue({ name: 'Acme', slug: 'acme' });

      const profileItem = component.checklistItems.find(i => i.label === 'Tenant profile defined');
      expect(profileItem?.done).toBeTrue();
    });

    it('A4: activeModuleCount tracks the moduleCodes array exactly', () => {
      setup(workingLookup());
      const initial = component.activeModuleCount;

      component.planGroup.get('moduleCodes')!.setValue(['DASHBOARD', 'FLEET', 'GPS']);
      expect(component.activeModuleCount).toBe(3);

      component.planGroup.get('moduleCodes')!.setValue([]);
      expect(component.activeModuleCount).toBe(0);
      expect(initial).toBeGreaterThan(0);
    });

    it('A5: MFA toggle is not rendered in the Security card', () => {
      setup(workingLookup());

      const mfa = fixture.nativeElement.querySelector('[formControlName="isMfaRequired"]');
      expect(mfa).toBeNull();
    });

    it('A5: payload still carries isMfaRequired:false even with the row hidden', fakeAsync(() => {
      setup(workingLookup());
      component.profileGroup.patchValue({ name: 'Acme', slug: 'acme' });
      component.planGroup.patchValue({ subscriptionStartDate: todayIso() });
      component.adminGroup.patchValue({ adminFullName: 'Jane', adminEmail: 'jane@acme.example' });

      component.submit();
      tick();

      const payload = provisionTenant.calls.mostRecent().args[0];
      expect(payload.isMfaRequired).toBeFalse();
    }));
  });
});
