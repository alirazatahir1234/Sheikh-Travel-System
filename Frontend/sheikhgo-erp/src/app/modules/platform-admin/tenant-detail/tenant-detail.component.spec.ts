import { ApplicationRef, NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FormsModule, ReactiveFormsModule } from '@angular/forms';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { ActivatedRoute, Router } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { LookupService } from '../../../core/services/lookup.service';
import { PlatformService } from '../../../core/services/platform.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { UserService } from '../../../core/services/user.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { TenantDetailComponent } from './tenant-detail.component';

const COUNTRIES = [
  { name: 'Pakistan', currencyCode: 'PKR', timeZone: 'Asia/Karachi' },
  { name: 'Qatar', currencyCode: 'QAR', timeZone: 'Asia/Qatar' },
  { name: 'United Arab Emirates', currencyCode: 'AED', timeZone: 'Asia/Dubai' }
];

function savedCompany(overrides: Record<string, unknown> = {}): Record<string, unknown> {
  return {
    id: 7,
    name: 'Gulf Fleet',
    slug: 'gulf-fleet',
    isActive: true,
    subscriptionPlan: 'Pro',
    moduleCodes: ['GPS'],
    maxUsers: 25,
    maxVehicles: 40,
    maxDrivers: 40,
    maxBranches: 3,
    maxGpsDevices: 12,
    website: '',
    supportEmail: '',
    country: 'United Arab Emirates',
    currencyCode: 'USD',
    timeZone: 'Asia/Dubai',
    createdAt: '2026-01-01T00:00:00Z',
    roleCount: 0,
    ...overrides
  };
}

