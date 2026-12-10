import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialog, MatDialogRef } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { Tenant } from '../../../core/models/platform.model';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { DeleteCompanyDialogComponent } from './delete-company-dialog.component';
import { PurgeCompanyDialogComponent } from './purge-company-dialog.component';
import { TenantPurgePreview } from '../../../core/models/platform.model';
import { TenantListComponent } from './tenant-list.component';

describe('Archiving and deleting a company', () => {
  const company = { id: 7, name: 'Acme Fleet', isActive: true } as Tenant;

  describe('confirm dialog', () => {
    let ref: jasmine.SpyObj<MatDialogRef<DeleteCompanyDialogComponent, string>>;
    let dialog: DeleteCompanyDialogComponent;

    beforeEach(() => {
      ref = jasmine.createSpyObj('MatDialogRef', ['close']);
      TestBed.configureTestingModule({
        providers: [
          { provide: MatDialogRef, useValue: ref },
          { provide: MAT_DIALOG_DATA, useValue: { name: 'Acme Fleet' } }
        ]
      });
      dialog = TestBed.createComponent(DeleteCompanyDialogComponent).componentInstance;
    });

    it('does not confirm until the name matches', () => {
      dialog.typed = 'Acme';
      dialog.confirm();
      expect(dialog.matches).toBeFalse();
      expect(ref.close).not.toHaveBeenCalled();
    });

    it('confirms with the typed name, ignoring case and outer spaces', () => {
      dialog.typed = '  acme fleet ';
      dialog.confirm();
      expect(ref.close).toHaveBeenCalledOnceWith('acme fleet');
    });
  });

  describe('company list', () => {
    let platform: jasmine.SpyObj<PlatformService>;
    let dialog: jasmine.SpyObj<MatDialog>;
    let canManage: boolean;

    const build = () => new TenantListComponent(
      platform,
      { hasPermission: () => canManage } as unknown as AuthService,
      {} as Router,
      jasmine.createSpyObj<UiToastService>('UiToastService', ['success', 'error', 'warning']),
      {} as SubscriptionApiService,
      dialog
    );

    const closesWith = (value: string | undefined) =>
      dialog.open.and.returnValue({ afterClosed: () => of(value) } as MatDialogRef<unknown>);

    beforeEach(() => {
      canManage = true;
      platform = jasmine.createSpyObj<PlatformService>('PlatformService', ['deleteTenant', 'restoreTenant', 'purgeTenant']);
      platform.deleteTenant.and.returnValue(of(true));
      platform.purgeTenant.and.returnValue(of(true));
      platform.restoreTenant.and.returnValue(of(true));
      dialog = jasmine.createSpyObj<MatDialog>('MatDialog', ['open']);
    });

    it('offers delete to managers only, and never for the platform company', () => {
      expect(build().canDelete(company)).toBeTrue();
      expect(build().canDelete({ ...company, id: 1 })).toBeFalse();
      canManage = false;
      expect(build().canDelete(company)).toBeFalse();
    });

    it('calls the server only after the dialog confirms', () => {
      const list = build();
      spyOn(list, 'load');

      closesWith(undefined);
      list.deleteCompany(company);
      expect(platform.deleteTenant).not.toHaveBeenCalled();

      closesWith('Acme Fleet');
      list.deleteCompany(company);
      expect(platform.deleteTenant).toHaveBeenCalledOnceWith(7, 'Acme Fleet');
      expect(list.load).toHaveBeenCalled();
    });

    it('offers permanent delete only for archived or failed companies, with the delete permission', () => {
      const list = build();
      expect(list.canPurge({ ...company, deletionState: 'Archived' })).toBeTrue();
      expect(list.canPurge({ ...company, deletionState: 'Failed' })).toBeTrue();
      expect(list.canPurge({ ...company, deletionState: 'Deleting' })).toBeFalse();
      expect(list.canPurge({ ...company, deletionState: 'Deleted' })).toBeFalse();
      expect(list.canPurge({ ...company, id: 1, deletionState: 'Archived' })).toBeFalse();
      canManage = false;
      expect(build().canPurge({ ...company, deletionState: 'Archived' })).toBeFalse();
    });

    it('does not offer restore once a permanent delete has started', () => {
      const list = build();
      expect(list.canRestore({ ...company, deletionState: 'Archived' })).toBeTrue();
      expect(list.canRestore({ ...company, deletionState: 'Deleting' })).toBeFalse();
      expect(list.canRestore({ ...company, deletionState: 'Failed' })).toBeFalse();
      expect(list.canRestore({ ...company, deletionState: 'Deleted' })).toBeFalse();
    });

    it('starts a permanent delete only after the dialog confirms', () => {
      const list = build();
      spyOn(list, 'load');
      const archived = { ...company, deletionState: 'Archived' as const };

      closesWith(undefined);
      list.purgeCompany(archived);
      expect(platform.purgeTenant).not.toHaveBeenCalled();

      closesWith('Acme Fleet');
      list.purgeCompany(archived);
      expect(platform.purgeTenant).toHaveBeenCalledOnceWith(7, 'Acme Fleet');
      expect(list.load).toHaveBeenCalled();
    });

    it('restores a deleted company and reloads', () => {
      const list = build();
      spyOn(list, 'load');
      list.restoreCompany(company);
      expect(platform.restoreTenant).toHaveBeenCalledOnceWith(7);
      expect(list.load).toHaveBeenCalled();
    });
  });

  describe('permanent delete dialog', () => {
    let ref: jasmine.SpyObj<MatDialogRef<PurgeCompanyDialogComponent, string>>;
    let dialog: PurgeCompanyDialogComponent;
    const preview = (extra: Partial<TenantPurgePreview> = {}): TenantPurgePreview => ({
      tenantId: 7, name: 'Acme Fleet', state: 'Archived', rowsToDelete: 120,
      deleted: [{ table: 'Vehicles', rows: 20 }], kept: [{ table: 'TenantInvoices', rows: 3 }],
      linksCleared: [], blockers: [], protectedReason: null, purgeError: null, ...extra
    });

    const open = (p: TenantPurgePreview) => {
      ref = jasmine.createSpyObj('MatDialogRef', ['close']);
      const platform = jasmine.createSpyObj<PlatformService>('PlatformService', ['getTenantPurgePreview']);
      platform.getTenantPurgePreview.and.returnValue(of(p));
      TestBed.configureTestingModule({
        providers: [
          { provide: MatDialogRef, useValue: ref },
          { provide: PlatformService, useValue: platform },
          { provide: MAT_DIALOG_DATA, useValue: { id: 7, name: 'Acme Fleet' } }
        ]
      });
      const fixture = TestBed.createComponent(PurgeCompanyDialogComponent);
      fixture.detectChanges();
      dialog = fixture.componentInstance;
      return fixture;
    };

    it('shows what goes and what stays', () => {
      const text = (open(preview()).nativeElement as HTMLElement).textContent ?? '';
      expect(text).toContain('Vehicles');
      expect(text).toContain('TenantInvoices');
      expect(text).toContain('cannot be undone');
    });

    it('confirms only when the name matches and nothing blocks', () => {
      open(preview());
      dialog.typed = 'Acme';
      dialog.confirm();
      expect(ref.close).not.toHaveBeenCalled();
      dialog.typed = ' acme fleet ';
      dialog.confirm();
      expect(ref.close).toHaveBeenCalledOnceWith('acme fleet');
    });

    it('cannot confirm while anything blocks the delete', () => {
      open(preview({ blockers: ['3 rows in Trips belonging to another company point at this company\'s Vehicles.'] }));
      dialog.typed = 'Acme Fleet';
      dialog.confirm();
      expect(dialog.canRun).toBeFalse();
      expect(ref.close).not.toHaveBeenCalled();
    });

    it('cannot confirm for a protected company', () => {
      open(preview({ protectedReason: 'This company has 1 unpaid invoice(s).' }));
      dialog.typed = 'Acme Fleet';
      dialog.confirm();
      expect(ref.close).not.toHaveBeenCalled();
    });
  });
});
