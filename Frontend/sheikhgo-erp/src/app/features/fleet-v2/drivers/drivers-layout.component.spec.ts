import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { TenantConfigService } from '../../../core/services/tenant-config.service';
import { TenantContextService } from '../../../core/services/tenant-context.service';
import { FleetApi } from '../core/fleet-api.service';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { BulkDriverImportDialogComponent } from './bulk-driver-import-dialog/bulk-driver-import-dialog.component';
import { DriversLayoutComponent, driverAppCompanyCode } from './drivers-layout.component';

describe('DriversLayoutComponent (Add driver and import, as the old driver pages had them)', () => {
  let api: jasmine.SpyObj<FleetApi>;
  let dialog: { open: jasmine.Spy };
  let branding: { id: number; slug: string } | null;

  beforeEach(() => {
    api = jasmine.createSpyObj<FleetApi>('FleetApi', ['roster', 'formChoices', 'createDriver']);
    api.roster.and.returnValue(of({ rows: [] }) as never);
    api.formChoices.and.returnValue(of({ branches: [], departments: [], currencies: [] }));
    api.createDriver.and.returnValue(of(5));
    branding = { id: 7, slug: 'acme-fleet' };
    dialog = { open: jasmine.createSpy('open').and.returnValue({ afterClosed: () => of(undefined) }) };
    TestBed.configureTestingModule({
      imports: [DriversLayoutComponent],
      providers: [
        provideRouter([]),
        { provide: FleetApi, useValue: api },
        { provide: TenantService, useValue: { version: signal(0), isAllCompanies: () => false } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['show', 'error']) },
        { provide: AuthService, useValue: { hasPermission: () => true, getCurrentUser: () => ({ tenantId: 7 }) } },
        { provide: TenantContextService, useValue: { isAllCompanies: false, canUseSwitcher: false, currentTenantId: null, currentTenant: null } },
        { provide: TenantConfigService, useValue: { loadBranding: () => of(branding) } },
        { provide: MatDialog, useValue: dialog },
      ],
    });
  });

  async function type(f: { detectChanges(): void; whenStable(): Promise<unknown>; nativeElement: HTMLElement }, name: string, value: string) {
    const input = f.nativeElement.querySelector(`[name=${name}]`) as HTMLInputElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
  }

  it('lists what the API would refuse instead of sending, then sends the whole form', async () => {
    const f = TestBed.createComponent(DriversLayoutComponent);
    f.detectChanges();
    f.componentInstance.addOpen.set(true);
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    const save = () => f.nativeElement.querySelector('button[form=addDriverForm]') as HTMLButtonElement;
    const problems = () => (f.nativeElement.querySelector('.problems') as HTMLElement | null)?.textContent ?? '';

    await type(f, 'n', 'Ali Raza');
    await type(f, 'p', '03001234567');
    await type(f, 'l', 'LHR-D-1');
    await type(f, 'le', '2030-01-31');
    await type(f, 'cnic', '3520212');
    await type(f, 'em', 'not-an-email');
    save().click();
    f.detectChanges();
    expect(api.createDriver).not.toHaveBeenCalled();
    expect(problems()).not.toContain('Email is required');
    expect(problems()).toContain('Email is not a valid address');
    expect(problems()).toContain('Date of birth is required');
    expect(problems()).toContain('CNIC must be 13 digits');

    await type(f, 'em', 'ali@example.com');
    await type(f, 'dob', '1990-04-02');
    await type(f, 'cnic', '35202-1234567-1');
    save().click();
    f.detectChanges();
    expect(api.createDriver).toHaveBeenCalledWith('Ali Raza', jasmine.objectContaining({
      phone: '03001234567', email: 'ali@example.com', dateOfBirth: '1990-04-02', cnic: '35202-1234567-1', licenseNo: 'LHR-D-1', licenseExpiresOn: '2030-01-31',
    }));
  });

  it('opens the old driver import (CSV or Excel through the bulk API)', () => {
    const f = TestBed.createComponent(DriversLayoutComponent);
    f.detectChanges();
    const btn = [...f.nativeElement.querySelectorAll('button')].find((b) => (b as HTMLElement).textContent?.trim() === 'Bulk import') as HTMLButtonElement;

    btn.click();

    expect(dialog.open).toHaveBeenCalledWith(BulkDriverImportDialogComponent, jasmine.objectContaining({ width: '800px' }));
  });

  it('shows the driver app company code (the company slug) as one read-only line', () => {
    const f = TestBed.createComponent(DriversLayoutComponent);
    f.detectChanges();
    expect((f.nativeElement.querySelector('.company-code') as HTMLElement).textContent?.trim()).toBe('Driver app company code: acme-fleet');
  });

  it('hides the company code line when there is no slug', () => {
    branding = null;
    const f = TestBed.createComponent(DriversLayoutComponent);
    f.detectChanges();
    expect(f.nativeElement.querySelector('.company-code')).toBeNull();
  });
});

describe('driverAppCompanyCode', () => {
  const user = { isAllCompanies: false, canUseSwitcher: false, currentTenantId: null, currentTenant: null };
  const platform = (id: number | null, tenant: { id: number; slug: string } | null, all = false) =>
    ({ isAllCompanies: all, canUseSwitcher: true, currentTenantId: id, currentTenant: tenant as never });

  it('company user: own branding slug, lowercased', () => {
    expect(driverAppCompanyCode(user, 7, { id: 7, slug: ' Acme ' })).toBe('acme');
  });

  it('company user: hidden when branding is another company (cached from an earlier sign-in) or missing', () => {
    expect(driverAppCompanyCode(user, 7, { id: 3, slug: 'other' })).toBeNull();
    expect(driverAppCompanyCode(user, undefined, { id: 7, slug: 'acme' })).toBeNull();
    expect(driverAppCompanyCode(user, 7, null)).toBeNull();
    expect(driverAppCompanyCode(user, 7, { id: 7, slug: '' })).toBeNull();
  });

  it('shows "default" (Sheikh Travel\'s real slug, accepted as a typed code)', () => {
    expect(driverAppCompanyCode(user, 1, { id: 1, slug: 'default' })).toBe('default');
  });

  it('platform user: the selected company, never All companies or an unset pick', () => {
    expect(driverAppCompanyCode(platform(9, { id: 9, slug: 'beta' }), 1, { id: 1, slug: 'home' })).toBe('beta');
    expect(driverAppCompanyCode(platform(null, null, true), 1, { id: 1, slug: 'home' })).toBeNull();
    expect(driverAppCompanyCode(platform(null, null), 1, { id: 1, slug: 'home' })).toBeNull();
    expect(driverAppCompanyCode(platform(9, { id: 4, slug: 'stale' }), 1, null)).toBeNull();
  });
});