describe('TenantDetailComponent', () => {
  let fixture: ComponentFixture<TenantDetailComponent>;
  let component: TenantDetailComponent;
  let updateTenantBranding: jasmine.Spy;

  function setup(company = savedCompany(), lookupOverrides: Partial<LookupService> = {}): void {
    updateTenantBranding = jasmine.createSpy('updateTenantBranding').and.returnValue(of(true));
    TestBed.configureTestingModule({
      declarations: [TenantDetailComponent],
      imports: [FormsModule, ReactiveFormsModule, MatSlideToggleModule],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: { get: () => '7' } } } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        {
          provide: PlatformService,
          useValue: {
            getTenantById: () => of(company),
            getModules: () => of([{ code: 'GPS', name: 'GPS' }]),
            getCompanyFeatures: () => of([]),
            getCompanyLicense: () => of(null),
            getRolesForTenant: () => of([]),
            getPermissions: () => of([]),
            getMenuCatalog: () => of(null),
            getRecentAuditEvents: () => of([]),
            updateTenant: () => of(true),
            updateTenantBranding
          }
        },
        { provide: UserService, useValue: { getCompanySummary: () => of(null) } },
        {
          provide: LookupService,
          useValue: {
            getCountryNames: () => of(COUNTRIES.map(c => c.name)),
            getCountryCurrencies: () => of(new Map(COUNTRIES.map(c => [c.name, c.currencyCode] as [string, string]))),
            getCountryTimeZones: () => of(new Map(COUNTRIES.map(c => [c.name, c.timeZone] as [string, string]))),
            getCurrencyCodes: () => of(['AED', 'PKR', 'QAR', 'USD']),
            // Asia/Qatar is left out on purpose: a country's zone may be missing from the server's list.
            getTimezoneIds: () => of(['Asia/Karachi', 'Asia/Dubai', 'UTC']),
            ...lookupOverrides
          }
        },
        { provide: UiToastService, useValue: { error: () => undefined, success: () => undefined, warning: () => undefined } },
        { provide: AuthService, useValue: { hasPermission: () => true } },
        { provide: TenantContextService, useValue: { selectTenantById: () => undefined } },
        { provide: SubscriptionApiService, useValue: { getTenant: () => of(null) } }
      ]
    });
    fixture = TestBed.createComponent(TenantDetailComponent);
    component = fixture.componentInstance;
    render();
  }

  /** A native select gets its value after its options render; only an application tick runs that step. */
  function render(): void {
    fixture.detectChanges();
    TestBed.inject(ApplicationRef).tick();
  }

  function el<T extends HTMLElement>(selector: string): T {
    const found = fixture.nativeElement.querySelector(selector) as T | null;
    if (!found) throw new Error(`nothing matches ${selector}`);
    return found;
  }

  function selectedText(selector: string): string {
    const select = el<HTMLSelectElement>(selector);
    return select.selectedOptions[0]?.textContent?.trim() ?? '';
  }

  /** Picks an option in a native select and fires the event the browser fires for a user. */
  function choose(selector: string, text: string): void {
    const select = el<HTMLSelectElement>(selector);
    const index = Array.from(select.options).findIndex(o => o.textContent?.trim() === text);
    if (index < 0) throw new Error(`no option ${text} in ${selector}`);
    select.selectedIndex = index;
    select.dispatchEvent(new Event('change'));
    render();
  }

  it('shows the saved country and currency when the company opens, even when they do not match', () => {
    setup();

    expect(selectedText('#tenant-country')).toBe('United Arab Emirates');
    expect(selectedText('#tenant-currency')).toBe('USD');
    expect(component.form.controls.currencyCode.dirty).toBeFalse();
  });

  it('opens a company that has no saved country or currency on a matching pair', () => {
    setup(savedCompany({ country: null, currencyCode: null }));

    expect(selectedText('#tenant-country')).toBe('Pakistan');
    expect(selectedText('#tenant-currency')).toBe('PKR');
  });

  it('opens a company that has a country but no saved currency on that country\'s currency', () => {
    setup(savedCompany({ country: 'United Arab Emirates', currencyCode: null }));

    expect(selectedText('#tenant-currency')).toBe('AED');
  });

  it('changes the currency when the user picks another country, and saves both', () => {
    setup();

    choose('#tenant-country', 'Pakistan');

    expect(selectedText('#tenant-currency')).toBe('PKR');
    expect(component.form.controls.currencyCode.dirty).toBeTrue();

    component.submit();
    expect(updateTenantBranding).toHaveBeenCalledTimes(1);
    const [id, branding] = updateTenantBranding.calls.mostRecent().args;
    expect(id).toBe(7);
    expect(branding.country).toBe('Pakistan');
    expect(branding.currencyCode).toBe('PKR');
  });

  it('lets the user override the currency after the country set it', () => {
    setup();

    choose('#tenant-country', 'Qatar');
    choose('#tenant-currency', 'USD');
    component.submit();

    const branding = updateTenantBranding.calls.mostRecent().args[1];
    expect(branding.country).toBe('Qatar');
    expect(branding.currencyCode).toBe('USD');
  });

  it('shows the saved time zone when the company opens, even when it does not match the country', () => {
    setup(savedCompany({ timeZone: 'Asia/Karachi' }));

    expect(selectedText('#tenant-country')).toBe('United Arab Emirates');
    expect(selectedText('#tenant-timezone')).toBe('Asia/Karachi');
    expect(component.form.controls.timeZone.dirty).toBeFalse();
  });

  it('changes the time zone when the user picks another country, and saves it', () => {
    setup();

    choose('#tenant-country', 'Pakistan');

    expect(selectedText('#tenant-timezone')).toBe('Asia/Karachi');
    expect(component.form.controls.timeZone.dirty).toBeTrue();

    component.submit();
    const branding = updateTenantBranding.calls.mostRecent().args[1];
    expect(branding.country).toBe('Pakistan');
    expect(branding.timeZone).toBe('Asia/Karachi');
  });

  it('lets the user override the time zone after the country set it', () => {
    setup();

    choose('#tenant-country', 'Pakistan');
    choose('#tenant-timezone', 'UTC');
    component.submit();

    const branding = updateTenantBranding.calls.mostRecent().args[1];
    expect(branding.country).toBe('Pakistan');
    expect(branding.timeZone).toBe('UTC');
  });

  it('shows the time zone of a country even when the time zone list did not have it', () => {
    setup();

    choose('#tenant-country', 'Qatar');

    expect(selectedText('#tenant-timezone')).toBe('Asia/Qatar');
    expect(component.form.controls.timeZone.value).toBe('Asia/Qatar');
  });

  it('still changes the currency, and leaves the time zone, when an older API sends no time zones', () => {
    setup(savedCompany(), { getCountryTimeZones: () => of(new Map<string, string>()) });

    choose('#tenant-country', 'Pakistan');

    expect(selectedText('#tenant-currency')).toBe('PKR');
    expect(selectedText('#tenant-timezone')).toBe('Asia/Dubai');
    expect(component.form.controls.timeZone.dirty).toBeFalse();
  });

  it('clears a currency filter that would hide the newly selected currency', () => {
    setup();
    component.currencySearch = 'US';
    render();

    choose('#tenant-country', 'Pakistan');

    expect(component.currencySearch).toBe('');
    expect(selectedText('#tenant-currency')).toBe('PKR');
  });

  it('marks the fields that must be filled in', () => {
    setup();

    expect(el('label[for="tenant-org-name"]').querySelector('.req')).toBeTruthy();
    const heads = Array.from(fixture.nativeElement.querySelectorAll('.cc-module-head h4')) as HTMLElement[];
    const moduleAccess = heads.find(h => h.textContent?.includes('Module Access'));
    expect(moduleAccess?.querySelector('.req')).toBeTruthy();
    expect(el('label[for="tenant-website"]').querySelector('.req')).toBeNull();
  });

  it('shows the plan without letting it be changed here, and points to Subscriptions', () => {
    setup();

    expect(fixture.nativeElement.querySelector('button.cc-plan')).toBeNull();
    expect(el('.cc-plan--active strong').textContent?.trim()).toBe('Pro');
    const heads = Array.from(fixture.nativeElement.querySelectorAll('.cc-module-head')) as HTMLElement[];
    const planHead = heads.find(h => h.textContent?.includes('Subscription Plan'));
    expect(planHead?.querySelector('a.cc-link')?.textContent).toContain('Subscriptions');
  });

  it('shows the limits read-only with a link to Subscriptions', () => {
    setup();
    component.setTab('limits');
    render();

    for (const id of ['limit-users', 'limit-vehicles', 'limit-drivers', 'limit-branches', 'limit-gps']) {
      expect(el<HTMLInputElement>(`#${id}`).readOnly).withContext(id).toBeTrue();
    }
    expect(el<HTMLInputElement>('#limit-gps').value).toBe('12');
    expect(fixture.nativeElement.querySelector('p.cc-muted a.cc-link')?.textContent).toContain('Subscriptions');
  });

  it('can still be saved when a company has no licensed device count', () => {
    setup(savedCompany({ maxGpsDevices: 0 }));

    expect(component.form.valid).toBeTrue();
  });
});
