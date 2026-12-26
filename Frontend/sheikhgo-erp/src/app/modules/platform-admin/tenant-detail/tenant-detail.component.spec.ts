import { ApplicationRef, NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FormsModule, ReactiveFormsModule } from '@angular/forms';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { ActivatedRoute, Router } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { LookupService } from '../../../core/services/lookup.service';
import { PlatformService } from '../../../core/services/platform.service';
import { CompanySwitchConfirmService } from '../../../core/services/company-switch-confirm.service';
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
  let updateTenant: jasmine.Spy;
  let updateTenantCompanyRecord: jasmine.Spy;
  let setTenantStatus: jasmine.Spy;
  let resetTenantAdminPassword: jasmine.Spy;
  let canManage: boolean;
  /** When set, only these permissions are granted (instead of all-or-nothing by `manage`). */
  let granted: Set<string> | null;

  function setup(
    company = savedCompany(),
    lookupOverrides: Partial<LookupService> = {},
    manage = true,
    permissions?: string[]
  ): void {
    canManage = manage;
    granted = permissions ? new Set(permissions) : null;
    updateTenantBranding = jasmine.createSpy('updateTenantBranding').and.returnValue(of(true));
    updateTenant = jasmine.createSpy('updateTenant').and.returnValue(of(true));
    updateTenantCompanyRecord = jasmine.createSpy('updateTenantCompanyRecord').and.returnValue(of(true));
    setTenantStatus = jasmine.createSpy('setTenantStatus').and.returnValue(of(true));
    resetTenantAdminPassword = jasmine.createSpy('resetTenantAdminPassword');
    TestBed.configureTestingModule({
      declarations: [TenantDetailComponent],
      imports: [FormsModule, ReactiveFormsModule, MatSlideToggleModule],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: { get: () => '7' } } } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true), createUrlTree: () => ({}), serializeUrl: () => '/mock' } },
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
            updateTenant,
            updateTenantBranding,
            updateTenantCompanyRecord,
            setTenantStatus,
            resetTenantAdminPassword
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
        { provide: AuthService, useValue: { hasPermission: (p: string) => granted ? granted.has(p) : canManage } },
        { provide: CompanySwitchConfirmService, useValue: { openIn: () => Promise.resolve() } },
        { provide: SubscriptionApiService, useValue: { getTenant: () => of(null), getCatalog: () => of(null) } }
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

  describe('shortcut links (L1)', () => {
    function linkTexts(): string[] {
      return (Array.from(fixture.nativeElement.querySelectorAll('a')) as HTMLElement[])
        .map(a => (a.textContent ?? '').replace(/chevron_right/g, '').replace(/\s+/g, ' ').trim());
    }
    const has = (text: string) => linkTexts().some(t => t.includes(text));

    it('hides every shortcut the user cannot open with only Platform.Tenants.View', () => {
      setup(savedCompany(), {}, false, ['Platform.Tenants.View']);

      for (const text of ['Departments', 'Drivers', 'Vehicles', 'Modules', 'Subscriptions',
        'View all', 'Manage Users', 'Manage Modules', 'View Audit Logs', 'Export / Billing']) {
        expect(has(text)).withContext(text).toBeFalse();
      }
      expect(linkTexts().filter(t => t === 'Users').length).toBe(0);
      // Feature Management only needs Tenants.View.
      expect(has('Features')).toBeTrue();
      expect(linkTexts().filter(t => t === 'View').length).toBe(1);
      component.setTab('limits');
      render();
      expect(fixture.nativeElement.querySelector('p.cc-muted a.cc-link')).toBeNull();
    });

    const cases: [string, string[]][] = [
      ['Platform.Users.View', ['Active Users', 'Manage Users']],
      ['Platform.Departments.Manage', ['Departments']],
      ['Driver.View', ['Drivers']],
      ['Vehicle.View', ['Vehicles']],
      ['Platform.Tenants.Manage', ['Modules', 'Manage Modules']],
      ['Platform.Audit.View', ['View all', 'View Audit Logs']],
      ['Platform.Subscriptions.View', ['Subscriptions', 'Change plan on Subscriptions', 'Export / Billing']]
    ];
    for (const [permission, texts] of cases) {
      it(`shows the ${texts.join(', ')} link(s) once ${permission} is granted`, () => {
        setup(savedCompany(), {}, false, ['Platform.Tenants.View', permission]);
        texts.forEach(text => expect(has(text)).withContext(text).toBeTrue());
      });
    }

    it('AuditLogs.View alone does not show the Audit Center links (their API needs Audit.View)', () => {
      setup(savedCompany(), {}, false, ['Platform.Tenants.View', 'Platform.AuditLogs.View']);
      expect(has('View all')).toBeFalse();
      expect(has('View Audit Logs')).toBeFalse();
    });
  });

  it('can still be saved when a company has no licensed device count', () => {
    setup(savedCompany({ maxGpsDevices: 0 }));

    expect(component.form.valid).toBeTrue();
  });

  describe('modules without GPS', () => {
    const selected = (): string[] => component.form.controls.moduleCodes.value ?? [];

    it('shows a TravelNexus company as it is: GPS is not forced on', () => {
      setup({ ...savedCompany(), moduleCodes: ['TRAVEL_AGENCY'] });

      expect(selected()).toEqual(['TRAVEL_AGENCY', 'DASHBOARD', 'ACCESS']);
      expect(component.isModuleSelected('GPS')).toBeFalse();
      expect(component.isCoreModule('GPS')).toBeFalse();
      expect(component.moduleLockReason('ALERTS')).toBe('Alerts need GPS');
    });

    it('brings Fleet with GPS, and takes the alerts away with it', () => {
      setup({ ...savedCompany(), moduleCodes: ['TRAVEL_AGENCY'] });

      component.toggleModule('GPS');
      expect(selected()).toContain('FLEET');
      expect(component.moduleLockReason('FLEET')).toBe('Included with GPS and Rental');

      component.toggleModule('ALERTS');
      component.toggleModule('ALERT_SOS');
      expect(selected()).toContain('ALERT_SOS');

      component.toggleModule('GPS');
      expect(selected().filter(c => c.startsWith('ALERT'))).toEqual([]);
      expect(component.isModuleLocked('FLEET')).toBeFalse();
    });
  });

  describe('company record', () => {
    const record = {
      legalName: 'Gulf Fleet (Pvt) Ltd',
      tradeLicenseNumber: 'TL-2291',
      companyPhone: '923001234567',
      internalNotes: 'Pays late. Call before suspending.'
    };

    function type(selector: string, value: string): void {
      const input = el<HTMLInputElement | HTMLTextAreaElement>(selector);
      input.value = value;
      input.dispatchEvent(new Event('input'));
      render();
    }

    it('shows the saved legal name, trade licence, phone and internal notes', () => {
      setup(savedCompany(record));

      expect(el<HTMLInputElement>('#tenant-legal-name').value).toBe('Gulf Fleet (Pvt) Ltd');
      expect(el<HTMLInputElement>('#tenant-trade-license').value).toBe('TL-2291');
      expect(el<HTMLInputElement>('#tenant-company-phone').value).toBe('923001234567');
      expect(el<HTMLTextAreaElement>('#tenant-internal-notes').value).toBe('Pays late. Call before suspending.');
    });

    it('opens a company that has no record with the four fields empty and the form valid', () => {
      setup();

      for (const id of ['tenant-legal-name', 'tenant-trade-license', 'tenant-company-phone', 'tenant-internal-notes']) {
        expect(el<HTMLInputElement>(`#${id}`).value).withContext(id).toBe('');
      }
      expect(component.form.valid).toBeTrue();
    });

    it('says who can read the internal notes and who can change the phone', () => {
      setup();

      expect(el('#tenant-internal-notes').closest('.cc-field')?.textContent).toContain('The company never sees these notes.');
      expect(el('#tenant-company-phone').closest('.cc-field')?.textContent).toContain('Settings → General');
    });

    it('saves a changed record, trimmed, for this company', () => {
      setup(savedCompany(record));

      type('#tenant-legal-name', '  Gulf Fleet Holdings  ');
      type('#tenant-internal-notes', '');
      component.submit();

      expect(updateTenantCompanyRecord).toHaveBeenCalledOnceWith(7, {
        legalName: 'Gulf Fleet Holdings',
        tradeLicenseNumber: 'TL-2291',
        companyPhone: '923001234567',
        internalNotes: null
      });
      // M3: only the changed part is sent.
      expect(updateTenant).not.toHaveBeenCalled();
      expect(updateTenantBranding).not.toHaveBeenCalled();
    });

    // The company can change its own phone under Settings; an unrelated save must not write the
    // number this page loaded earlier over it.
    it('does not send the record when none of its fields was changed', () => {
      setup(savedCompany(record));

      type('#tenant-org-name', 'Gulf Fleet Renamed');
      component.submit();

      expect(updateTenant).toHaveBeenCalledTimes(1);
      expect(updateTenantCompanyRecord).not.toHaveBeenCalled();
    });

    it('does not send the record when a field was only padded with spaces', () => {
      setup(savedCompany(record));

      type('#tenant-legal-name', ' Gulf Fleet (Pvt) Ltd ');
      component.submit();

      expect(updateTenantCompanyRecord).not.toHaveBeenCalled();
    });

    it('does not accept a phone with spaces or symbols', () => {
      setup(savedCompany(record));

      type('#tenant-company-phone', '+92 300 1234567');
      component.submit();
      render();

      expect(el('#company-phone-error').textContent).toContain('7 to 20 digits');
      expect(updateTenant).not.toHaveBeenCalled();
      expect(updateTenantCompanyRecord).not.toHaveBeenCalled();
    });

    it('leaves alone a phone that was already saved in another shape, so other fields can still be saved', () => {
      setup(savedCompany({ ...record, companyPhone: '+92 300 1234567' }));

      expect(component.form.valid).toBeTrue();
      type('#tenant-org-name', 'Gulf Fleet Renamed');
      component.submit();

      expect(updateTenant).toHaveBeenCalledTimes(1);
      expect(updateTenantCompanyRecord).not.toHaveBeenCalled();
    });

    it('shows the record read-only to someone who may not manage companies', () => {
      setup(savedCompany(record), {}, false);

      for (const id of ['tenant-legal-name', 'tenant-trade-license', 'tenant-company-phone', 'tenant-internal-notes']) {
        expect(el<HTMLInputElement>(`#${id}`).disabled).withContext(id).toBeTrue();
      }
      component.submit();
      expect(updateTenantCompanyRecord).not.toHaveBeenCalled();
    });
  });

  describe('switching the company off or on', () => {
    it('does not save the on/off state with the rest of the form', () => {
      setup();
      // M3: an unchanged form sends nothing at all, which is a stronger guarantee.
      component.submit();
      expect(updateTenant).not.toHaveBeenCalled();
      expect(setTenantStatus).not.toHaveBeenCalled();
    });

    it('opens the reason dialog from the toggle, puts the toggle back, and sends nothing until confirmed', () => {
      setup();
      const source = { checked: false };
      component.askStatus({ source, checked: false } as never);

      expect(source.checked).toBeTrue();
      expect(component.statusAsk).toBeFalse();
      expect(component.statusDialogConfig.confirmLabel).toBe('Switch off');
      expect(setTenantStatus).not.toHaveBeenCalled();

      component.confirmStatus({ reason: 'Unpaid since March', values: {} });

      expect(setTenantStatus).toHaveBeenCalledOnceWith(7, false, 'Unpaid since March');
      expect(component.tenant!.isActive).toBeFalse();
      expect(component.statusAsk).toBeNull();
    });

    it('never offers to switch off SheikhGo\'s own company', () => {
      TestBed.resetTestingModule();
      setup(savedCompany({ id: 1 }));
      component.tenantId = 1;
      component.askStatus({ source: { checked: false }, checked: false } as never);
      expect(component.statusAsk).toBeNull();
    });
  });

  describe('resetting the administrator password', () => {
    const admin = { id: 9, fullName: 'Owner', email: 'owner@gulf.example', isActive: true, status: 'Active' };

    it('asks how, with the email link chosen by default, and says only this administrator is affected', () => {
      setup(savedCompany({ adminInfo: admin }));
      component.resetAdminPassword();

      const config = component.resetDialogConfig;
      expect(component.resetAsk).toBeTrue();
      expect(config.hideReason).toBeTrue();
      expect(config.fields![0].value).toBe('Link');
      expect(config.consequences!.join(' ')).toContain('Only this administrator');
      expect(resetTenantAdminPassword).not.toHaveBeenCalled();
    });

    it('shows a temporary password once, and forgets it when closed', () => {
      setup(savedCompany({ adminInfo: admin }));
      resetTenantAdminPassword.and.returnValue(of({
        mode: 'TemporaryPassword', adminEmail: admin.email, emailSent: false, temporaryPassword: 'Ab3$xyzPQRst'
      }));
      component.resetAdminPassword();

      component.confirmReset({ reason: '', values: { mode: 'TemporaryPassword' } });
      render();

      expect(resetTenantAdminPassword).toHaveBeenCalledOnceWith(7, 'TemporaryPassword');
      expect(el('.cc-temp-password__value').textContent).toContain('Ab3$xyzPQRst');
      component.closeTemporaryPassword();
      render();
      expect(fixture.nativeElement.querySelector('.cc-temp-password')).toBeNull();
    });

    it('emails a link and shows no password', () => {
      setup(savedCompany({ adminInfo: admin }));
      resetTenantAdminPassword.and.returnValue(of({ mode: 'Link', adminEmail: admin.email, emailSent: true, temporaryPassword: null }));
      component.resetAdminPassword();

      component.confirmReset({ reason: '', values: { mode: 'Link' } });
      render();

      expect(resetTenantAdminPassword).toHaveBeenCalledOnceWith(7, 'Link');
      expect(component.resetResult).toBeNull();
      expect(fixture.nativeElement.querySelector('.cc-temp-password')).toBeNull();
    });
  });
});
