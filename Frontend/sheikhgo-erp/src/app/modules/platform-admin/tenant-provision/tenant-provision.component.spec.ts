import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReactiveFormsModule } from '@angular/forms';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { Router } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { LookupService } from '../../../core/services/lookup.service';
import { PlatformService } from '../../../core/services/platform.service';
import { UiSelectComponent } from '../../../shared/components/ui/select/ui-select.component';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { TenantProvisionComponent } from './tenant-provision.component';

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

  function setup(lookup: Partial<LookupService>): void {
    provisionTenant = jasmine.createSpy('provisionTenant').and.returnValue(of(1));
    TestBed.configureTestingModule({
      declarations: [TenantProvisionComponent],
      imports: [ReactiveFormsModule, MatCheckboxModule, MatSlideToggleModule, UiSelectComponent],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        { provide: PlatformService, useValue: { getModules: () => of([]), provisionTenant } },
        { provide: LookupService, useValue: lookup },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        {
          provide: UiToastService,
          useValue: { error: () => undefined, success: () => undefined, warning: () => undefined }
        }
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
    const marked = (selector: string): boolean =>
      !!fixture.nativeElement.querySelector(`${selector} .req`);

    for (const id of ['tenant-name', 'tenant-slug', 'tenant-plan', 'subscription-start', 'limit-gps',
      'admin-name', 'admin-email', 'admin-password']) {
      expect(marked(`label[for="${id}"]`)).withContext(id).toBeTrue();
    }
    const sectionLabels = Array.from(fixture.nativeElement.querySelectorAll('.section-label')) as HTMLElement[];
    const modules = sectionLabels.find(l => l.textContent?.includes('Select Modules'));
    expect(modules?.querySelector('.req')).withContext('Select Modules').toBeTruthy();

    for (const id of ['admin-mobile', 'tenant-code', 'limit-users']) {
      expect(marked(`label[for="${id}"]`)).withContext(id).toBeFalse();
    }
  });
});
