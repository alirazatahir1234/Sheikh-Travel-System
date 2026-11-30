import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { FleetApi } from '../core/fleet-api.service';
import { TenantService } from '../core/tenant.service';
import { ToastService } from '../core/toast.service';
import { BulkDriverImportDialogComponent } from './bulk-driver-import-dialog/bulk-driver-import-dialog.component';
import { DriversLayoutComponent } from './drivers-layout.component';

describe('DriversLayoutComponent (Add driver and import, as the old driver pages had them)', () => {
  let api: jasmine.SpyObj<FleetApi>;
  let dialog: { open: jasmine.Spy };

  beforeEach(() => {
    api = jasmine.createSpyObj<FleetApi>('FleetApi', ['roster', 'formChoices', 'createDriver']);
    api.roster.and.returnValue(of({ rows: [] }) as never);
    api.formChoices.and.returnValue(of({ branches: [], departments: [], currencies: [] }));
    api.createDriver.and.returnValue(of(5));
    dialog = { open: jasmine.createSpy('open').and.returnValue({ afterClosed: () => of(undefined) }) };
    TestBed.configureTestingModule({
      imports: [DriversLayoutComponent],
      providers: [
        provideRouter([]),
        { provide: FleetApi, useValue: api },
        { provide: TenantService, useValue: { version: signal(0), isAllCompanies: () => false } },
        { provide: ToastService, useValue: jasmine.createSpyObj('ToastService', ['show', 'error']) },
        { provide: AuthService, useValue: { hasPermission: () => true } },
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
    save().click();
    f.detectChanges();
    expect(api.createDriver).not.toHaveBeenCalled();
    expect(problems()).toContain('Email is required');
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
});
