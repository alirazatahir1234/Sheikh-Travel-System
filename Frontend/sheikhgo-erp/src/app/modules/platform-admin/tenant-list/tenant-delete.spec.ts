import { NO_ERRORS_SCHEMA } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NoopAnimationsModule } from '@angular/platform-browser/animations';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatTableModule } from '@angular/material/table';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { PlatformService } from '../../../core/services/platform.service';
import { SubscriptionApiService } from '../../../core/subscription/subscription-api.service';
import { UiToastService } from '../../../shared/components/ui/toast/ui-toast.service';
import { CompanySwitchConfirmService } from '../../../core/services/company-switch-confirm.service';
import { TenantListComponent } from './tenant-list.component';
import { PLATFORM_TENANT_ID, Tenant, TENANT_DELETION_TOKENS } from '../../../core/models/platform.model';

function makeTenant(overrides: Partial<Tenant> = {}): Tenant {
  return {
    id: 5,
    name: 'Test Fleet Co',
    slug: 'test-fleet-co',
    isActive: true,
    branchCount: 1,
    departmentCount: 1,
    roleCount: 1,
    createdAt: '2026-01-01T00:00:00Z',
    activeUserCount: 3,
    activeVehicleCount: 10,
    ...overrides,
  } as Tenant;
}

describe('TenantListComponent X1 Company Delete', () => {
  let fixture: ComponentFixture<TenantListComponent>;
  let component: TenantListComponent;
  let permissions: Set<string>;

  async function setup(tenants: Tenant[] = [makeTenant()]): Promise<void> {
    permissions = new Set(['Platform.Tenants.Manage', 'Platform.Tenants.Delete']);
    TestBed.configureTestingModule({
      declarations: [TenantListComponent],
      imports: [
        NoopAnimationsModule, FormsModule, MatCardModule, MatCheckboxModule,
        MatIconModule, MatMenuModule, MatPaginatorModule, MatTableModule,
      ],
      schemas: [NO_ERRORS_SCHEMA],
      providers: [
        {
          provide: PlatformService,
          useValue: {
            getTenants: () => of(tenants),
            getDeletedTenants: () => of(tenants),
            getTenantManagementStats: () => of(null),
            getModules: () => of([]),
            archiveTenant: () => of(true),
            restoreTenant: () => of(true),
            purgeTenant: () => of(true),
          },
        },
        { provide: AuthService, useValue: { hasPermission: (p: string) => permissions.has(p) } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
        {
          provide: UiToastService,
          useValue: { error: () => undefined, success: () => undefined, warning: () => undefined },
        },
        { provide: SubscriptionApiService, useValue: { getPage: () => of({ rows: [] }) } },
        { provide: CompanySwitchConfirmService, useValue: { openIn: () => Promise.resolve() } },
      ],
    });
    fixture = TestBed.createComponent(TenantListComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  // ── Archive dialog ──────────────────────────────────────────

  it('archive dialog config has mustMatch on the confirmName field', async () => {
    await setup();
    component.openArchiveDialog(makeTenant());
    const cfg = component.archiveDialogConfig;

    expect(cfg.danger).toBeTrue();
    expect(cfg.fields?.length).toBe(1);
    expect(cfg.fields![0].mustMatch).toBe('Test Fleet Co');
    expect(cfg.consequences!.length).toBeGreaterThan(0);
  });

  it('archive is blocked for the platform company', async () => {
    await setup();
    const platform = makeTenant({ id: PLATFORM_TENANT_ID, name: 'SheikhGo' });

    component.openArchiveDialog(platform);

    expect(component.archiveTarget).toBeNull();
  });

  it('archive is blocked without Manage permission', async () => {
    await setup();
    permissions.delete('Platform.Tenants.Manage');

    component.openArchiveDialog(makeTenant());

    expect(component.archiveTarget).toBeNull();
  });

  // ── Restore dialog ─────────────────────────────────────────

  it('restore dialog config is not dangerous and mentions switched off', async () => {
    await setup();
    component.openRestoreDialog(makeTenant());
    const cfg = component.restoreDialogConfig;

    expect(cfg.danger).toBeFalse();
    expect(cfg.consequences!.some(c => c.includes('switched off'))).toBeTrue();
    expect(cfg.fields).toBeUndefined();
  });

  // ── Purge dialog ───────────────────────────────────────────

  it('purge dialog config has mustMatch, danger, and "cannot be undone"', async () => {
    await setup();
    component.openPurgeDialog(makeTenant());
    const cfg = component.purgeDialogConfig;

    expect(cfg.danger).toBeTrue();
    expect(cfg.fields?.length).toBe(1);
    expect(cfg.fields![0].mustMatch).toBe('Test Fleet Co');
    expect(cfg.consequences!.some(c => c.includes('cannot be undone'))).toBeTrue();
  });

  it('purge is blocked without Delete permission', async () => {
    await setup();
    permissions.delete('Platform.Tenants.Delete');

    component.openPurgeDialog(makeTenant());

    expect(component.purgeTarget).toBeNull();
  });

  // ── Archived view toggle ───────────────────────────────────

  it('toggleArchivedView flips the flag and reloads', async () => {
    await setup();
    expect(component.showingArchived).toBeFalse();

    spyOn(component, 'load');
    component.toggleArchivedView();

    expect(component.showingArchived).toBeTrue();
    expect(component.load).toHaveBeenCalled();
  });

  // ── CSV export with archived status ────────────────────────

  it('CSV export uses "Archived" status and State column when showingArchived', async () => {
    const t = makeTenant({ deletionState: 'Archived' });
    await setup([t]);
    component.showingArchived = true;

    const csv = component.csvFor([t]);
    const lines = csv.split('\n');

    expect(lines[0]).toContain('State');
    expect(lines[1]).toContain('Archived');
  });

  it('CSV export uses "Health" column when not showing archived', async () => {
    await setup();

    const csv = component.csvFor([makeTenant()]);
    const lines = csv.split('\n');

    expect(lines[0]).toContain('Health');
    expect(lines[0]).not.toContain('State');
  });
});
